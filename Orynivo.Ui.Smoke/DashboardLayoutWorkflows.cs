using System.Collections;
using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Orynivo;
using Orynivo.Controls;
using Orynivo.Library;

namespace Orynivo.Ui.Smoke;

/// <summary>Checks bounded Dashboard geometry with synthetic cards and compiled hover styles.</summary>
internal static class DashboardLayoutWorkflows
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>Exercises replay hover and responsive recommendation contours without showing MainWindow.</summary>
    internal static void Run()
    {
        CheckReplayHover();
        CheckResponsiveStage();
        CheckContinuousMotion();
        CheckCircularMotion();
        CheckProjectivePointerInput();
    }

    /// <summary>Checks actual pointer styles without changing the replay row or its content geometry.</summary>
    private static void CheckReplayHover()
    {
        var window = new MainWindow();
        var entry = new DailyHistoryEntry(1, null, "https://synthetic.invalid/track.flac",
            DateTime.UnixEpoch, 60, 120, "track", "Synthetic replay title",
            "Synthetic artist", "Synthetic album", null, null, null);
        typeof(MainWindow).GetMethod("DashboardBuildDirectReplay", Private)!.Invoke(window, [entry]);
        var panel = window.FindControl<Panel>("DashboardPanel")!;
        var surface = panel.Children.OfType<Border>().Last();
        panel.Children.Remove(surface);
        var styles = window.Styles.OfType<Style>()
            .Where(style => style.Selector?.ToString()?.Contains("motionCard", StringComparison.Ordinal) == true)
            .Select(style => (Style: style, Index: window.Styles.IndexOf(style))).ToArray();
        Check(styles.Length >= 3, "The compiled card hover styles were not available.");
        var host = new Window { Width = 700, Height = 190, Content = surface };
        foreach (var (style, _) in styles)
        {
            window.Styles.Remove(style);
            host.Styles.Add(style);
        }
        try
        {
            host.Show();
            Dispatcher.UIThread.RunJobs();
            CheckHover(surface, false);
            host.Content = null;
            var item = new ListBoxItem { Content = surface, Padding = new Thickness(20) };
            host.Content = item;
            Dispatcher.UIThread.RunJobs();
            CheckHover(item, true);

            void CheckHover(Control pointerTarget, bool ancestorOnly)
            {
                host.MouseMove(new Point(-10, -10));
                Dispatcher.UIThread.RunJobs();
                var controls = new[] { surface }.Concat(surface.GetVisualDescendants().OfType<Control>()).ToArray();
                var before = controls.Select(control => control.Bounds).ToArray();
                var thickness = surface.BorderThickness;
                var brush = surface.BorderBrush;
                var point = pointerTarget.TranslatePoint(new Point(2, pointerTarget.Bounds.Height / 2), host)!.Value;
                host.MouseMove(point);
                Dispatcher.UIThread.RunJobs();
                Check(pointerTarget.IsPointerOver && (!ancestorOnly || !surface.IsPointerOver),
                    ancestorOnly ? "Synthetic ancestor hover did not activate the intended compiled card selector."
                        : "Synthetic direct hover did not activate the intended compiled card selector.");
                Check(thickness == new Thickness(1) && surface.BorderThickness == thickness &&
                    controls.Select(control => control.Bounds).SequenceEqual(before),
                    "Hover changed the replay border, row size or content position.");
                Check(surface.BorderBrush is LinearGradientBrush && !ReferenceEquals(surface.BorderBrush, brush),
                    "The stable replay border lost its visible hover feedback.");
                host.MouseMove(new Point(-10, -10));
                Dispatcher.UIThread.RunJobs();
                Check(surface.BorderThickness == thickness &&
                    controls.Select(control => control.Bounds).SequenceEqual(before),
                    "Leaving replay hover changed its row geometry.");
            }
        }
        finally
        {
            host.Content = null;
            host.Close();
            foreach (var (style, index) in styles)
            {
                host.Styles.Remove(style);
                window.Styles.Insert(index, style);
            }
        }
        Console.WriteLine("PASS: compiled replay and ancestor hover preserve geometry and gradient feedback");
    }

    /// <summary>Checks adaptive card counts, real transformed contours and resize recovery.</summary>
    private static void CheckResponsiveStage()
    {
        var window = new MainWindow();
        var settings = (AppSettings)typeof(MainWindow).GetField("_settings", Private)!.GetValue(window)!;
        settings.ReduceMotion = true;
        var albumType = typeof(MainWindow).GetNestedType("DashboardAlbum", BindingFlags.NonPublic)!;
        var albums = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(albumType))!;
        foreach (var id in Enumerable.Range(1, 16))
            albums.Add(Activator.CreateInstance(albumType, (long)id, $"Synthetic album {id}",
                "Synthetic artist", null, 0L, null, null, false, false, null, null));
        var stage = (Grid)typeof(MainWindow).GetMethod("DashboardCreateRecommendationStage", Private)!
            .Invoke(window, [albums])!;
        var host = new Window
        {
            Width = 340, SizeToContent = SizeToContent.Height, Content = stage,
            Background = (IBrush?)Application.Current?.FindResource("AppContentBrush")
        };
        // Keep dynamic template themes identical to the real MainWindow rather
        // than falling back to Fluent defaults in the isolated geometry host.
        foreach (var resource in window.Resources)
            host.Resources.Add(resource.Key, resource.Value);
        var styles = window.Styles.ToArray();
        foreach (var style in styles)
        {
            window.Styles.Remove(style);
            host.Styles.Add(style);
        }
        try
        {
            host.Show();
            Dispatcher.UIThread.RunJobs();
            var counts = new List<int>();
            foreach (var width in new[] { 340, 900, 1650, 3374, 900, 340, 3374 })
            {
                host.Width = width;
                Dispatcher.UIThread.RunJobs();
                var viewport = (Grid)stage.Children[1];
                var flow = (AlbumCoverFlowPanel)viewport.Children.Single();
                var cards = flow.Children.OfType<Border>().Where(card => card.IsVisible && card.Opacity > 0.02).ToArray();
                Check(cards.Length is >= 1 and <= 9 && cards.Length % 2 == 1,
                    "Recommendation stage did not use a bounded symmetric set of cards.");
                Check(cards.Select(card => ((ContentRow)((Control)card.Child!).DataContext!).Id).Distinct().Count() == cards.Length,
                    "Recommendation stage repeated an album in the visible frame.");
                var center = cards.Single(card => card.Child is Control { IsHitTestVisible: true });
                Check(center.Child is Control { IsEnabled: true },
                    "The stationary center album did not re-enable its action controls.");
                Check(!center.RenderTransform!.Value.ContainsPerspective() &&
                    cards.Where(card => !ReferenceEquals(card, center)).All(card =>
                        card.RenderTransform!.Value.ContainsPerspective()),
                    "Stage cards did not use front-facing center and genuine perspective side projections.");
                Check(cards.Where(card => !ReferenceEquals(card, center)).All(card =>
                    card.Child is Control child &&
                    !child.IsEnabled &&
                    KeyboardNavigation.GetTabNavigation(child) == KeyboardNavigationMode.None),
                    "Responsive stage previews entered the keyboard tab order.");
                var outlines = cards.Select(card => Contour((Control)card.Child!, viewport)).OrderBy(rect => rect.Center.X).ToArray();
                Check(outlines.All(rect => rect.Left >= 3 && rect.Top >= 3 &&
                        rect.Right <= viewport.Bounds.Width - 3 && rect.Bottom <= viewport.Bounds.Height - 3),
                    $"A transformed recommendation card contour was clipped at width {width}, viewport {viewport.Bounds.Size}: " +
                    string.Join("; ", outlines.Select(rect => $"({rect.Left:F3},{rect.Top:F3})-({rect.Right:F3},{rect.Bottom:F3})")));
                var centerOutline = Contour((Control)center.Child!, viewport);
                Check(Math.Abs(centerOutline.Center.X - viewport.Bounds.Width / 2) <= 1,
                    "Recommendation stage moved its active album away from the center.");
                Check(cards.Where(card => !ReferenceEquals(card, center)).All(card =>
                        Contour((Control)card.Child!, viewport).Top > centerOutline.Top),
                    "The active recommendation card lost its visible lift above side albums.");
                if (width == 3374)
                {
                    Check(cards.Length == 9 && centerOutline.Width >= 210,
                        "The ultra-wide stage lacked nine substantial album cards.");
                    for (var index = 1; index < outlines.Length; index++)
                        Check(outlines[index].Left - outlines[index - 1].Right <= centerOutline.Width,
                            "The ultra-wide stage left an excessive gap between neighboring cards.");
                }
                counts.Add(cards.Length);
                ExportFrame(host, $"dashboard-stage-{width}");
            }
            Check(counts[0] < counts[3] && counts[0] <= counts[1] && counts[1] <= counts[2] &&
                counts[2] <= counts[3] && counts[1] == counts[4] && counts[0] == counts[5] && counts[3] == counts[6],
                "Recommendation stage did not adapt or recover its card count after resizing.");
            var liveViewport = (Grid)stage.Children[1];
            var liveFlow = (AlbumCoverFlowPanel)liveViewport.Children.Single();
            var next = stage.GetVisualDescendants().OfType<Button>()
                .Single(button => button.Name == "RecommendationStageNext");
            var originalIndex = liveFlow.SelectedIndex;
            settings.ReduceMotion = false;
            Check(next.Focus(NavigationMethod.Tab), "Stage navigation did not admit focus before resize.");
            next.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            host.Width = 900;
            Dispatcher.UIThread.RunJobs();
            Check(liveViewport.Children.Count == 1 && ReferenceEquals(liveViewport.Children[0], liveFlow) &&
                next.IsFocused && liveFlow.SelectedIndex != originalIndex,
                "Resizing a moving stage lost its persistent panel, admitted album or navigation focus.");
            var resizedIndex = liveFlow.SelectedIndex;
            next.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var deadline = Stopwatch.StartNew();
            while (liveFlow.IsMoving && deadline.Elapsed < TimeSpan.FromSeconds(5))
            {
                // Pump the production frame adapter; headless RunJobs alone does
                // not establish native dispatcher timer scheduling behavior.
                liveFlow.AdvanceAnimation();
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(5);
            }
            Dispatcher.UIThread.RunJobs();
            Check(!liveFlow.IsMoving && ReferenceEquals(liveViewport.Children.Single(), liveFlow) &&
                next.IsFocused && liveFlow.SelectedIndex != resizedIndex,
                "A superseded stage animation replaced or stranded the newer frame.");
        }
        finally
        {
            host.Content = null;
            host.Close();
            foreach (var style in styles)
            {
                host.Styles.Remove(style);
                window.Styles.Add(style);
            }
            host.Resources = new ResourceDictionary();
        }
        Console.WriteLine("PASS: recommendation stage adapts through ultra-wide resize with complete transformed borders");
    }

    /// <summary>Checks continuous geometry, retargeting and teardown using the production clock seam.</summary>
    private static void CheckContinuousMotion()
    {
        var clock = new CoverFlowClock();
        var animate = true;
        var notifications = new List<int>();
        var flow = new AlbumCoverFlowPanel(7, index => new Border
        {
            Width = 180, Height = 300, DataContext = index,
            Child = new Button { Content = index.ToString(), Focusable = true }
        }, notifications.Add, () => animate, clock);
        var host = new Window { Width = 900, Height = 500, Content = flow };
        try
        {
            host.Show();
            Dispatcher.UIThread.RunJobs();
            var original = flow.Children.OfType<Border>().Single(shell => Equals(shell.DataContext, 0));
            var identity = original.Child;
            var initialMatrix = original.RenderTransform!.Value;
            flow.MoveBy(1);
            Check(flow.IsMoving && ReferenceEquals(original.Child, identity),
                "Cover-flow admission replaced the existing album control or skipped animation.");
            clock.Advance(TimeSpan.FromMilliseconds(90));
            flow.AdvanceAnimation();
            Dispatcher.UIThread.RunJobs();
            var midpoint = original.RenderTransform!.Value;
            var halfway = flow.VisualPosition;
            Check(flow.IsMoving && flow.AnimationProgress is > 0 and < 1 && halfway is > 0 and < 1,
                "The injected midpoint did not produce an intermediate continuous album position.");
            Check(midpoint.ContainsPerspective() && midpoint != initialMatrix &&
                Math.Abs(midpoint.M13 - initialMatrix.M13) > 0.0000001,
                "The existing album did not continuously rotate into a projective side pose.");
            var beforePoint = initialMatrix.Transform(new Point(90, 150));
            var middlePoint = midpoint.Transform(new Point(90, 150));
            Check(Math.Abs(beforePoint.X - middlePoint.X) > 0.1 &&
                Math.Abs(beforePoint.Y - middlePoint.Y) > 0.1,
                "The existing album did not translate and change lift during its transition.");
            flow.MoveBy(1);
            Check(Math.Abs(flow.VisualPosition - halfway) < 0.000001 &&
                original.RenderTransform!.Value == midpoint,
                "Retargeting jumped the current projective pose to a stale endpoint.");
            flow.MoveBy(1);
            flow.MoveBy(-1);
            Check(flow.SelectedIndex == 2 && ReferenceEquals(original.Child, identity),
                "Rapid repeated navigation lost its newest target or persistent album control.");
            clock.Advance(TimeSpan.FromSeconds(1));
            flow.AdvanceAnimation();
            Dispatcher.UIThread.RunJobs();
            Check(!flow.IsMoving && Math.Abs(flow.VisualPosition - 2) < 0.000001,
                "Retargeted cover-flow motion failed to settle at its newest target.");
            var animatedEndpoint = original.RenderTransform!.Value;
            animate = false;
            flow.SelectIndex(0);
            flow.SelectIndex(2);
            Dispatcher.UIThread.RunJobs();
            Check(!flow.IsMoving && original.RenderTransform!.Value == animatedEndpoint &&
                ReferenceEquals(original.Child, identity),
                "Reduced motion changed the projective endpoint or replaced the album control.");
            animate = true;
            flow.MoveBy(1);
            Check(flow.IsMoving, "The teardown fixture did not admit its final transition.");
            host.Content = null;
            Dispatcher.UIThread.RunJobs();
            var detached = flow.Children.OfType<Border>()
                .Select(shell => shell.RenderTransform!.Value).ToArray();
            var notificationCount = notifications.Count;
            clock.Advance(TimeSpan.FromSeconds(10));
            flow.AdvanceAnimation();
            Dispatcher.UIThread.RunJobs();
            Check(!flow.IsMoving && notificationCount == notifications.Count &&
                flow.Children.OfType<Border>().Select(shell => shell.RenderTransform!.Value).SequenceEqual(detached),
                "A detached cover-flow panel retained animation or published late geometry updates.");

            if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("ORYNIVO_SMOKE_RENDER_DIR")))
            {
                var sourceWindow = new MainWindow();
                var albumType = typeof(MainWindow).GetNestedType("DashboardAlbum", BindingFlags.NonPublic)!;
                var template = (IDataTemplate)sourceWindow.FindResource("AlbumArtworkCardTemplate")!;
                var builder = typeof(MainWindow).GetMethod("BuildRecentAlbumCard", Private)!;
                var albums = Enumerable.Range(1, 9).Select(id => Activator.CreateInstance(albumType,
                    (long)id, $"Synthetic album {id}", "Synthetic artist", null, 0L, null, null,
                    false, false, null, null)).ToArray();
                var frames = new AlbumCoverFlowPanel(albums.Length,
                    index => (Control)builder.Invoke(sourceWindow, [albums[index], template])!,
                    _ => { }, () => true, clock);
                var styles = sourceWindow.Styles.ToArray();
                foreach (var resource in sourceWindow.Resources)
                    host.Resources.Add(resource.Key, resource.Value);
                foreach (var style in styles)
                {
                    sourceWindow.Styles.Remove(style);
                    host.Styles.Add(style);
                }
                try
                {
                    host.Width = 1280;
                    host.Height = 600;
                    host.Background = (IBrush?)Application.Current?.FindResource("AppContentBrush");
                    host.Content = frames;
                    Dispatcher.UIThread.RunJobs();
                    frames.MoveBy(1);
                    for (var frame = 0; frame <= 12; frame++)
                    {
                        if (frame > 0) clock.Advance(TimeSpan.FromMilliseconds(30));
                        frames.AdvanceAnimation();
                        Dispatcher.UIThread.RunJobs();
                        ExportFrame(host, $"coverflow-motion-{frame:00}");
                    }
                    frames.MoveBy(-1);
                    for (var frame = 13; frame <= 24; frame++)
                    {
                        clock.Advance(TimeSpan.FromMilliseconds(30));
                        frames.AdvanceAnimation();
                        Dispatcher.UIThread.RunJobs();
                        ExportFrame(host, $"coverflow-motion-{frame:00}");
                    }
                }
                finally
                {
                    host.Content = null;
                    foreach (var style in styles)
                    {
                        host.Styles.Remove(style);
                        sourceWindow.Styles.Add(style);
                    }
                    host.Resources = new ResourceDictionary();
                }
            }
        }
        finally
        {
            host.Content = null;
            host.Close();
        }
        Console.WriteLine("PASS: persistent projective cover-flow cards animate continuously, retarget safely and stop on detach");
    }

    /// <summary>Checks signed two-album navigation and opacity-safe four-album wrap seams.</summary>
    private static void CheckCircularMotion()
    {
        foreach (var count in new[] { 2, 4 })
        {
            var clock = new CoverFlowClock();
            var flow = new AlbumCoverFlowPanel(count,
                index => new Border { Width = 180, Height = 300, DataContext = index },
                _ => { }, () => true, clock);
            var host = new Window { Width = 900, Height = 500, Content = flow };
            try
            {
                host.Show();
                Dispatcher.UIThread.RunJobs();
                var identities = flow.Children.ToArray();
                for (var step = 1; step <= count; step++)
                {
                    var start = flow.VisualPosition;
                    flow.MoveBy(1);
                    // Cubic easing reaches the half-slot seam at this elapsed time.
                    var seamTicks = (long)(TimeSpan.FromMilliseconds(360).Ticks * (1 - Math.Pow(0.5, 1d / 3)));
                    clock.Advance(TimeSpan.FromTicks(seamTicks - 10));
                    flow.AdvanceAnimation();
                    var before = flow.Children.OfType<Border>().ToDictionary(
                        shell => (int)shell.DataContext!,
                        shell => (Shell: shell, Matrix: shell.RenderTransform!.Value, shell.Opacity));
                    Check(flow.IsMoving && flow.VisualPosition > start,
                        "Repeated forward navigation reversed the continuous album direction.");
                    clock.Advance(TimeSpan.FromTicks(20));
                    flow.AdvanceAnimation();
                    foreach (var shell in flow.Children.OfType<Border>())
                    {
                        var previous = before[(int)shell.DataContext!];
                        Check(ReferenceEquals(previous.Shell, shell),
                            "A circular seam replaced a surviving album control.");
                        if (previous.Opacity <= 0.02 || shell.Opacity <= 0.02) continue;
                        foreach (var point in new[] { default(Point), new Point(180, 300) })
                        {
                            var oldPoint = previous.Matrix.Transform(point);
                            var newPoint = shell.RenderTransform!.Value.Transform(point);
                            Check(Math.Abs(oldPoint.X - newPoint.X) < 0.01 &&
                                Math.Abs(oldPoint.Y - newPoint.Y) < 0.01,
                                "A visible album snapped across a fractional circular seam.");
                        }
                    }
                    clock.Advance(TimeSpan.FromSeconds(1));
                    flow.AdvanceAnimation();
                    Check(!flow.IsMoving && Math.Abs(flow.VisualPosition - step) < 0.000001 &&
                        flow.SelectedIndex == step % count && flow.Children.SequenceEqual(identities),
                        "Circular navigation lost its signed position, unique albums or persistent controls.");
                }
            }
            finally
            {
                host.Content = null;
                host.Close();
            }
        }
        Console.WriteLine("PASS: two- and four-album rails preserve forward direction, unique controls and continuous wrap seams");
    }

    /// <summary>Dispatches real headless pointer input through a projected preview and an active button.</summary>
    private static void CheckProjectivePointerInput()
    {
        var actions = 0;
        var buttons = new Dictionary<int, Button>();
        var flow = new AlbumCoverFlowPanel(5, index =>
        {
            var button = new Button { Content = index.ToString() };
            button.Click += (_, _) => actions++;
            buttons.Add(index, button);
            return new Border
            {
                Width = 180, Height = 300, DataContext = index,
                Background = Brushes.SlateBlue, Child = button
            };
        }, _ => { }, () => false);
        var host = new Window { Width = 900, Height = 500, Content = flow };
        try
        {
            host.Show();
            Dispatcher.UIThread.RunJobs();
            var center = flow.Children.OfType<Border>().Single(shell => Equals(shell.DataContext, 0));
            var preview = flow.Children.OfType<Border>().Single(shell => Equals(shell.DataContext, 1));
            Check(preview.RenderTransform!.Value.ContainsPerspective() &&
                preview.Child is Control { IsEnabled: false },
                "The pointer fixture did not expose a disabled projective preview card.");
            // The far outside edge of the right-hand preview remains uncovered
            // by the front card; transform the actual local point through its
            // homography rather than assuming an affine screen rectangle.
            var previewPoint = preview.TranslatePoint(new Point(170, 150), host)!.Value;
            var centerBounds = Contour((Control)center.Child!, host);
            Check(previewPoint.X > centerBounds.Right + 1,
                "The preview pointer fixture chose a point covered by the active album.");
            host.MouseMove(previewPoint);
            host.MouseDown(previewPoint, MouseButton.Left);
            host.MouseUp(previewPoint, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Check(flow.SelectedIndex == 1 && !flow.IsMoving && actions == 0,
                "Projective preview pointer input failed to select its album or invoked a disabled action.");

            flow.SelectIndex(0);
            Dispatcher.UIThread.RunJobs();
            var activeButton = buttons[0];
            Check(activeButton.IsEffectivelyEnabled &&
                ((Control)center.Child!).IsHitTestVisible,
                "The active center button did not regain ordinary pointer input.");
            var buttonPoint = activeButton.TranslatePoint(new Point(
                activeButton.Bounds.Width / 2, activeButton.Bounds.Height / 2), host)!.Value;
            host.MouseMove(buttonPoint);
            host.MouseDown(buttonPoint, MouseButton.Left);
            host.MouseUp(buttonPoint, MouseButton.Left);
            Dispatcher.UIThread.RunJobs();
            Check(flow.SelectedIndex == 0 && actions == 1,
                "A projective shell intercepted the active center button's ordinary action.");
        }
        finally
        {
            host.Content = null;
            host.Close();
        }
        Console.WriteLine("PASS: projective preview pointer input selects albums and center buttons retain ordinary actions");
    }

    /// <summary>Supplies deterministic monotonic time to the production animation tick.</summary>
    private sealed class CoverFlowClock : TimeProvider
    {
        private long _timestamp;

        /// <summary>Gets the number of monotonic ticks per second.</summary>
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        /// <summary>Returns the current synthetic monotonic timestamp.</summary>
        /// <returns>The accumulated elapsed-time ticks.</returns>
        public override long GetTimestamp() => _timestamp;

        /// <summary>Advances the animation clock without sleeping or depending on dispatcher cadence.</summary>
        /// <param name="elapsed">The monotonic duration to add.</param>
        internal void Advance(TimeSpan elapsed) => _timestamp += elapsed.Ticks;
    }

    /// <summary>Transforms all four real template-card corners into the clipping viewport.</summary>
    /// <param name="card">The album template root under its projective card shell.</param>
    /// <param name="viewport">The actual stage clipping ancestor.</param>
    /// <returns>The axis-aligned contour containing every transformed corner.</returns>
    private static Rect Contour(Control card, Visual viewport)
    {
        var points = new[] { new Point(0, 0), new Point(card.Bounds.Width, 0),
            new Point(0, card.Bounds.Height), new Point(card.Bounds.Width, card.Bounds.Height) }
            .Select(point => card.TranslatePoint(point, viewport)!.Value).ToArray();
        return new Rect(new Point(points.Min(point => point.X), points.Min(point => point.Y)),
            new Point(points.Max(point => point.X), points.Max(point => point.Y)));
    }

    /// <summary>Optionally exports synthetic responsive frames for local visual inspection.</summary>
    /// <param name="host">Bounded stage host.</param>
    /// <param name="name">Fixed viewport identity without library metadata.</param>
    private static void ExportFrame(Window host, string name)
    {
        var directory = Environment.GetEnvironmentVariable("ORYNIVO_SMOKE_RENDER_DIR");
        if (string.IsNullOrWhiteSpace(directory)) return;
        Directory.CreateDirectory(directory);
        using var bitmap = host.CaptureRenderedFrame();
        Check(bitmap is not null, "Synthetic dashboard stage frame did not render.");
        using var stream = File.Create(Path.Combine(directory, name + ".png"));
        bitmap!.Save(stream, PngBitmapEncoderOptions.Default);
    }

    /// <summary>Rejects a geometry regression with a fixed, credential-free diagnostic.</summary>
    /// <param name="condition">Expected invariant.</param>
    /// <param name="message">Fixed failure diagnostic.</param>
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
