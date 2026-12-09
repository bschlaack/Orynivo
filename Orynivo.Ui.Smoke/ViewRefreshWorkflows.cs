using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Collections;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Avalonia.Threading;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Orynivo;
using Orynivo.Controls;
using Orynivo.Library;
using Orynivo.Localization;
using Orynivo.Streaming;

namespace Orynivo.Ui.Smoke;

/// <summary>Exercises restart previews and background refresh through real window adapters.</summary>
internal static class ViewRefreshWorkflows
{
    /// <summary>Runs held source, unchanged publication, invalidation, restart and navigation checks.</summary>
    internal static void Run()
    {
        RunDashboardLayout();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var windows = new List<MainWindow>();
        using var handler = new ViewRefreshHandler();
        using var transport = new HttpClient(handler);
        MainWindow Create()
        {
            var window = new MainWindow();
            windows.Add(window);
            var settings = (AppSettings)Get(window, "_settings")!;
            settings.GenreCloudBackground = GenreCloudBackgroundMode.None;
            settings.ReduceMotion = true;
            settings.OrynivoServers = [new OrynivoServerSettings
                { Id = "preview", Name = "Synthetic preview", BaseUrl = "https://preview.invalid", ApiKey = "synthetic-preview-secret" }];
            typeof(OrynivoServerClient).GetField("_http", flags)!.SetValue(Get(window, "_orynivoClient"), transport);
            Dispatcher.UIThread.RunJobs();
            return window;
        }
        object? Get(MainWindow window, string name) => typeof(MainWindow).GetField(name, flags)!.GetValue(window);
        object? Call(MainWindow window, string name, params object?[] args) => typeof(MainWindow).GetMethod(name, flags)!.Invoke(window, args);
        void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
        void Pump(Func<bool> done, [CallerArgumentExpression(nameof(done))] string? condition = null)
        {
            var clock = Stopwatch.StartNew();
            while (!done() && clock.Elapsed < TimeSpan.FromSeconds(15))
            { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
            Dispatcher.UIThread.RunJobs();
            Check(done(), $"View refresh workflow timed out waiting for {condition}.");
        }
        void Finish(Task task, [CallerArgumentExpression(nameof(task))] string? operation = null)
        { Pump(() => task.IsCompleted, operation); task.GetAwaiter().GetResult(); }
        Task Show(MainWindow window, string tag) => (Task)Call(window, "ShowTopLevelViewAsync", tag)!;
        ContentControl[] Sections(MainWindow window) => (ContentControl[])Get(window, "_dashboardSections")!;
        ContentControl Section(MainWindow window, string name) =>
            Sections(window)[(int)typeof(MainWindow).GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!
                .GetRawConstantValue()!];
        bool PreviewSectionsReady(MainWindow window) =>
            Section(window, "DashboardHeroSection").Content is not null &&
            Section(window, "DashboardStatsSection").Content is not null &&
            Section(window, "DashboardMediaSection").Content is not null &&
            Section(window, "DashboardRecommendationsSection").Content is not null;
        try
        {
            var window = Create();
            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            var before = handler.Requests;
            var dashboard = Show(window, "Dashboard");
            Pump(() => handler.Requests > before && Section(window, "DashboardStatsSection").Content is not null);
            Check(!dashboard.IsCompleted && Section(window, "DashboardHeroSection").Content is not null &&
                Section(window, "DashboardRecommendationsSection").Content is null &&
                !window.FindControl<Border>("ContentLoadingOverlay")!.IsHitTestVisible,
                "Cold Dashboard did not publish its hero/statistics ahead of held remote data.");
            handler.Fail = true;
            handler.Pending.SetResult(); Finish(dashboard);
            Check(Section(window, "DashboardRecommendationsSection").Content is not null &&
                ((TextBlock)Get(window, "_dashboardRecommendationStatus")!).IsVisible &&
                ((Button)Get(window, "_dashboardRecommendationRetry")!).IsVisible,
                "Cold recommendation failure omitted its recovery surface.");
            var failureContent = ((Control)Section(window, "DashboardRecommendationsSection").Content!)
                .GetLogicalDescendants().OfType<Border>().Single(border => border.Name == "RecommendationContent");
            Check(failureContent.Child is null,
                "Cold recommendation failure incorrectly claimed a successful empty result.");
            handler.Fail = false;
            handler.Pending = null;
            Finish((Task)Call(window, "RefreshRecommendationFiltersAsync")!);
            Check(PreviewSectionsReady(window), "Dashboard preview sections failed to publish.");
            Finish((Task)Get(window, "_previewWriteTask")!);
            Console.WriteLine("PASS: Dashboard shell and local statistics publish before held remote sections");

            var mediaSection = Section(window, "DashboardMediaSection");
            var media = mediaSection.Content;
            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously); before = handler.Requests;
            var repeat = Show(window, "Dashboard"); Pump(() => handler.Requests > before);
            Check(ReferenceEquals(media, mediaSection.Content), "Dashboard discarded cached media during refresh.");
            handler.Pending.SetResult(); Finish(repeat);
            Check(ReferenceEquals(media, mediaSection.Content), "Unchanged Dashboard media was rebuilt.");

            var recommendations = Section(window, "DashboardRecommendationsSection");
            var retainedRecommendations = recommendations.Content;
            handler.Pending = null;
            handler.Fail = true;
            Finish((Task)Call(window, "RefreshRecommendationFiltersAsync")!);
            Dispatcher.UIThread.RunJobs();
            var error = (TextBlock)Get(window, "_dashboardRecommendationStatus")!;
            var retry = (Button)Get(window, "_dashboardRecommendationRetry")!;
            Check(error.IsVisible && error.Text == LocalizationManager.Current.RecommendationRefreshFailed &&
                retry.IsVisible && retry.IsEnabled && ReferenceEquals(retainedRecommendations, recommendations.Content),
                "Failed recommendation refresh hid retained cards or omitted retry.");
            handler.Fail = false;
            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            before = handler.Requests;
            var recommendationRetry = new RetryCompletion();
            var retryContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(recommendationRetry);
            try { retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            finally { SynchronizationContext.SetSynchronizationContext(retryContext); }
            Pump(() => handler.Requests > before);
            Check(!retry.IsEnabled, "Recommendation retry remained enabled while loading.");
            handler.Pending.SetResult();
            Pump(() => recommendationRetry.IsCompleted);
            Check(!error.IsVisible && !retry.IsVisible,
                "Completed recommendation retry retained its recovery state.");
            handler.Pending = null;
            Console.WriteLine("PASS: failed recommendation refresh retains cards and explicit retry recovers");

            var settings = (AppSettings)Get(window, "_settings")!;
            var originalLanguage = settings.Language;
            settings.Language = originalLanguage == Language.English ? Language.German : Language.English;
            LocalizationManager.Apply(settings.Language);
            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously); before = handler.Requests;
            var localized = Show(window, "Dashboard"); Pump(() => handler.Requests > before);
            Check(!localized.IsCompleted && !ReferenceEquals(media, mediaSection.Content),
                "Retained Dashboard did not rebuild changed presentation before remote data completed.");
            handler.Pending.SetResult(); Finish(localized);
            settings.Language = originalLanguage; LocalizationManager.Apply(originalLanguage);
            handler.Pending = null;
            Finish(Show(window, "RecentAlbumsAll"));
            var root = (StackPanel)Get(window, "_dashboardRootPanel")!;
            var showAllContent = root.Children.First();
            Finish((Task)Call(window, "BuildDashboardAsync")!);
            Check(ReferenceEquals(showAllContent, root.Children.First()),
                "Dashboard refresh admission replaced the shared Show all page.");
            Console.WriteLine("PASS: cached Dashboard remains interactive and unchanged sections retain controls");

            handler.Pending = null;
            Finish(Show(window, "GenreCloud")); Finish((Task)Get(window, "_previewWriteTask")!);
            var localFacets = Get(window, "_genreCloudLocalFacets");
            Check(((List<ContentRow>)Get(window, "_genreCloudAlbumRows")!).Any(row => row.OrynivoServer?.Id == "preview" && row.AlbumId == 80001),
                "Targeted cloud album resolution lost the selected server album.");
            var nodes = (List<GenreCloudNode>)Get(window, "_genreCloudNodes")!;
            Check(nodes.Any(node => node.Key == "rock"), "Synthetic cloud failed to publish.");
            var loadingPanel = window.FindControl<Border>("GenreCloudLoadingPanel")!;
            var display = window.FindControl<Grid>("GenreCloudDisplay")!;
            var progressBar = window.FindControl<ProgressBar>("GenreCloudLoadingProgressBar")!;
            var genreButton = window.FindControl<Canvas>("GenreCloudNodesCanvas")!.Children
                .OfType<Button>().First(button => button.Tag as string == "rock");
            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously); before = handler.Requests;
            var click = new RetryCompletion();
            var previousContext = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(click);
            try { genreButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
            finally { SynchronizationContext.SetSynchronizationContext(previousContext); }
            Check(loadingPanel.IsVisible && !display.IsVisible && !window.FindControl<DataGrid>("ContentDataGrid")!.IsVisible,
                "Cloud click did not immediately acknowledge admission and hide previous content.");
            var timerBudget = Stopwatch.StartNew();
            while ((progressBar.IsIndeterminate || progressBar.Value <= 0) && timerBudget.Elapsed < TimeSpan.FromSeconds(15))
            {
                using var cycle = new CancellationTokenSource(50);
                Dispatcher.UIThread.MainLoop(cycle.Token);
            }
            Check(!progressBar.IsIndeterminate && progressBar.Value > 0 && progressBar.Value < 100 && !click.IsCompleted,
                "Held cloud assembly did not expose completed-step progress.");
            handler.Pending.SetResult(); Pump(() => click.IsCompleted);
            Check(!loadingPanel.IsVisible && display.IsVisible, "Completed cloud assembly retained its loading panel.");

            // A memory-cached branch must render immediately without a blocking panel.
            Finish((Task)Call(window, "ShowGenreCloudAsync", "rock", null)!);
            Check(!loadingPanel.IsVisible, "Cached branch selection unnecessarily blocked interaction.");
            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously); before = handler.Requests;
            var abandonedBranch = (Task)Call(window, "ShowGenreCloudAsync", "jazz", null)!;
            Check(loadingPanel.IsVisible, "New uncached branch did not show feedback.");
            Pump(() => handler.Requests > before);
            Finish(Show(window, "Queue"));
            Check(!loadingPanel.IsVisible, "Navigation left cloud feedback active.");
            handler.Pending.SetResult(); Finish(abandonedBranch);
            Check(!loadingPanel.IsVisible && window.FindControl<DataGrid>("ContentDataGrid")!.IsVisible,
                "Late cloud cleanup hid the destination view.");
            handler.Pending = null; Finish(Show(window, "GenreCloud"));
            Check(ReferenceEquals(localFacets, Get(window, "_genreCloudLocalFacets")),
                "Cloud navigation reread unchanged local facets.");
            Check(handler.AlbumBatches > 0 && handler.FullAlbums == 0,
                "Cloud assembly transferred a complete album catalog.");
            Console.WriteLine("PASS: cloud click immediately hides old content, reports real work steps and cleans up on completion/navigation");

            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously); before = handler.Requests;
            Call(window, "InvalidateGenreCloudViewCache");
            Check(Get(window, "_genreCloudLocalFacets") is null, "Catalog invalidation retained old facet input.");
            var cloud = Show(window, "GenreCloud"); Pump(() => handler.Requests > before);
            var canvas = window.FindControl<Canvas>("GenreCloudNodesCanvas")!;
            var firstButton = canvas.Children.FirstOrDefault();
            Check(canvas.Children.Count > 0 && !cloud.IsCompleted, "Invalidation discarded the retained cloud.");
            handler.Pending.SetResult(); Finish(cloud);
            Check(ReferenceEquals(firstButton, canvas.Children.FirstOrDefault()), "Unchanged cloud revalidation rebuilt nodes.");
            Console.WriteLine("PASS: invalidated cloud renders cached nodes immediately and retains unchanged controls");

            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously); before = handler.Requests;
            handler.NodeCount = 99; Call(window, "InvalidateGenreCloudViewCache");
            var changed = Show(window, "GenreCloud"); Pump(() => handler.Requests > before);
            Check(((List<GenreCloudNode>)Get(window, "_genreCloudNodes")!).First(node => node.Key == "rock").TrackCount < 99,
                "Cloud published held fresh counts prematurely.");
            handler.Pending.SetResult(); Finish(changed);
            Check(((List<GenreCloudNode>)Get(window, "_genreCloudNodes")!).First(node => node.Key == "rock").TrackCount >= 99,
                "Changed cloud counts did not replace retained data.");
            Finish((Task)Get(window, "_previewWriteTask")!);
            Console.WriteLine("PASS: changed cloud data replaces its cached presentation after completion");

            handler.Pending = null; handler.Fail = true;
            Call(window, "InvalidateGenreCloudViewCache");
            Finish(Show(window, "GenreCloud"));
            Check(((List<GenreCloudNode>)Get(window, "_genreCloudNodes")!).Any(node => node.Key == "rock" && node.TrackCount >= 99),
                "Unavailable source replaced retained cloud data with empty results.");
            handler.Fail = false;
            Finish(Show(window, "GenreCloud"));
            var coldUnavailable = Create();
            ((AppSettings)Get(coldUnavailable, "_settings")!).OrynivoServers![0].Id = "preview-cold";
            handler.Fail = true;
            Finish(Show(coldUnavailable, "GenreCloud"));
            var partialRows = (List<ContentRow>)Get(coldUnavailable, "_genreCloudTrackRows")!;
            var coldNodes = (List<GenreCloudNode>)Get(coldUnavailable, "_genreCloudNodes")!;
            Check(partialRows.All(row => row.OrynivoServer is null) &&
                ((System.Collections.IDictionary)Get(coldUnavailable, "_genreCloudViewCache")!).Count == 0 &&
                (coldNodes.Count > 0 || coldUnavailable.FindControl<TextBlock>("GenreCloudEmptyTextBlock")!.IsVisible),
                "Cold failed cloud did not publish usable local data without complete-cache persistence.");
            handler.Fail = false;
            Console.WriteLine("PASS: failed cloud revalidation preserves retained data and permits recovery");

            // A new window has no session cache, simulating restart with the same synthetic settings.
            var restarted = Create();
            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously); before = handler.Requests;
            var restartDashboard = Show(restarted, "Dashboard");
            Pump(() => handler.Requests > before && PreviewSectionsReady(restarted));
            Check(!restartDashboard.IsCompleted, "Restart Dashboard awaited network before restoring disk previews.");
            handler.Pending.SetResult(); Finish(restartDashboard);
            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously); before = handler.Requests;
            var restartCloud = Show(restarted, "GenreCloud"); Pump(() => handler.Requests > before);
            Check(((List<GenreCloudNode>)Get(restarted, "_genreCloudNodes")!).Any(node => node.Key == "rock" && node.TrackCount >= 99),
                "Restart cloud did not restore its credential-free preview before network completion.");
            var restoredTrack = ((List<ContentRow>)Get(restarted, "_genreCloudTrackRows")!)
                .FirstOrDefault(row => row.OrynivoServer?.Id == "preview");
            Check(restoredTrack?.Id == 70001 && restoredTrack.FilePath.Contains("synthetic-preview-secret", StringComparison.Ordinal),
                "Restart preview did not reconstruct current-source playback metadata in memory.");
            Finish(Show(restarted, "Queue"));
            var destination = restarted.FindControl<DataGrid>("ContentDataGrid")!.ItemsSource;
            handler.Pending.SetResult(); Finish(restartCloud);
            Check(ReferenceEquals(destination, restarted.FindControl<DataGrid>("ContentDataGrid")!.ItemsSource) &&
                !restarted.FindControl<Border>("GenreCloudPanel")!.IsVisible,
                "Late cloud completion overwrote independent navigation.");
            Console.WriteLine("PASS: restart previews precede network data and obsolete refresh cannot overwrite navigation");

            foreach (var owner in windows) Finish((Task)Get(owner, "_previewWriteTask")!);
            var cache = Path.Combine(AppPaths.DataRoot, "view-previews-v1");
            Check(Directory.GetFiles(cache, "*.json").All(path =>
            {
                var bytes = File.ReadAllText(path);
                return !bytes.Contains("synthetic-preview-secret", StringComparison.Ordinal) &&
                    !bytes.Contains("preview.invalid", StringComparison.Ordinal) && !bytes.Contains("?key=", StringComparison.Ordinal);
            }), "Persisted preview contains connection credentials or authenticated URLs.");
            Call(restarted, "InvalidateCatalogConfiguration"); Finish((Task)Get(restarted, "_previewResetTask")!);
            Check(Sections(restarted).All(section => section.Content is null) && Directory.GetFiles(cache, "*.json").Length == 0,
                "Configuration change retained previous profile/source previews.");
            Console.WriteLine("PASS: preview persistence excludes secrets and configuration changes clear retained data");
        }
        finally
        {
            handler.Pending?.TrySetResult();
            handler.Fail = false;
            foreach (var window in windows)
            {
                Call(window, "ResetDrilldownState", true);
                var pending = ((System.Collections.IDictionary)Get(window, "_genreCloudViewLoads")!).Values
                    .Cast<Task>().Concat(((System.Collections.IDictionary)Get(window, "_dashboardRefreshTasks")!).Values.Cast<Task>())
                    .ToArray();
                var settled = Task.WhenAll(pending);
                Pump(() => settled.IsCompleted);
                _ = settled.Exception;
                Finish((Task)Get(window, "_previewWriteTask")!);
            }
            Dispatcher.UIThread.RunJobs();
        }
        RecommendationRefreshWorkflows.Run();
    }

    /// <summary>Runs bounded Dashboard geometry, keyboard and compiled hover checks without remote refresh.</summary>
    internal static void RunDashboardLayout()
    {
        CheckCarouselLayout();
        CheckRecommendationStage();
        DashboardLayoutWorkflows.Run();
    }

    /// <summary>Checks small recommendation stages and repeated focused navigation.</summary>
    private static void CheckRecommendationStage()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = new MainWindow();
        var settings = (AppSettings)typeof(MainWindow).GetField("_settings", flags)!.GetValue(window)!;
        settings.ReduceMotion = false;
        var albumType = typeof(MainWindow).GetNestedType("DashboardAlbum", BindingFlags.NonPublic)!;
        var factory = typeof(MainWindow).GetMethod("DashboardCreateRecommendationStage", flags)!;
        foreach (var count in new[] { 1, 2 })
        {
            var albums = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(albumType))!;
            foreach (var id in Enumerable.Range(1, count))
                albums.Add(Activator.CreateInstance(albumType, (long)id, "Synthetic album",
                    "Synthetic artist", null, 0L, null, null, false, false, null, null));
            var stage = (Grid)factory.Invoke(window, [albums])!;
            var host = new Window { Width = 900, Height = 500, Content = stage };
            try
            {
                host.Show();
                Dispatcher.UIThread.RunJobs();
                var navigation = (StackPanel)stage.Children[0];
                var next = (Button)navigation.Children[1];
                var viewport = (Grid)stage.Children[1];
                var flow = (AlbumCoverFlowPanel)viewport.Children.Single();
                var identities = flow.Children.ToArray();
                void CheckCenter()
                {
                    var center = flow.Children.OfType<Border>()
                        .SingleOrDefault(item => item.Child is Control { IsHitTestVisible: true });
                    Check(center?.Child is Control { IsHitTestVisible: true, IsEnabled: true },
                        "Recommendation stage did not retain an interactive center album.");
                    Check(flow.Children.OfType<Border>().Count(item => item.IsVisible && item.Opacity > 0.02) == count &&
                        flow.Children.OfType<Border>().Where(item => item.IsVisible && item.Opacity > 0.02)
                            .Select(item => ((ContentRow)((Control)item.Child!).DataContext!).Id)
                            .Distinct().Count() == count,
                        "A small recommendation stage omitted or repeated an album.");
                    Check(flow.Children.OfType<Border>().Where(item => !ReferenceEquals(item, center))
                        .All(item => item.Child is Control card &&
                            !card.IsEnabled &&
                            KeyboardNavigation.GetTabNavigation(card) == KeyboardNavigationMode.None),
                        "A preview album still permits tab navigation into its actions.");
                    Check(viewport.Children.Count == 1 && ReferenceEquals(viewport.Children[0], flow) &&
                        flow.Children.SequenceEqual(identities),
                        "Recommendation navigation replaced its persistent panel or album controls.");
                }

                CheckCenter();
                if (count == 1)
                {
                    Check(!next.IsEnabled, "Single-album recommendation stage enabled navigation.");
                    continue;
                }

                Check(next.Focus(NavigationMethod.Tab), "Recommendation stage arrow could not receive focus.");
                for (var step = 0; step < 3; step++)
                {
                    next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Check(next.IsFocused, "Recommendation stage arrow lost focus during navigation.");
                    Check(flow.IsMoving && flow.Children.OfType<Border>().All(shell =>
                            shell.Child is Control { IsHitTestVisible: false, IsEnabled: false } card &&
                            KeyboardNavigation.GetTabNavigation(card) == KeyboardNavigationMode.None),
                        "A moving recommendation album still accepts action or keyboard input.");
                    var deadline = Stopwatch.StartNew();
                    while (flow.IsMoving && deadline.Elapsed < TimeSpan.FromSeconds(5))
                    {
                        // Headless RunJobs does not advance native dispatcher timer
                        // scheduling. Exercise the timer's production frame adapter
                        // with real elapsed time while checking arrow focus.
                        flow.AdvanceAnimation();
                        Dispatcher.UIThread.RunJobs();
                        Thread.Sleep(5);
                    }
                    Check(!flow.IsMoving, "Recommendation stage did not finish its transition.");
                    Check(next.IsFocused, "Recommendation stage arrow lost focus after navigation.");
                    CheckCenter();
                }

                var previousIndex = flow.SelectedIndex;
                settings.ReduceMotion = true;
                next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(!flow.IsMoving && flow.SelectedIndex != previousIndex &&
                    ReferenceEquals(viewport.Children.Single(), flow),
                    "Enabling reduced motion did not immediately update the persistent recommendation stage.");
                Check(next.IsFocused, "Recommendation stage arrow lost focus with reduced motion enabled.");
                CheckCenter();
            }
            finally
            {
                host.Content = null;
                host.Close();
            }
        }
        var emptyAlbums = Activator.CreateInstance(typeof(List<>).MakeGenericType(albumType))!;
        var populatedAlbums = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(albumType))!;
        foreach (var id in Enumerable.Range(1, 2))
            populatedAlbums.Add(Activator.CreateInstance(albumType, (long)id, "Synthetic album",
                "Synthetic artist", null, 0L, null, null, false, false, null, null));
        settings.DashboardRecommendationStageView = true;
        var build = typeof(MainWindow).GetMethod("DashboardBuildRecommendations", flags)!;
        var publish = typeof(MainWindow).GetMethod("PublishDashboardSection", flags)!;
        var recommendationIndex = (int)typeof(MainWindow)
            .GetField("DashboardRecommendationsSection", BindingFlags.Static | BindingFlags.NonPublic)!
            .GetRawConstantValue()!;
        var sections = (ContentControl[])typeof(MainWindow).GetField("_dashboardSections", flags)!.GetValue(window)!;
        var section = sections[recommendationIndex];
        void Publish(int version, object? albums = null) =>
            publish.Invoke(window, [recommendationIndex, version, (Action)(() => build.Invoke(window, [albums ?? emptyAlbums, true]))]);
        Publish(1);
        var narrowHost = new Window { Width = 340, Height = 350, Content = section };
        try
        {
            narrowHost.Show();
            narrowHost.SetRenderScaling(2);
            Dispatcher.UIThread.RunJobs();
            var filters = section.GetVisualDescendants().OfType<WrapPanel>()
                .Single(panel => panel.Children.OfType<StackPanel>()
                    .Count(item => item.GetVisualDescendants().OfType<ComboBox>().Any()) == 2);
            Check(filters.Children.Select(child => child.Bounds.Y).Distinct().Count() > 1 &&
                filters.Children.All(child => child.Bounds.Right <= filters.Bounds.Width + 1),
                "Recommendation filters did not wrap within the narrow dashboard.");
            var selectors = filters.GetVisualDescendants().OfType<ComboBox>().ToArray();
            Check(AutomationProperties.GetLabeledBy(selectors[0]) is TextBlock period &&
                period.Text == LocalizationManager.Current.RecommendationPeriodLabel &&
                AutomationProperties.GetLabeledBy(selectors[1]) is TextBlock mood &&
                mood.Text == LocalizationManager.Current.RecommendationMoodLabel,
                "Recommendation filters did not expose their visible labels.");
            foreach (var selector in selectors)
            {
                var label = (TextBlock)AutomationProperties.GetLabeledBy(selector)!;
                var labelBottom = label.TranslatePoint(new Point(0, label.Bounds.Height), filters)!.Value.Y;
                var selectorTop = selector.TranslatePoint(default, filters)!.Value.Y;
                Check(label.IsVisible && label.Bounds.Height > 0 && labelBottom <= selectorTop + 1,
                    "A wrapped recommendation selector lost its label above the control.");
            }
            Check(ControlAutomationPeer.CreatePeerForElement(selectors[0])?.GetName() ==
                    LocalizationManager.Current.RecommendationPeriodLabel &&
                ControlAutomationPeer.CreatePeerForElement(selectors[1])?.GetName() ==
                    LocalizationManager.Current.RecommendationMoodLabel,
                "Recommendation filter peers did not announce their purpose.");
            narrowHost.Width = 860;
            Dispatcher.UIThread.RunJobs();
            var modeSwitch = filters.Children.OfType<Border>().Single();
            var modeCenter = modeSwitch.TranslatePoint(new Point(0, modeSwitch.Bounds.Height / 2), filters)!.Value.Y;
            Check(selectors.All(selector => Math.Abs(modeCenter - selector.TranslatePoint(
                    new Point(0, selector.Bounds.Height / 2), filters)!.Value.Y) <= 1),
                "The recommendation view switch did not align with the actual ComboBox centers.");
            Check(selectors[1].Focus(NavigationMethod.Tab), "Recommendation filter could not receive focus.");
            Publish(2);
            Check(narrowHost.FocusManager!.GetFocusedElement() is ComboBox focused &&
                focused.Name == selectors[1].Name && !ReferenceEquals(focused, selectors[1]),
                "Recommendation refresh did not restore focus to the matching filter.");
            var mode = section.GetVisualDescendants().OfType<RadioButton>()
                .Single(item => item.Name == "RecommendationStageMode");
            Check(mode.Focus(NavigationMethod.Tab), "Recommendation mode switch could not receive focus.");
            Publish(3);
            Check(narrowHost.FocusManager.GetFocusedElement() is RadioButton focusedMode &&
                focusedMode.Name == mode.Name && !ReferenceEquals(focusedMode, mode),
                "Recommendation refresh did not restore focus to the matching mode switch.");
            Publish(4, populatedAlbums);
            Dispatcher.UIThread.RunJobs();
            foreach (var name in new[] { "RecommendationStagePrevious", "RecommendationStageNext" })
            {
                var arrow = section.GetVisualDescendants().OfType<Button>().Single(item => item.Name == name);
                Check(arrow.Focus(NavigationMethod.Tab), "Recommendation stage arrow could not receive focus before refresh.");
                Publish(name == "RecommendationStagePrevious" ? 5 : 6, populatedAlbums);
                Check(narrowHost.FocusManager.GetFocusedElement() is Button focusedArrow &&
                    focusedArrow.Name == name && !ReferenceEquals(focusedArrow, arrow),
                    "Recommendation refresh did not restore focus to the matching stage arrow.");
            }
            Publish(7);
            Check(narrowHost.FocusManager.GetFocusedElement() is RadioButton fallbackMode &&
                fallbackMode.Name == "RecommendationStageMode" && fallbackMode.IsChecked == true,
                "Recommendation refresh did not return focus to Stage when its arrows disappeared.");
            var retained = section.Content;
            var setLoading = typeof(MainWindow).GetMethod("SetRecommendationFilterLoading", flags)!;
            var notice = section.GetVisualDescendants().OfType<TextBlock>()
                .Single(item => item.Name == "RecommendationLoadingStatus");
            setLoading.Invoke(window, [true]);
            Check(notice.IsVisible && notice.Text == LocalizationManager.Current.RecommendationLoading &&
                AutomationProperties.GetLiveSetting(notice) == AutomationLiveSetting.Polite &&
                ReferenceEquals(retained, section.Content), "Recommendation loading replaced content or lacked a live notice.");
            setLoading.Invoke(window, [false]);
            Check(!notice.IsVisible, "Recommendation loading notice did not clear.");
        }
        finally
        {
            narrowHost.Content = null;
            narrowHost.Close();
        }
        Console.WriteLine("PASS: recommendation stage center, keyboard focus and narrow filter wrapping");

        static void Check(bool condition, string message)
        {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }

    /// <summary>Checks that overflowing Dashboard carousels reserve space below their cards.</summary>
    private static void CheckCarouselLayout()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var window = new MainWindow();
        var settings = (AppSettings)typeof(MainWindow).GetField("_settings", flags)!.GetValue(window)!;
        settings.ReduceMotion = true;
        var history = Enumerable.Range(1, 3).Select(id => new DailyHistoryEntry(id, null,
            string.Empty, DateTime.UnixEpoch, 60, 120, "track", "Synthetic track",
            "Synthetic artist", "Synthetic album", null, null, null)).ToList();
        var albumType = typeof(MainWindow).GetNestedType("DashboardAlbum", BindingFlags.NonPublic)!;
        var albums = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(albumType))!;
        foreach (var id in Enumerable.Range(1, 3))
            albums.Add(Activator.CreateInstance(albumType, (long)id, "Synthetic album",
                "Synthetic artist", null, 0L, null, null, false, false, null, null));

        CheckStrip("DashboardCreateRecentlyPlayedStrip", [history, new Dictionary<long, string>(), new HashSet<long>()]);
        CheckStrip("DashboardCreateRecentAlbumsStrip", [albums]);
        Console.WriteLine("PASS: Dashboard carousel layout, accessible names and reduced motion");

        void CheckStrip(string factory, object[] arguments)
        {
            var strip = (ScrollViewer)typeof(MainWindow).GetMethod(factory, flags)!.Invoke(window, arguments)!;
            var host = new Window { Width = 330, SizeToContent = SizeToContent.Height, Content = strip };
            try
            {
                host.Show();
                Dispatcher.UIThread.RunJobs();
                var viewport = strip.GetVisualDescendants().OfType<ScrollContentPresenter>().First();
                var bar = strip.GetVisualDescendants().OfType<ScrollBar>()
                    .Single(item => item.Name == "PART_HorizontalScrollBar");
                var viewportBottom = viewport.TranslatePoint(new Point(0, viewport.Bounds.Height), strip)!.Value.Y;
                var barTop = bar.TranslatePoint(default, strip)!.Value.Y;
                if (!bar.IsVisible || bar.Bounds.Height <= 0 ||
                    strip.Extent.Width <= strip.Viewport.Width || strip.Extent.Height > strip.Viewport.Height + 1 ||
                    barTop < viewportBottom - 1)
                    throw new InvalidOperationException($"Dashboard carousel scrollbar overlaps or clips its cards: {factory}.");
            }
            finally
            {
                host.Content = null;
                host.Close();
            }

            var originalLanguage = settings.Language;
            try
            {
                foreach (var language in Enum.GetValues<Language>())
                {
                    LocalizationManager.Apply(language);
                    var title = factory == "DashboardCreateRecentAlbumsStrip"
                        ? LocalizationManager.Current.RecentAlbums : LocalizationManager.Current.RecentlyPlayed;
                    var testStrip = (ScrollViewer)typeof(MainWindow).GetMethod(factory, flags)!.Invoke(window, arguments)!;
                    var card = (Border)typeof(MainWindow).GetMethod("DashboardBuildMediaSectionCard", flags)!
                        .Invoke(window, [title, null, testStrip, testStrip, null, null])!;
                    var testHost = new Window { Width = 330, SizeToContent = SizeToContent.Height, Content = card };
                    try
                    {
                        testHost.Show();
                        Dispatcher.UIThread.RunJobs();
                        var buttons = card.GetVisualDescendants().OfType<Button>().ToArray();
                        var previousName = string.Format(LocalizationManager.Current.DashboardCarouselPrevious, title);
                        var nextName = string.Format(LocalizationManager.Current.DashboardCarouselNext, title);
                        var previous = buttons.Single(button => AutomationProperties.GetName(button) == previousName);
                        var next = buttons.Single(button => AutomationProperties.GetName(button) == nextName);
                        if (previousName == nextName || previous.IsEnabled || !next.IsEnabled)
                            throw new InvalidOperationException("Dashboard carousel arrow names or initial state are incorrect.");
                        if (!Equals(ToolTip.GetTip(previous), previousName) || !Equals(ToolTip.GetTip(next), nextName))
                            throw new InvalidOperationException("Dashboard carousel tooltips do not match their action names.");
                        next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if (testStrip.Offset.X <= 0 || !previous.IsEnabled)
                            throw new InvalidOperationException("Reduced-motion carousel did not advance immediately.");
                        previous.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if (testStrip.Offset.X != 0 || previous.IsEnabled)
                            throw new InvalidOperationException("Reduced-motion carousel did not return immediately.");
                        if (!next.Focus(NavigationMethod.Tab))
                            throw new InvalidOperationException("Dashboard carousel arrow could not receive focus.");
                        for (var step = 0; step < 4 && next.IsEnabled; step++)
                            next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if (next.IsEnabled || !previous.IsFocused)
                            throw new InvalidOperationException("Dashboard carousel lost focus at its forward boundary.");
                        for (var step = 0; step < 4 && previous.IsEnabled; step++)
                            previous.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        if (previous.IsEnabled || !next.IsFocused)
                            throw new InvalidOperationException("Dashboard carousel lost focus at its backward boundary.");
                    }
                    finally
                    {
                        testHost.Content = null;
                        testHost.Close();
                    }
                }
            }
            finally
            {
                LocalizationManager.Apply(originalLanguage);
            }
        }
    }
}

