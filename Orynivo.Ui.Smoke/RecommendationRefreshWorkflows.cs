using System.Collections;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Orynivo.Library;
using Orynivo.Localization;
using Orynivo.Streaming;

namespace Orynivo.Ui.Smoke;

/// <summary>Checks isolated recommendation recovery, request scope and retained presentation.</summary>
internal static class RecommendationRefreshWorkflows
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>Exercises production recommendation adapters using only synthetic profile history and HTTP.</summary>
    internal static void Run()
    {
        var originalProfile = AudioDatabase.ActiveProfileId;
        var window = new MainWindow();
        // The workflow owns source requests; unrelated periodic sidebar polling
        // must not enter its deterministic held gates or request measurements.
        ((DispatcherTimer?)Get(window, "_remoteScanPollTimer"))?.Stop();
        var settings = (AppSettings)Get(window, "_settings")!;
        var originalLanguage = settings.Language;
        var originalTheme = settings.Theme;
        using var handler = new RecommendationRequestHandler();
        using var transport = new HttpClient(handler);
        settings.ReduceMotion = true;
        settings.DashboardRecommendationStageView = false;
        settings.OrynivoServers = [Server("healthy"), Server("second")];
        typeof(OrynivoServerClient).GetField("_http", Private)!.SetValue(Get(window, "_orynivoClient"), transport);
        AudioDatabase.SetActiveProfile("synthetic-recommendation-refresh");
        using (var db = AudioDatabase.OpenDefault())
        {
            var history = db.RecordPlaybackStart("synthetic-recommendation-history", null, 120,
                title: "Synthetic history", subtitle: "Synthetic artist", album: "Synthetic history album",
                genre: RecommendationRequestHandler.Genre);
            db.RecordPlaybackEnd(history, 60, false);
        }
        Window? host = null;
        Panel? parent = null;
        ContentControl? section = null;
        var sectionIndex = -1;
        try
        {
            var before = handler.Counts;
            Finish(Show(window, "Dashboard"));
            var full = handler.Counts.Minus(before);
            section = Section(window, "DashboardRecommendationsSection");
            Check(full.Recommendations == 2 && full.Summaries > 0 && full.Media > 0 && full.Other > 0,
                "Full Dashboard measurement omitted an independent remote phase.");
            Console.WriteLine($"PASS: full Dashboard synthetic requests: recommendations={full.Recommendations}, " +
                $"summary={full.Summaries}, media={full.Media}, other={full.Other}");

            parent = (Panel)section.Parent!;
            sectionIndex = parent.Children.IndexOf(section);
            parent.Children.Remove(section);
            host = new Window { Width = 340, Height = 750, Content = section };
            host.Show();
            Dispatcher.UIThread.RunJobs();
            Check(HasCandidate(section), "Synthetic recommendation history did not rank the healthy source.");
            var stableSections = Sections(window).Where(item => !ReferenceEquals(item, section))
                .Select(item => item.Content).ToArray();
            var initialControls = section.GetVisualDescendants().OfType<ComboBox>().ToArray();

            handler.Fail = true;
            var retained = section.Content;
            before = handler.Counts;
            Finish(Refresh(window));
            CheckOnlyRecommendations(before, 2);
            Check(ReferenceEquals(retained, section.Content) && Status().Text == LocalizationManager.Current.RecommendationRefreshFailed &&
                Status().IsVisible && Retry().IsVisible && Retry().IsEnabled && HasCandidate(section),
                "Full recommendation failure did not retain healthy cards and retry.");
            Check(initialControls.SequenceEqual(section.GetVisualDescendants().OfType<ComboBox>()),
                "Failed targeted recommendation refresh replaced the filter controls.");
            CheckPresentation("error", LocalizationManager.Current.RecommendationRefreshFailed);
            CheckStableSections();

            // Headless key dispatch checks actual Tab traversal and Enter activation.
            var period = Filter("RecommendationPeriodFilter");
            var mood = Filter("RecommendationMoodFilter");
            Check(period.Focus(NavigationMethod.Tab), "Recommendation period did not admit keyboard focus.");
            Press(host, Key.Tab, PhysicalKey.Tab);
            Check(mood.IsFocused, "Recommendation filter Tab traversal did not reach Mood.");
            Check(Retry().Focus(NavigationMethod.Tab), "Recommendation retry did not admit keyboard focus.");
            handler.Fail = false;
            handler.Empty = true;
            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            before = handler.Counts;
            var retryCompletion = ObserveKeyboardRetry(host, Retry());
            Pump(() => handler.Counts.Recommendations >= before.Recommendations + 2);
            Check((bool)typeof(RetryCompletion).GetField("_started", Private)!.GetValue(retryCompletion)!,
                "Headless keyboard Retry did not establish its async-void completion observer.");
            Check(!retryCompletion.IsCompleted && !Retry().IsEnabled &&
                Status().Text == LocalizationManager.Current.RecommendationLoading && Status().IsVisible,
                "Held keyboard retry did not expose its loading state.");
            Check(Filter("RecommendationPeriodFilter").IsFocused,
                "Recommendation retry did not return focus to the period filter.");
            CheckPresentation("loading", LocalizationManager.Current.RecommendationLoading);
            CheckStableSections();
            handler.Pending.SetResult();
            try { Pump(() => retryCompletion.IsCompleted); }
            catch (InvalidOperationException)
            {
                var started = typeof(RetryCompletion).GetField("_started", Private)!.GetValue(retryCompletion);
                var operations = typeof(RetryCompletion).GetField("_operations", Private)!.GetValue(retryCompletion);
                throw new InvalidOperationException("Recommendation keyboard retry did not settle: " +
                    $"started={started}, operations={operations}, loading={Get(window, "_dashboardRecommendationFilterLoading")}, " +
                    $"active-loads={((IDictionary)Get(window, "_dashboardRefreshTasks")!).Count}.");
            }
            handler.Pending = null;
            CheckOnlyRecommendations(before, 2);
            Check(!Status().IsVisible && !Retry().IsVisible && !HasCandidate(section) &&
                section.GetVisualDescendants().OfType<TextBlock>()
                    .Any(text => text.Text == LocalizationManager.Current.RecommendationNoMatches),
                "Successful empty retry retained an error or failed to publish the empty result.");
            Check(Filter("RecommendationPeriodFilter").IsFocused,
                "Successful empty retry lost keyboard focus during publication.");
            Console.WriteLine("PASS: recommendation error to keyboard retry to successful empty result; async handler fully settled");

            handler.Empty = false;
            handler.FailedHost = "second.invalid";
            before = handler.Counts;
            Finish(Refresh(window));
            CheckOnlyRecommendations(before, 2);
            Check(HasCandidate(section) && Status().IsVisible && Retry().IsVisible && Retry().IsEnabled &&
                Status().Text == LocalizationManager.Current.RecommendationRefreshPartial,
                "One failed recommendation source discarded healthy candidates or hid partial recovery.");
            CheckPresentation("partial", LocalizationManager.Current.RecommendationRefreshPartial);
            CheckStableSections();
            handler.FailedHost = null;
            before = handler.Counts;
            var partialRetry = Observe(() => Retry().RaiseEvent(new RoutedEventArgs(Button.ClickEvent)));
            Pump(() => partialRetry.IsCompleted);
            CheckOnlyRecommendations(before, 2);
            Check(HasCandidate(section) && !Status().IsVisible && !Retry().IsVisible,
                "A recovered partial source retained its warning.");
            Console.WriteLine("PASS: partial source recommendations retain healthy cards and retry clears the warning");

            // A real filter SelectionChanged uses only recommendation requests too.
            before = handler.Counts;
            var filterCompletion = Observe(() => Filter("RecommendationMoodFilter").SelectedIndex = 1);
            Pump(() => filterCompletion.IsCompleted);
            CheckOnlyRecommendations(before, 2);
            CheckStableSections();
            Console.WriteLine("PASS: targeted filter/retry requests: recommendations=2, summary=0, media=0, other=0; unrelated controls retained");

            // Different filter identities admit a newer request independently of held old HTTP.
            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            handler.Empty = true;
            var staleGate = handler.Pending;
            before = handler.Counts;
            var oldFilter = Observe(() => Filter("RecommendationMoodFilter").SelectedIndex = 2);
            Pump(() => handler.Counts.Recommendations >= before.Recommendations + 2);
            handler.Pending = null;
            handler.Empty = false;
            var newerFilter = Observe(() => Filter("RecommendationMoodFilter").SelectedIndex = 3);
            Pump(() => newerFilter.IsCompleted);
            var currentContent = section.Content;
            Check(HasCandidate(section) && !Status().IsVisible, "New recommendation owner did not publish its candidates.");
            staleGate.SetResult();
            Pump(() => oldFilter.IsCompleted);
            Check(ReferenceEquals(currentContent, section.Content) && HasCandidate(section) && !Status().IsVisible && !Retry().IsVisible,
                "Obsolete empty recommendation completion overwrote the current filter result.");

            handler.Fail = true;
            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            before = handler.Counts;
            var staleFailure = Observe(() => Filter("RecommendationMoodFilter").SelectedIndex = 4);
            Pump(() => handler.Counts.Recommendations >= before.Recommendations + 2);
            var failureGate = handler.Pending;
            handler.Pending = null;
            handler.Fail = false;
            var successfulReplacement = Observe(() => Filter("RecommendationMoodFilter").SelectedIndex = 0);
            Pump(() => successfulReplacement.IsCompleted);
            currentContent = section.Content;
            failureGate.SetResult();
            Pump(() => staleFailure.IsCompleted);
            Check(ReferenceEquals(currentContent, section.Content) && !Status().IsVisible && !Retry().IsVisible,
                "Obsolete recommendation failure changed the newer success state.");

            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            handler.Empty = true;
            before = handler.Counts;
            currentContent = section.Content;
            var invalidated = Refresh(window);
            Pump(() => handler.Counts.Recommendations >= before.Recommendations + 2);
            Call(window, "InvalidateDashboardCatalogCache");
            handler.Pending.SetResult();
            Finish(invalidated);
            handler.Pending = null;
            Check(ReferenceEquals(currentContent, section.Content) && HasCandidate(section) &&
                Status().IsVisible && Status().Text == LocalizationManager.Current.RecommendationRefreshFailed &&
                Retry().IsVisible && Retry().IsEnabled && !(bool)Get(window, "_dashboardRecommendationFilterLoading")!,
                "Invalidated recommendation completion published stale data or stranded loading/retry.");
            CheckOnlyRecommendations(before, 2);
            handler.Empty = false;
            Finish(Refresh(window));
            Check(!Status().IsVisible && !Retry().IsVisible,
                "Invalidated recommendation refresh could not recover on a later request.");

            handler.Pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
            before = handler.Counts;
            var abandoned = Refresh(window);
            Pump(() => handler.Counts.Recommendations >= before.Recommendations + 2);
            Finish(Show(window, "Queue"));
            var destination = window.FindControl<DataGrid>("ContentDataGrid")!.ItemsSource;
            handler.Pending.SetResult();
            Finish(abandoned);
            handler.Pending = null;
            Check(ReferenceEquals(destination, window.FindControl<DataGrid>("ContentDataGrid")!.ItemsSource) &&
                !window.FindControl<ScrollViewer>("DashboardScrollViewer")!.IsVisible,
                "Late recommendation completion overwrote an independent destination.");
            Console.WriteLine("PASS: stale recommendation result/failure/navigation completions preserve the newer owner");

            void CheckOnlyRecommendations(RecommendationRequestCounts start, int expected)
            {
                var delta = handler.Counts.Minus(start);
                Check(delta.Recommendations == expected && delta.Summaries == 0 && delta.Media == 0 && delta.Other == 0,
                    "Targeted recommendation action requested unrelated Dashboard data.");
            }
            void CheckStableSections() => Check(stableSections.SequenceEqual(Sections(window)
                .Where(item => !ReferenceEquals(item, section)).Select(item => item.Content)),
                "Targeted recommendation refresh replaced unrelated Dashboard controls.");
            TextBlock Status() => (TextBlock)Get(window, "_dashboardRecommendationStatus")!;
            Button Retry() => (Button)Get(window, "_dashboardRecommendationRetry")!;
            ComboBox Filter(string name) => section.GetVisualDescendants().OfType<ComboBox>().Single(item => item.Name == name);
            void CheckPresentation(string state, string expected)
            {
                var presentationCounts = handler.Counts;
                var presentationScanPolls = handler.ScanPolls;
                var expectedKey = state == "error" ? nameof(LocalizationManager.Current.RecommendationRefreshFailed) :
                    state == "partial" ? nameof(LocalizationManager.Current.RecommendationRefreshPartial) :
                    nameof(LocalizationManager.Current.RecommendationLoading);
                foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
                {
                    settings.Theme = theme;
                    ThemeManager.Apply(theme);
                    foreach (var language in Enum.GetValues<Language>())
                    {
                        settings.Language = language;
                        LocalizationManager.Apply(language);
                        foreach (var width in new[] { 340d, 860d })
                        {
                            var scaling = width == 340 ? 2d : 1d;
                            Call(window, "RefreshDashboardPresentation");
                            host.Width = width;
                            host.SetRenderScaling(scaling);
                            host.Background = (IBrush)Application.Current!.Resources["AppContentBrush"]!;
                            Dispatcher.UIThread.RunJobs();
                            expected = (string)LocalizationManager.Current.GetType().GetProperty(expectedKey)!.GetValue(LocalizationManager.Current)!;
                            var status = Status();
                            var retry = Retry();
                            Check(status.IsVisible && status.Text == expected &&
                                AutomationProperties.GetLiveSetting(status) == AutomationLiveSetting.Polite &&
                                ControlAutomationPeer.CreatePeerForElement(status)?.GetName() == expected,
                                "Recommendation live status lost its current localized accessible text.");
                            Check(ControlAutomationPeer.CreatePeerForElement(retry)?.GetName() == LocalizationManager.Current.LibraryLoadRetry &&
                                retry.IsVisible && retry.IsEnabled == (state != "loading"),
                                "Recommendation retry peer or busy state did not follow presentation changes.");
                            foreach (var control in new Control[] { status, retry, Filter("RecommendationPeriodFilter"), Filter("RecommendationMoodFilter") })
                            {
                                var origin = control.TranslatePoint(default, section);
                                Check(origin.HasValue && origin.Value.X >= -1 && origin.Value.Y >= -1 &&
                                    origin.Value.X + control.Bounds.Width <= section.Bounds.Width + 1 &&
                                    origin.Value.Y + control.Bounds.Height <= section.Bounds.Height + 1 &&
                                    control.Bounds.Height > 0 && control.DesiredSize.Height <= control.Bounds.Height + 1,
                                    "Localized recommendation controls clipped or exceeded their bounded host.");
                            }
                            Check(Filter("RecommendationPeriodFilter").IsEnabled && Filter("RecommendationMoodFilter").IsEnabled,
                                "Recommendation presentation disabled the filters while loading or failed.");
                            if ((language == Language.German && theme == AppTheme.Dark && width == 340) ||
                                (language == Language.Hindi && theme == AppTheme.Light && width == 860))
                                ExportFrame(host, $"recommendation-{state}-{theme}-{language}-{width}-{scaling}x");
                        }
                    }
                }
                var presentationDelta = handler.Counts.Minus(presentationCounts);
                Check(handler.Counts == presentationCounts,
                    "Recommendation presentation changes requested source data: " +
                    $"recommendations={presentationDelta.Recommendations}, summary={presentationDelta.Summaries}, " +
                    $"media={presentationDelta.Media}, other={presentationDelta.Other}, " +
                    $"scan-status={handler.ScanPolls - presentationScanPolls}.");
                stableSections = Sections(window).Where(item => !ReferenceEquals(item, section))
                    .Select(item => item.Content).ToArray();
            }
        }
        finally
        {
            handler.ReleaseGates();
            ((DispatcherTimer?)Get(window, "_remoteScanPollTimer"))?.Stop();
            Call(window, "ResetDrilldownState", true);
            var pending = ((IDictionary)Get(window, "_dashboardRefreshTasks")!).Values.Cast<Task>().ToArray();
            Pump(() => pending.All(task => task.IsCompleted));
            foreach (var task in pending) _ = task.Exception;
            Finish((Task)Get(window, "_previewWriteTask")!);
            if (host is not null)
            {
                host.Content = null;
                host.Close();
            }
            if (section is not null && section.Parent is null && parent is not null)
                parent.Children.Insert(Math.Min(sectionIndex, parent.Children.Count), section);
            AudioDatabase.SetActiveProfile(originalProfile);
            LocalizationManager.Apply(originalLanguage);
            ThemeManager.Apply(originalTheme);
            Dispatcher.UIThread.RunJobs();
        }
        Console.WriteLine("PASS: recommendation live peers and bounded layout in seven languages, two themes, widths and scaling factors; headless keys only");
    }

    /// <summary>Creates a credential-free synthetic source identity.</summary>
    /// <param name="id">Fixed source identifier.</param>
    /// <returns>The isolated source configuration.</returns>
    private static OrynivoServerSettings Server(string id) => new()
        { Id = "recommendation-" + id, Name = "Synthetic recommendation source", BaseUrl = "https://" + id + ".invalid" };

    /// <summary>Gets one private production window field.</summary>
    /// <param name="window">Unshown synthetic owner.</param>
    /// <param name="name">Production field name.</param>
    /// <returns>The current field value.</returns>
    private static object? Get(MainWindow window, string name) => typeof(MainWindow).GetField(name, Private)!.GetValue(window);

    /// <summary>Invokes a private production window adapter.</summary>
    /// <param name="window">Unshown synthetic owner.</param>
    /// <param name="name">Production adapter name.</param>
    /// <param name="arguments">Adapter arguments.</param>
    /// <returns>The adapter result.</returns>
    private static object? Call(MainWindow window, string name, params object?[] arguments) =>
        typeof(MainWindow).GetMethod(name, Private)!.Invoke(window, arguments);

    /// <summary>Admits a top-level destination through production navigation.</summary>
    /// <param name="window">Unshown synthetic owner.</param>
    /// <param name="tag">Production destination tag.</param>
    /// <returns>The destination load.</returns>
    private static Task Show(MainWindow window, string tag) => (Task)Call(window, "ShowTopLevelViewAsync", tag)!;

    /// <summary>Admits a targeted recommendation refresh.</summary>
    /// <param name="window">Unshown synthetic owner.</param>
    /// <returns>The production refresh operation.</returns>
    private static Task Refresh(MainWindow window) => (Task)Call(window, "RefreshRecommendationFiltersAsync")!;

    /// <summary>Gets the stable production Dashboard section slots.</summary>
    /// <param name="window">Unshown synthetic owner.</param>
    /// <returns>The stable section hosts.</returns>
    private static ContentControl[] Sections(MainWindow window) => (ContentControl[])Get(window, "_dashboardSections")!;

    /// <summary>Resolves a section by its production constant instead of duplicated ordinal knowledge.</summary>
    /// <param name="window">Unshown synthetic owner.</param>
    /// <param name="name">Production section constant name.</param>
    /// <returns>The stable section host.</returns>
    private static ContentControl Section(MainWindow window, string name) => Sections(window)[(int)typeof(MainWindow)
        .GetField(name, BindingFlags.Static | BindingFlags.NonPublic)!.GetRawConstantValue()!];

    /// <summary>Checks for a ranked synthetic healthy candidate in the actual rendered recommendation controls.</summary>
    /// <param name="section">Production recommendation section.</param>
    /// <returns>Whether a healthy source candidate is visible.</returns>
    private static bool HasCandidate(Control section) => section.GetLogicalDescendants().OfType<TextBlock>()
        .Concat(section.GetVisualDescendants().OfType<TextBlock>())
        .Any(text => text.Text == "Synthetic recommended album");

    /// <summary>Tracks the complete async-void lifetime of a routed production action.</summary>
    /// <param name="action">Action that admits the handler on the UI thread.</param>
    /// <returns>The completion observer including the handler's finally block.</returns>
    private static RetryCompletion Observe(Action action)
    {
        var completion = new RetryCompletion();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(completion);
        try { action(); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        return completion;
    }

    /// <summary>Observes the real keyboard Retry inside Avalonia's raw-input synchronization-context scope.</summary>
    /// <param name="host">Isolated bounded control host.</param>
    /// <param name="retry">The actual focused production recovery button.</param>
    /// <returns>The completion observer for the async-void Click handler, including its finally block.</returns>
    private static RetryCompletion ObserveKeyboardRetry(Window host, Button retry)
    {
        var completion = new RetryCompletion();
        var previous = SynchronizationContext.Current;
        EventHandler<KeyEventArgs> capture = (_, args) =>
        {
            if (args.Key == Key.Enter)
                SynchronizationContext.SetSynchronizationContext(completion);
        };
        retry.AddHandler(InputElement.KeyDownEvent, capture, RoutingStrategies.Tunnel);
        try { Press(host, Key.Enter, PhysicalKey.Enter); }
        finally
        {
            retry.RemoveHandler(InputElement.KeyDownEvent, capture);
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        return completion;
    }

    /// <summary>Dispatches a bounded headless key press and release.</summary>
    /// <param name="host">Isolated control host.</param>
    /// <param name="key">Logical key.</param>
    /// <param name="physical">Physical key identity.</param>
    private static void Press(Window host, Key key, PhysicalKey physical)
    {
        host.KeyPress(key, RawInputModifiers.None, physical, null);
        host.KeyRelease(key, RawInputModifiers.None, physical, null);
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Pumps owned UI continuations until deterministic synthetic work settles.</summary>
    /// <param name="done">Observable completion condition.</param>
    /// <param name="condition">Fixed source expression naming the expected completion.</param>
    private static void Pump(Func<bool> done, [CallerArgumentExpression(nameof(done))] string? condition = null)
    {
        var deadline = Stopwatch.StartNew();
        while (!done() && deadline.Elapsed < TimeSpan.FromSeconds(15))
        { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
        Dispatcher.UIThread.RunJobs();
        Check(done(), $"Recommendation workflow did not settle its deterministic operation: {condition}.");
    }

    /// <summary>Settles a production task and observes any failure.</summary>
    /// <param name="task">Admitted production operation.</param>
    private static void Finish(Task task) { Pump(() => task.IsCompleted); task.GetAwaiter().GetResult(); }

    /// <summary>Rejects a failed fixture assertion using a fixed sanitized diagnostic.</summary>
    /// <param name="condition">Required invariant.</param>
    /// <param name="message">Fixed diagnostic containing no request or catalog data.</param>
    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }

    /// <summary>Optionally captures a synthetic bounded frame for local visual inspection.</summary>
    /// <param name="host">Isolated control host.</param>
    /// <param name="name">Fixed state, language, theme, width and scaling identity.</param>
    private static void ExportFrame(Window host, string name)
    {
        var directory = Environment.GetEnvironmentVariable("ORYNIVO_SMOKE_RENDER_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;
        Directory.CreateDirectory(directory);
        using var bitmap = host.CaptureRenderedFrame();
        Check(bitmap is not null, "Synthetic recommendation frame did not render.");
        using var stream = File.Create(Path.Combine(directory, name + ".png"));
        bitmap!.Save(stream, PngBitmapEncoderOptions.Default);
    }
}

/// <summary>Stores numeric synthetic request categories without retaining paths or credentials.</summary>
/// <param name="Recommendations">Recommendation candidate requests.</param>
/// <param name="Summaries">Library summary requests.</param>
/// <param name="Media">Recent album requests.</param>
/// <param name="Other">Other synthetic metadata requests.</param>
internal sealed record RecommendationRequestCounts(int Recommendations, int Summaries, int Media, int Other)
{
    /// <summary>Computes the request counts admitted after a previous observation.</summary>
    /// <param name="previous">Previous numeric observation.</param>
    /// <returns>The per-category request differences.</returns>
    internal RecommendationRequestCounts Minus(RecommendationRequestCounts previous) => new(
        Recommendations - previous.Recommendations, Summaries - previous.Summaries,
        Media - previous.Media, Other - previous.Other);
}

/// <summary>Controls independent recommendation source outcomes and cancellation-insensitive late responses.</summary>
internal sealed class RecommendationRequestHandler : HttpMessageHandler
{
    /// <summary>Gets the synthetic history genre used exclusively by this fixture's source candidates.</summary>
    internal const string Genre = "Synthetic recommendation workflow genre";
    private int _recommendations;
    private int _summaries;
    private int _media;
    private int _other;
    private int _scanPolls;
    private readonly ConcurrentBag<TaskCompletionSource> _gates = [];

    /// <summary>Gets the currently admitted numeric request observations.</summary>
    internal RecommendationRequestCounts Counts => new(Volatile.Read(ref _recommendations),
        Volatile.Read(ref _summaries), Volatile.Read(ref _media), Volatile.Read(ref _other));
    /// <summary>Gets separately classified periodic scan-status requests without retaining addresses.</summary>
    internal int ScanPolls => Volatile.Read(ref _scanPolls);
    /// <summary>Gets or sets the gate captured by subsequently admitted synthetic requests.</summary>
    internal TaskCompletionSource? Pending { get; set; }
    /// <summary>Gets or sets whether all subsequently admitted recommendation requests fail.</summary>
    internal bool Fail { get; set; }
    /// <summary>Gets or sets one synthetic host whose subsequently admitted requests fail.</summary>
    internal string? FailedHost { get; set; }
    /// <summary>Gets or sets whether subsequently admitted recommendation requests succeed empty.</summary>
    internal bool Empty { get; set; }

    /// <summary>Releases every captured response gate during teardown.</summary>
    internal void ReleaseGates() { foreach (var gate in _gates) gate.TrySetResult(); }

    /// <summary>Captures source outcomes before held responses and counts only fixed endpoint categories.</summary>
    /// <param name="request">Wholly synthetic source request, never retained or printed.</param>
    /// <param name="cancellationToken">Ignored to exercise deliberately obsolete HTTP completion.</param>
    /// <returns>The bounded synthetic response.</returns>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        if (path == "/api/scan") Interlocked.Increment(ref _scanPolls);
        var recommendation = path == "/api/albums/recommendation-candidates";
        var fail = Fail || request.RequestUri.Host == FailedHost;
        var empty = Empty;
        var gate = Pending;
        if (gate is not null) _gates.Add(gate);
        if (recommendation) Interlocked.Increment(ref _recommendations);
        else if (path == "/api/library/summary") Interlocked.Increment(ref _summaries);
        else if (path == "/api/albums/recent") Interlocked.Increment(ref _media);
        else Interlocked.Increment(ref _other);
        if (gate is not null) await gate.Task;
        if (fail) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        var payload = recommendation && !empty
            ? "[{\"id\":970001,\"title\":\"Synthetic recommended album\",\"artist\":\"Synthetic recommended artist\",\"genres\":\"" + Genre + "\",\"averageBpm\":100}]"
            : path == "/api/library/summary" ? "{\"albumCount\":1,\"trackCount\":1,\"artistCount\":1,\"favoriteCount\":0}"
            : "[]";
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(payload) };
    }
}
