using System.Collections.ObjectModel;
using System.IO;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Orynivo.Library;
using Orynivo.Localization;

namespace Orynivo;

/// <summary>
/// Dialog for manually searching Fanart.tv first and Wikimedia Commons as a fallback,
/// using an editable artist query.
/// </summary>
public partial class ArtistImageSearchWindow : Window
{

    private readonly ObservableCollection<ArtistImageSearchResultViewModel> _results = [];
    private readonly DispatcherTimer _busyTimer;
    private readonly string[] _busyFrames = ["⠋", "⠙", "⠹", "⠸", "⠼", "⠴", "⠦", "⠧", "⠇", "⠏"];
    private readonly string _fanartTvApiKey;
    private int _busyFrameIndex;
    private CancellationTokenSource? _searchCancellation;
    private bool _isClosed;

    /// <summary>Gets the image selected by the user, or <see langword="null"/>.</summary>
    public ArtistImageDownload? SelectedResult { get; private set; }

    /// <summary>
    /// Initializes a runtime-loader instance with an empty artist query.
    /// </summary>
    public ArtistImageSearchWindow()
        : this(string.Empty, null)
    {
    }

    /// <summary>Initializes a new artist-image search dialog with an editable initial query.</summary>
    /// <param name="artistName">Initial artist-image search query.</param>
    /// <param name="fanartTvApiKey">Optional Fanart.tv API key used before the Wikimedia fallback.</param>
    public ArtistImageSearchWindow(string artistName, string? fanartTvApiKey)
    {
        InitializeComponent();
        _fanartTvApiKey = fanartTvApiKey?.Trim() ?? string.Empty;
        QueryTextBox.Text = artistName;
        ResultsListBox.ItemsSource = _results;
        _busyTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
        _busyTimer.Tick += (_, _) =>
        {
            _busyFrameIndex = (_busyFrameIndex + 1) % _busyFrames.Length;
            BusyIndicatorTextBlock.Text = _busyFrames[_busyFrameIndex];
        };
        Opened += (_, _) => WindowChrome.ApplyTheme(this);
        Loaded += async (_, _) =>
        {
            QueryTextBox.Focus();
            QueryTextBox.SelectAll();
            await SearchAsync();
        };
        QueryTextBox.KeyDown += QueryTextBox_OnKeyDown;
        Closed += (_, _) =>
        {
            _isClosed = true;
            var cancellation = _searchCancellation;
            _searchCancellation = null;
            cancellation?.Cancel();
            _busyTimer.Stop();
            ClearResults();
        };
    }

    private async void SearchAgainButton_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        await SearchAsync();

    private async void QueryTextBox_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        e.Handled = true;
        await SearchAsync();
    }

    /// <summary>Searches providers while allowing only the latest live request to publish UI state.</summary>
    /// <returns>A task completing when this request finishes or is superseded.</returns>
    private async Task SearchAsync()
    {
        if (_isClosed)
            return;

        using var cancellation = new CancellationTokenSource();
        var previousCancellation = _searchCancellation;
        _searchCancellation = cancellation;
        previousCancellation?.Cancel();
        var cancellationToken = cancellation.Token;
        ClearResults();
        BusyIndicatorTextBlock.IsVisible = true;
        StatusTextBlock.Text = LocalizationManager.Current.ArtistImageSearchRunning;
        _busyTimer.Start();
        try
        {
            var query = QueryTextBox.Text?.Trim() ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(_fanartTvApiKey))
            {
                try
                {
                    var fanartResult = await FanartTvArtistImageService.FindBestAsync(
                        query,
                        null,
                        _fanartTvApiKey,
                        cancellationToken);
                    if (!IsCurrentSearch(cancellation))
                        return;
                    if (fanartResult is not null)
                    {
                        _results.Add(new ArtistImageSearchResultViewModel(
                            fanartResult,
                            CreateBitmap(fanartResult.ImageData),
                            query,
                            "Fanart.tv",
                            null));
                        StatusTextBlock.Text = string.Empty;
                        return;
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch
                {
                    // Fanart.tv is preferred, but a provider failure must not prevent the Wikimedia fallback.
                }
            }

            if (!IsCurrentSearch(cancellation))
                return;

            var results = await ArtistImageSearchService.SearchAsync(query, cancellationToken);
            if (!IsCurrentSearch(cancellation))
                return;
            foreach (var result in results)
            {
                _results.Add(new ArtistImageSearchResultViewModel(
                    new ArtistImageDownload(result.ImageData, result.MimeType, result.SourceUrl),
                    CreateBitmap(result.ImageData),
                    result.Title,
                    result.Attribution ?? "Wikimedia Commons",
                    result.License));
            }

            StatusTextBlock.Text = _results.Count == 0
                ? LocalizationManager.Current.ArtistImageSearchNoResults
                : string.Empty;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Superseded and closed requests no longer own visible state.
        }
        catch
        {
            if (IsCurrentSearch(cancellation))
                StatusTextBlock.Text = LocalizationManager.Current.ArtistImageSearchFailed;
        }
        finally
        {
            if (IsCurrentSearch(cancellation))
            {
                _searchCancellation = null;
                _busyTimer.Stop();
                BusyIndicatorTextBlock.IsVisible = false;
            }
        }
    }

    /// <summary>Checks whether a request still owns this open dialog's search state.</summary>
    /// <param name="cancellation">The cancellation source identifying the request.</param>
    /// <returns>Whether this is the latest request and the dialog remains open.</returns>
    private bool IsCurrentSearch(CancellationTokenSource cancellation)
        => !_isClosed && ReferenceEquals(_searchCancellation, cancellation)
            && !cancellation.IsCancellationRequested;

    /// <summary>Removes the old results and releases their preview bitmaps.</summary>
    private void ClearResults()
    {
        var oldResults = _results.ToArray();
        _results.Clear();
        foreach (var result in oldResults)
            result.Image.Dispose();
    }

    private void UseSelectedImageButton_OnClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (ResultsListBox.SelectedItem is not ArtistImageSearchResultViewModel selected)
            return;

        SelectedResult = selected.Result;
        Close(true);
    }

    private static Bitmap CreateBitmap(byte[] data)
    {
        using var stream = new MemoryStream(data);
        return new Bitmap(stream);
    }
}

/// <summary>
/// Presentation wrapper for one ArtistImageSearchWindow result. It lives outside the window so XAML
/// can name it in an <c>x:DataType</c> directive, which compiled bindings require
/// (a nested private type cannot be referenced from XAML).
/// </summary>
internal sealed record ArtistImageSearchResultViewModel(
    ArtistImageDownload Result,
    Bitmap Image,
    string Title,
    string? Attribution,
    string? License)
{
}
