using Avalonia;
using Avalonia.Controls;

namespace Orynivo;

/// <summary>Fits dialog client bounds and native decorations to the current monitor.</summary>
internal static class WindowWorkArea
{
    /// <summary>Keeps the dialog within the scaled work area as its display changes.</summary>
    /// <param name="window">The dialog to constrain.</param>
    internal static void Track(Window window)
    {
        var minimum = new Size(window.MinWidth, window.MinHeight);

        void Fit(bool reposition)
        {
            var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
            if (screen is null)
                return;

            var client = window.ClientSize;
            var frame = window.FrameSize ?? client;
            var decoration = new Size(Math.Max(0, frame.Width - client.Width),
                Math.Max(0, frame.Height - client.Height));
            var available = MainWindow.GetAvailableWindowClientSize(
                screen.WorkingArea, screen.Scaling, decoration);
            window.MinWidth = Math.Min(minimum.Width, available.Width);
            window.MinHeight = Math.Min(minimum.Height, available.Height);
            window.MaxWidth = available.Width;
            window.MaxHeight = available.Height;
            if (window.WindowState != WindowState.Normal)
                return;

            var sizeToContent = window.SizeToContent;
            var width = Math.Clamp(double.IsFinite(window.Width) ? window.Width : client.Width,
                window.MinWidth, available.Width);
            var height = Math.Clamp(double.IsFinite(window.Height) ? window.Height : client.Height,
                window.MinHeight, available.Height);
            if (!sizeToContent.HasFlag(SizeToContent.Width) && window.Width != width)
                window.Width = width;
            if (!sizeToContent.HasFlag(SizeToContent.Height) && window.Height != height)
                window.Height = height;
            if (reposition)
            {
                var position = MainWindow.ClampWindowPosition(window.Position, screen.WorkingArea,
                    new Size(width + decoration.Width, height + decoration.Height), screen.Scaling);
                if (window.Position != position)
                    window.Position = position;
            }
        }

        void OnScreensChanged(object? sender, EventArgs e) => Fit(true);

        window.Opened += (_, _) =>
        {
            Fit(true);
            window.Screens.Changed += OnScreensChanged;
        };
        window.Closed += (_, _) => window.Screens.Changed -= OnScreensChanged;
        window.ScalingChanged += (_, _) => Fit(true);
        window.PositionChanged += (_, _) => Fit(false);
    }
}
