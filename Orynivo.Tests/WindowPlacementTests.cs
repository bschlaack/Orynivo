using Avalonia;
using Xunit;

namespace Orynivo.Tests;

/// <summary>Checks scaled work-area geometry without opening a desktop window.</summary>
public sealed class WindowPlacementTests
{
    /// <summary>Keeps the native frame and bottom transport within a scaled 720p display.</summary>
    [Fact]
    public void ScaledWorkArea_ReservesNativeDecorations()
    {
        var workArea = new PixelRect(0, 0, 1280, 720);
        var decoration = new Size(16, 40);
        var client = MainWindow.GetAvailableWindowClientSize(workArea, 1.5, decoration);
        Assert.Equal(1280 / 1.5 - 16, client.Width, 6);
        Assert.Equal(440, client.Height);
        Assert.True(client.Height < 600);
        var frame = new Size(client.Width + decoration.Width, client.Height + decoration.Height);
        Assert.Equal(new PixelPoint(0, 0), MainWindow.ClampWindowPosition(
            new PixelPoint(120, 80), workArea, frame, 1.5));
        Assert.True(frame.Height * 1.5 <= workArea.Height);
    }

    /// <summary>Retains ordinary placement while recovering bounds on a monitor left of primary.</summary>
    [Fact]
    public void NegativeMonitorCoordinates_ClampOnlyOutsideBounds()
    {
        var workArea = new PixelRect(-1920, -200, 1920, 1040);
        var frame = new Size(1100, 760);
        var ordinary = new PixelPoint(-1800, -100);
        Assert.Equal(ordinary, MainWindow.ClampWindowPosition(ordinary, workArea, frame, 1));
        Assert.Equal(new PixelPoint(-1100, 80), MainWindow.ClampWindowPosition(
            new PixelPoint(-50, 700), workArea, frame, 1));
        Assert.Equal(new PixelPoint(-1920, -200), MainWindow.ClampWindowPosition(
            new PixelPoint(-2400, -500), workArea, frame, 1));
    }

    /// <summary>Uses the whole work area before native frame metrics are available.</summary>
    [Fact]
    public void NormalDisplay_PreservesAvailableClientSpace()
    {
        Assert.Equal(new Size(1920, 1040), MainWindow.GetAvailableWindowClientSize(
            new PixelRect(0, 0, 1920, 1040), 1, default));
    }
}
