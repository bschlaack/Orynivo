using System.Collections;
using System.Diagnostics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Orynivo;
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
                var deck = (Grid)viewport.Children.Single();
                var cards = deck.Children.OfType<Border>().Where(card => card.IsVisible).ToArray();
                Check(cards.Length is >= 1 and <= 9 && cards.Length % 2 == 1,
                    "Recommendation stage did not use a bounded symmetric set of cards.");
                Check(cards.Select(card => ((ContentRow)((Control)card.Child!).DataContext!).Id).Distinct().Count() == cards.Length,
                    "Recommendation stage repeated an album in the visible frame.");
                var center = cards.Single(card => card.Child is Control { IsHitTestVisible: true });
                Check(cards.Where(card => !ReferenceEquals(card, center)).All(card =>
                    card.Child is Control child &&
                    KeyboardNavigation.GetTabNavigation(child) == KeyboardNavigationMode.None),
                    "Responsive stage previews entered the keyboard tab order.");
                var outlines = cards.Select(card => Contour((Control)card.Child!, viewport)).OrderBy(rect => rect.Center.X).ToArray();
                Check(outlines.All(rect => rect.Left >= 3 && rect.Top >= 3 &&
                        rect.Right <= viewport.Bounds.Width - 3 && rect.Bottom <= viewport.Bounds.Height - 3),
                    "A transformed recommendation card contour was clipped by its viewport.");
                var centerOutline = Contour((Control)center.Child!, viewport);
                Check(Math.Abs(centerOutline.Center.X - viewport.Bounds.Width / 2) <= 1,
                    "Recommendation stage moved its active album away from the center.");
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
            var next = stage.GetVisualDescendants().OfType<Button>()
                .Single(button => button.Name == "RecommendationStageNext");
            var originalId = CenterId();
            settings.ReduceMotion = false;
            Check(next.Focus(NavigationMethod.Tab), "Stage navigation did not admit focus before resize.");
            next.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            host.Width = 900;
            Dispatcher.UIThread.RunJobs();
            Check(liveViewport.Children.Count == 1 && liveViewport.Children[0].IsEnabled && next.IsFocused &&
                CenterId() != originalId, "Resizing a moving stage lost its admitted album or navigation focus.");
            var resizedId = CenterId();
            next.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
            var deadline = Stopwatch.StartNew();
            while (liveViewport.Children.Count != 1 && deadline.Elapsed < TimeSpan.FromSeconds(5))
            { Dispatcher.UIThread.RunJobs(); Thread.Sleep(5); }
            Dispatcher.UIThread.RunJobs();
            Check(liveViewport.Children.Count == 1 && liveViewport.Children[0].IsEnabled &&
                next.IsFocused && CenterId() != resizedId,
                "A superseded stage animation replaced or disabled the newer frame.");

            long? CenterId() => ((ContentRow)((Control)((Grid)liveViewport.Children.Last()).Children
                .OfType<Border>().Single(card => card.Child is Control { IsHitTestVisible: true }).Child!).DataContext!).Id;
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

    /// <summary>Transforms all four real template-card corners into the clipping viewport.</summary>
    /// <param name="card">The scaled, skewed or rotated album template root.</param>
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
