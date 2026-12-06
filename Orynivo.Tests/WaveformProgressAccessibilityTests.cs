using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Input;
using Orynivo.Controls;
using Xunit;

namespace Orynivo.Tests;

/// <summary>Checks waveform keyboard and assistive seek admission without audio hardware.</summary>
public sealed class WaveformProgressAccessibilityTests
{
    /// <summary>Standard slider keys clamp positions and request transport seeks.</summary>
    /// <param name="key">Slider command.</param>
    /// <param name="expected">Expected playback position in seconds.</param>
    [Theory]
    [InlineData(Key.Left, 5)]
    [InlineData(Key.Right, 15)]
    [InlineData(Key.Home, 0)]
    [InlineData(Key.End, 20)]
    [InlineData(Key.PageDown, 0)]
    [InlineData(Key.PageUp, 20)]
    public void KeyboardRequestsBoundedSeek(Key key, double expected)
    {
        var control = new WaveformProgressControl { Maximum = 20, Value = 10 };
        var requests = 0;
        control.SeekRequested += (_, _) => requests++;
        var input = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key };
        control.RaiseEvent(input);
        Assert.True(control.Focusable);
        Assert.True(input.Handled);
        Assert.Equal(expected, control.Value);
        Assert.Equal(1, requests);
    }

    /// <summary>Automation exposes an adjustable range and disabled controls reject seeks.</summary>
    [Fact]
    public void AutomationUsesSameSeekRequestAndRespectsDisabledState()
    {
        var control = new WaveformProgressControl { Maximum = 100, Value = 10 };
        var peer = ControlAutomationPeer.CreatePeerForElement(control)!;
        var range = peer.GetProvider<IRangeValueProvider>();
        Assert.NotNull(range);
        var requests = 0;
        control.SeekRequested += (_, _) => requests++;
        range.SetValue(30);
        Assert.Equal(30, range.Value);
        Assert.Equal(100, range.Maximum);
        Assert.Equal(1, requests);
        control.IsEnabled = false;
        Assert.True(range.IsReadOnly);
        range.SetValue(60);
        Assert.Equal(30, range.Value);
        Assert.Equal(1, requests);
    }
}
