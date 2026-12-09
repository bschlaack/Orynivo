using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Orynivo;
using Orynivo.Localization;

namespace Orynivo.Ui.Smoke;

/// <summary>Verifies the compiled artist-profile lookup dialog keeps its action text centered.</summary>
internal static class ArtistProfileDialogWorkflows
{
    /// <summary>Runs the bounded, synthetic dialog layout check.</summary>
    internal static void Run()
    {
        var dialog = new ArtistProfileSearchDialog("Synthetic artist");
        var content = (Control)dialog.Content!;
        var host = new Window { Width = 520, Height = 320, Content = content };
        try
        {
            host.Show();
            Dispatcher.UIThread.RunJobs();
            content.Measure(new Size(520, 320));
            content.Arrange(new Rect(0, 0, 520, content.DesiredSize.Height));
            Dispatcher.UIThread.RunJobs();

            var buttons = content.GetVisualDescendants().OfType<Button>().ToList();
            Check(buttons.Count == 2, "Artist-profile dialog must expose two action buttons.");

            var cancel = buttons.Single(button =>
                string.Equals(button.Content as string, LocalizationManager.Current.Cancel, StringComparison.Ordinal));
            var load = buttons.Single(button =>
                string.Equals(button.Content as string,
                    LocalizationManager.Current.ArtistProfileSearchLoad, StringComparison.Ordinal));

            CheckCentered(cancel);
            CheckCentered(load);
            Check(Math.Abs(cancel.Bounds.Y - load.Bounds.Y) < 0.5 &&
                  Math.Abs(cancel.Bounds.Height - load.Bounds.Height) < 0.5,
                "Artist-profile dialog action buttons must share one baseline and height.");
            Check(cancel.Bounds.Right < load.Bounds.Left,
                "Artist-profile dialog action buttons must remain in reading order.");
        }
        finally
        {
            host.Close();
        }

        Console.WriteLine("PASS: artist-profile dialog action text is centered in both buttons");
    }

    /// <summary>Checks the realized button text against the button center on both axes.</summary>
    /// <param name="button">Compiled action button.</param>
    private static void CheckCentered(Button button)
    {
        Check(button.HorizontalContentAlignment == HorizontalAlignment.Center,
            "Artist-profile dialog button must declare centered horizontal content.");
        Check(button.VerticalContentAlignment == VerticalAlignment.Center,
            "Artist-profile dialog button must declare centered vertical content.");

        var text = button.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault()
            ?? throw new InvalidOperationException("Artist-profile dialog button lacks realized text.");
        var center = text.TranslatePoint(
            new Point(text.Bounds.Width / 2, text.Bounds.Height / 2), button)
            ?? throw new InvalidOperationException("Artist-profile dialog button text cannot be measured.");
        var expectedX = button.Bounds.Width / 2;
        var expectedY = button.Bounds.Height / 2;
        Check(Math.Abs(center.X - expectedX) < 1.0 && Math.Abs(center.Y - expectedY) < 1.0,
            "Artist-profile dialog button text is not centered.");
    }

    /// <summary>Throws when a synthetic layout assertion fails.</summary>
    /// <param name="condition">Assertion result.</param>
    /// <param name="message">Fixed diagnostic text.</param>
    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