/// <summary>Holds synthetic view responses without contacting external services.</summary>
internal sealed class ViewRefreshHandler : HttpMessageHandler
{
    private int _requests;
    private int _albumBatches;
    private int _fullAlbums;
    /// <summary>Gets selected album batch requests.</summary>
    internal int AlbumBatches => Volatile.Read(ref _albumBatches);
    /// <summary>Gets complete album catalog requests.</summary>
    internal int FullAlbums => Volatile.Read(ref _fullAlbums);
    /// <summary>Gets the number of admitted synthetic requests.</summary>
    internal int Requests => Volatile.Read(ref _requests);
    /// <summary>Gets or sets an optional deterministic response gate.</summary>
    internal TaskCompletionSource? Pending { get; set; }
    /// <summary>Gets or sets the refreshed genre count.</summary>
    internal int NodeCount { get; set; } = 3;
    /// <summary>Gets or sets whether synthetic source requests fail.</summary>
    internal bool Fail { get; set; }
    /// <summary>Returns bounded synthetic metadata after the captured gate.</summary>
    /// <param name="request">Synthetic source request.</param>
    /// <param name="cancellationToken">Ignored to exercise obsolete responses.</param>
    /// <returns>The controlled synthetic response.</returns>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requests);
        var pending = Pending; var count = NodeCount;
        if (pending is not null) await pending.Task;
        if (Fail) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        var path = request.RequestUri!.AbsolutePath;
        if (path == "/api/albums/by-ids") Interlocked.Increment(ref _albumBatches);
        if (path == "/api/albums") Interlocked.Increment(ref _fullAlbums);
        var parent = request.RequestUri.Query.TrimStart('?').Split('&')
            .FirstOrDefault(parameter => parameter.StartsWith("parent=", StringComparison.Ordinal))?[7..];
        var parentJson = parent is null ? "null" : "\"" + Uri.UnescapeDataString(parent) + "\"";
        var payload = path switch
        {
            "/api/genres/cloud" => "{\"parentKey\":" + parentJson + ",\"breadcrumbKeys\":[],\"nodes\":[{\"key\":\"rock\",\"displayName\":\"Rock\",\"trackCount\":" + count +
                ",\"albumCount\":1,\"hasChildren\":true}],\"candidates\":[{\"trackId\":70001,\"genreKey\":\"rock\",\"isFavorite\":false}]}",
            "/api/tracks/by-ids" => "[{\"id\":70001,\"path\":\"synthetic-track.flac\",\"fileName\":\"synthetic-track.flac\",\"title\":\"Synthetic cloud track\",\"artist\":\"Synthetic source\",\"genre\":\"Rock\",\"albumId\":80001}]",
            "/api/albums/by-ids" => "[{\"id\":80001,\"album\":\"Synthetic selected album\",\"displayArtist\":\"Synthetic source\"}]",
            "/api/library/summary" => "{\"albumCount\":1,\"trackCount\":3,\"artistCount\":1,\"favoriteCount\":0}",
            "/api/scan" => "{}",
            _ => "[]"
        };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload) };
    }
}
