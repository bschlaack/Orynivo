using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

namespace Orynivo;

/// <summary>Responsive title and search layout for the desktop shell.</summary>
public partial class MainWindow
{
    /// <summary>Observes the shell and toolbar labels for responsive header layout.</summary>
    private void InitializeCompactDashboardHeader()
    {
        SizeChanged += (_, _) => UpdateCompactDashboardHeader();
        ContentHeaderBorder.SizeChanged += (_, _) => UpdateCompactDashboardHeader();
        var observedControls = ContentHeaderControls.Children.Concat(
            new Control[]
            {
                DashboardScrollViewer, ContentTitleTextBlock, ContentCountTextBlock,
                InfiniteMixStatusTextBlock, LibraryRefreshButton, SearchScopeTextBlock,
                BackButton, SaveSmartPlaylistLabel
            });
        foreach (var control in observedControls)
            control.PropertyChanged += (_, args) =>
        {
            if (args.Property == IsVisibleProperty || args.Property == TextBlock.TextProperty ||
                args.Property == ContentControl.ContentProperty ||
                args.Property == TextBlock.FontSizeProperty ||
                args.Property == TextBlock.FontFamilyProperty ||
                args.Property == TextBlock.FontWeightProperty)
                Dispatcher.UIThread.Post(UpdateCompactDashboardHeader);
        };
        UpdateCompactDashboardHeader();
    }

    /// <summary>Adapts the search field to the available space in Dashboard and Tracks headers.</summary>
    private void UpdateCompactDashboardHeader()
    {
        var availableWidth = Math.Max(0, ContentHeaderBorder.Bounds.Width - 56);
        var titleMeasure = new TextBlock
        {
            Text = ContentTitleTextBlock.Text,
            FontFamily = ContentTitleTextBlock.FontFamily,
            FontSize = ContentTitleTextBlock.FontSize,
            FontWeight = ContentTitleTextBlock.FontWeight
        };
        titleMeasure.Measure(Size.Infinity);
        var titleWidth = titleMeasure.DesiredSize.Width;
        var hasStatus = !string.IsNullOrEmpty(ContentCountTextBlock.Text) ||
            InfiniteMixStatusTextBlock.IsVisible || LibraryRefreshButton.IsVisible;
        var hasAdditionalControls = ContentHeaderControls.Children.Any(control =>
            control.IsVisible && !ReferenceEquals(control, SearchTextBox) &&
            !ReferenceEquals(control, SearchScopeTextBlock.Parent));
        var compact = ClientSize.Height <= 640 && ClientSize.Width <= 900 &&
            DashboardScrollViewer.IsVisible && SearchTextBox.IsVisible &&
            !BackButton.IsVisible &&
            !hasStatus && !hasAdditionalControls && !SearchScopeTextBlock.IsVisible &&
            availableWidth >= titleWidth + 256;
        ContentHeaderBorder.Padding = compact
            ? new Thickness(28, 10)
            : new Thickness(28, 19);
        Grid.SetRow(ContentHeaderControls, compact ? 0 : 1);
        Grid.SetColumn(ContentHeaderControls, compact ? 2 : 0);
        Grid.SetColumnSpan(ContentHeaderControls, compact ? 1 : 3);
        ContentHeaderControls.Margin = compact ? default : new Thickness(0, 12, 0, 0);
        SearchTextBox.Width = compact
            ? Math.Min(352, availableWidth - titleWidth - 16)
            : TrackFilterButton.IsVisible && SearchTextBox.IsVisible
                ? MeasureTracksSearchWidth(availableWidth)
                : 352;
        SearchTextBox.Margin = compact ? default : new Thickness(0, 0, 8, 8);
        ContentTitleTextBlock.VerticalAlignment = compact
            ? VerticalAlignment.Center
            : VerticalAlignment.Top;
    }

    /// <summary>Fits search beside the Tracks controls while preserving a usable field width.</summary>
    /// <param name="availableWidth">The logical width inside the header padding.</param>
    /// <returns>The search field width, excluding its margin.</returns>
    private double MeasureTracksSearchWidth(double availableWidth)
    {
        const double preferredWidth = 352;
        const double minimumInlineWidth = 256;
        const double searchMargin = 8;
        var controlsWidth = 0d;
        foreach (var control in ContentHeaderControls.Children.TakeWhile(control =>
                     !ReferenceEquals(control, SearchTextBox)).Where(control => control.IsVisible))
        {
            control.Measure(Size.Infinity);
            controlsWidth += control.DesiredSize.Width;
        }

        var inlineWidth = Math.Floor(availableWidth - controlsWidth - searchMargin);
        var searchWidth = inlineWidth >= minimumInlineWidth
            ? inlineWidth
            : Math.Max(0, availableWidth - searchMargin);
        return Math.Min(preferredWidth, searchWidth);
    }
}
