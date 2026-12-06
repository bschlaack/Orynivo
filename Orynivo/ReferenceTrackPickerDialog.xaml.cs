using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Orynivo.Localization;

namespace Orynivo;

/// <summary>
/// Small search dialog that lets the smart-playlist editor replace the similarity
/// reference track. The caller supplies the search callback, so the dialog never
/// touches the database or the network itself.
/// </summary>
public partial class ReferenceTrackPickerDialog : Window
{
    private DispatcherTimer? _searchTimer;
    private CancellationTokenSource? _searchCts;
    private bool _closed;

    /// <summary>Initializes a runtime-loader instance.</summary>
    public ReferenceTrackPickerDialog()
    {
        InitializeComponent();
        SearchTextBox.PropertyChanged += SearchTextBox_OnPropertyChanged;
        Closed += (_, _) =>
        {
            _closed = true;
            _searchTimer?.Stop();
            var search = _searchCts;
            _searchCts = null;
            search?.Cancel();
        };
        Opened += (_, _) =>
        {
            WindowChrome.ApplyTheme(this);
            if (ReadQuery().Length < 2)
                ShowStatus(LocalizationManager.Current.ReferenceTrackSearchHint);
            SearchTextBox.Focus();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape)
                return;

            e.Handled = true;
            Close(false);
        };
    }

    /// <summary>One selectable reference track.</summary>
    /// <param name="Label">Display label, for example <c>Title — Artist</c>.</param>
    /// <param name="SourceKey">Credential-free provider key such as <c>local</c> or <c>server:&lt;id&gt;</c>.</param>
    /// <param name="TrackId">Provider-local track identifier.</param>
    public sealed record Candidate(string Label, string SourceKey, long TrackId)
    {
        /// <summary>Returns the display label.</summary>
        /// <returns>The display label.</returns>
        public override string ToString() => Label;
    }

    /// <summary>
    /// Gets or sets the search callback supplied by the caller. Its token is
    /// cancelled when the query changes or the dialog closes.
    /// </summary>
    public Func<string, CancellationToken, Task<IReadOnlyList<Candidate>>>? Search { get; set; }

    /// <summary>Gets the confirmed reference track, or <see langword="null"/> when the user cancelled.</summary>
    public Candidate? Selected { get; private set; }

    private void SearchTextBox_OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != TextBox.TextProperty || _closed)
            return;

        _searchTimer?.Stop();
        var previousSearch = _searchCts;
        _searchCts = null;
        ResultsListBox.SelectedItem = null;
        ResultsListBox.ItemsSource = null;
        UseButton.IsEnabled = false;

        if (ReadQuery().Length < 2)
        {
            ShowStatus(LocalizationManager.Current.ReferenceTrackSearchHint);
        }
        else if (Search is not null)
        {
            ShowStatus(LocalizationManager.Current.ReferenceTrackSearching);
            _searchTimer ??= CreateSearchTimer();
            _searchTimer.Start();
        }
        else
        {
            StatusTextBlock.IsVisible = false;
        }

        previousSearch?.Cancel();
    }

    private string ReadQuery() => SearchTextBox.Text?.Trim() ?? string.Empty;

    private DispatcherTimer CreateSearchTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            _ = RunSearchAsync();
        };
        return timer;
    }

    private async Task RunSearchAsync()
    {
        var search = Search;
        if (_closed || search is null)
            return;

        var query = ReadQuery();
        if (query.Length < 2)
            return;

        using var request = new CancellationTokenSource();
        _searchCts = request;
        try
        {
            var results = await search(query, request.Token);
            if (_searchCts != request)
                return;
            ResultsListBox.ItemsSource = results;
            if (results.Count == 0)
                ShowStatus(LocalizationManager.Current.ReferenceTrackNotFound);
            else
                StatusTextBlock.IsVisible = false;
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            if (_searchCts != request)
                return;
            ResultsListBox.ItemsSource = null;
            ShowStatus(LocalizationManager.Current.ReferenceTrackNotFound);
        }
        finally
        {
            if (_searchCts == request)
                _searchCts = null;
        }
    }

    private void ShowStatus(string text)
    {
        StatusTextBlock.Text = text;
        StatusTextBlock.IsVisible = true;
    }

    private void ResultsListBox_OnSelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        UseButton.IsEnabled = ResultsListBox.SelectedItem is Candidate;

    private void ResultsListBox_OnDoubleTapped(object? sender, TappedEventArgs e) => Confirm();

    private void ResultsListBox_OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None)
            return;

        e.Handled = true;
        Confirm();
    }

    private void UseButton_OnClick(object? sender, RoutedEventArgs e) => Confirm();

    private void CancelButton_OnClick(object? sender, RoutedEventArgs e) => Close(false);

    private void Confirm()
    {
        if (ResultsListBox.SelectedItem is not Candidate candidate)
            return;
        Selected = candidate;
        Close(true);
    }
}
