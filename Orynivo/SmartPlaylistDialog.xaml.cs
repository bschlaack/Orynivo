using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Orynivo.Library;
using Orynivo.Localization;

namespace Orynivo;

/// <summary>
/// Collects the name, filters, history rules, ordering, and result limit for a smart playlist.
/// </summary>
public partial class SmartPlaylistDialog : Window
{
    private readonly SmartPlaylistCriteria _initialCriteria;
    private string? _similarityReferenceLabel;
    private bool _similarityReferenceCleared;
    private (string SourceKey, long TrackId)? _similarityReferenceOverride;
    private DispatcherTimer? _previewTimer;
    private CancellationTokenSource? _previewCts;

    /// <summary>Gets the confirmed playlist name.</summary>
    public string? PlaylistName { get; private set; }

    /// <summary>Gets the confirmed smart-playlist criteria.</summary>
    public SmartPlaylistCriteria? Criteria { get; private set; }

    /// <summary>
    /// Gets or sets an optional resolver that counts how many tracks match the current criteria,
    /// used for the live preview. When <see langword="null"/> the preview line stays hidden
    /// (e.g. for remote smart playlists that cannot be resolved ad hoc). Set by the caller
    /// before the dialog is shown.
    /// A null result denotes unavailable source data and shows an unavailable-count message.
    /// </summary>
    public Func<SmartPlaylistCriteria, CancellationToken, Task<int?>>? CountResolver { get; set; }

    /// <summary>
    /// Gets or sets a callback that lets the user choose a replacement reference
    /// track for a similarity smart playlist.
    /// </summary>
    public Func<Task<ReferenceTrackPickerDialog.Candidate?>>? ReferenceTrackPicker { get; set; }

    /// <summary>
    /// Initializes a runtime-loader instance with empty criteria.
    /// </summary>
    public SmartPlaylistDialog()
        : this(new SmartPlaylistCriteria(), string.Empty)
    {
    }

    /// <summary>
    /// Initializes the dialog with the current name and criteria of an existing smart playlist.
    /// </summary>
    /// <param name="initialCriteria">Criteria used to prepopulate the dialog.</param>
    /// <param name="playlistName">Current smart-playlist display name.</param>
    /// <param name="similarityReferenceLabel">
    /// Readable label for the configured similarity reference track, or
    /// <see langword="null"/> when the criteria has no reference.
    /// </param>
    public SmartPlaylistDialog(
        SmartPlaylistCriteria initialCriteria,
        string playlistName,
        string? similarityReferenceLabel = null)
    {
        _initialCriteria = initialCriteria;
        _similarityReferenceLabel = similarityReferenceLabel;
        InitializeComponent();
        NameTextBox.Text = playlistName;
        CreateButton.IsEnabled = !string.IsNullOrWhiteSpace(playlistName);
        PopulateFields();
        WirePreviewTriggers();
        Opened += (_, _) =>
        {
            WindowChrome.ApplyTheme(this);
            FitToCurrentWorkArea(true);
            NameTextBox.Focus();
            SchedulePreview();
        };
        ScalingChanged += (_, _) => FitToCurrentWorkArea(true);
        PositionChanged += (_, _) => FitToCurrentWorkArea(false);
        Screens.Changed += OnScreensChanged;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close(false);
        };
        Closed += (_, _) =>
        {
            Screens.Changed -= OnScreensChanged;
            _previewTimer?.Stop();
            _previewCts?.Cancel();
            _previewCts?.Dispose();
            _previewCts = null;
        };
    }

    /// <summary>Refits the dialog when the available displays change.</summary>
    /// <param name="sender">The screen collection raising the change.</param>
    /// <param name="e">The display-change notification.</param>
    private void OnScreensChanged(object? sender, EventArgs e) => FitToCurrentWorkArea(true);

    /// <summary>Keeps the native frame and pinned actions inside the scaled work area.</summary>
    /// <param name="reposition">Whether to recover off-screen placement.</param>
    private void FitToCurrentWorkArea(bool reposition)
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
            return;

        var frame = FrameSize ?? ClientSize;
        var decoration = new Size(Math.Max(0, frame.Width - ClientSize.Width),
            Math.Max(0, frame.Height - ClientSize.Height));
        var available = MainWindow.GetAvailableWindowClientSize(
            screen.WorkingArea, screen.Scaling, decoration);
        MinWidth = Math.Min(620, available.Width);
        MinHeight = Math.Min(620, available.Height);
        MaxWidth = available.Width;
        MaxHeight = available.Height;
        if (WindowState != WindowState.Normal)
            return;

        var width = Math.Clamp(double.IsFinite(Width) ? Width : ClientSize.Width,
            MinWidth, available.Width);
        var height = Math.Clamp(double.IsFinite(Height) ? Height : ClientSize.Height,
            MinHeight, available.Height);
        if (Width != width)
            Width = width;
        if (Height != height)
            Height = height;
        if (reposition)
        {
            var position = MainWindow.ClampWindowPosition(Position, screen.WorkingArea,
                new Size(width + decoration.Width, height + decoration.Height), screen.Scaling);
            if (Position != position)
                Position = position;
        }
    }

    private void PopulateFields()
    {
        FavoritesOnlyCheckBox.IsChecked = _initialCriteria.FavoritesOnly;
        SearchTextTextBox.Text = _initialCriteria.SearchText;
        GenresTextBox.Text = string.Join(", ", _initialCriteria.Genres);
        FormatsTextBox.Text = string.Join(", ", _initialCriteria.Formats);
        BitratesTextBox.Text = string.Join(", ", _initialCriteria.Bitrates);
        SourcesTextBox.Text = string.Join(", ", _initialCriteria.SourceKeys);
        MinimumYearTextBox.Text = FormatNumber(_initialCriteria.MinimumYear);
        MaximumYearTextBox.Text = FormatNumber(_initialCriteria.MaximumYear);
        ArtistTextBox.Text = _initialCriteria.ArtistContains;
        AlbumTextBox.Text = _initialCriteria.AlbumContains;
        MinimumDurationTextBox.Text = FormatNumber(_initialCriteria.MinimumDurationSeconds / 60d);
        MaximumDurationTextBox.Text = FormatNumber(_initialCriteria.MaximumDurationSeconds / 60d);
        AddedWithinDaysTextBox.Text = FormatNumber(_initialCriteria.AddedWithinDays);
        PlayedWithinDaysTextBox.Text = FormatNumber(_initialCriteria.PlayedWithinDays);
        NeverPlayedCheckBox.IsChecked = _initialCriteria.NeverPlayed;
        MinimumPlayCountTextBox.Text = FormatNumber(_initialCriteria.MinimumPlayCount);
        MaximumPlayCountTextBox.Text = FormatNumber(_initialCriteria.MaximumPlayCount);
        ResultLimitTextBox.Text = FormatNumber(_initialCriteria.ResultLimit);

        SortOrderComboBox.ItemsSource = new[]
        {
            new SortOrderOption(SmartPlaylistSortOrder.Title, LocalizationManager.Current.SmartPlaylistSortTitle),
            new SortOrderOption(SmartPlaylistSortOrder.Random, LocalizationManager.Current.SmartPlaylistSortRandom),
            new SortOrderOption(SmartPlaylistSortOrder.LastPlayedNewest, LocalizationManager.Current.SmartPlaylistSortLastPlayed),
            new SortOrderOption(SmartPlaylistSortOrder.LeastRecentlyPlayed, LocalizationManager.Current.SmartPlaylistSortLeastRecentlyPlayed)
        };
        SortOrderComboBox.SelectedItem = ((IEnumerable<SortOrderOption>)SortOrderComboBox.ItemsSource)
            .First(option => option.Value == _initialCriteria.SortOrder);

        var hasReference = !string.IsNullOrWhiteSpace(_initialCriteria.SimilaritySourceKey) &&
                           _initialCriteria.SimilarityTrackId.HasValue;
        SimilarityReferencePanel.IsVisible = hasReference;
        if (hasReference)
        {
            SimilarityReferenceTextBlock.Text = _similarityReferenceLabel
                ?? $"{_initialCriteria.SimilaritySourceKey} · {_initialCriteria.SimilarityTrackId}";
            SimilarityMinimumScoreTextBox.Text = FormatNumber(_initialCriteria.SimilarityMinimumScore);
        }
    }

    /// <summary>Lets the user replace the similarity reference track through the picker.</summary>
    /// <param name="sender">The choose action.</param>
    /// <param name="e">Click details.</param>
    private async void ChooseSimilarityReferenceButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (ReferenceTrackPicker is null)
            return;
        var candidate = await ReferenceTrackPicker();
        if (candidate is null)
            return;

        _similarityReferenceOverride = (candidate.SourceKey, candidate.TrackId);
        _similarityReferenceCleared = false;
        _similarityReferenceLabel = candidate.Label;
        SimilarityReferenceTextBlock.Text = candidate.Label;
        SimilarityReferencePanel.IsVisible = true;
        SchedulePreview();
    }

    /// <summary>Removes the similarity reference from the criteria being edited.</summary>
    /// <param name="sender">The clear action.</param>
    /// <param name="e">Click details.</param>
    private void ClearSimilarityReferenceButton_OnClick(object? sender, RoutedEventArgs e)
    {
        _similarityReferenceCleared = true;
        SimilarityReferencePanel.IsVisible = false;
        SchedulePreview();
    }

    private void NameTextBox_OnTextChanged(object? sender, TextChangedEventArgs e)
        => CreateButton.IsEnabled = !string.IsNullOrWhiteSpace(NameTextBox.Text);

    private void CreateButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!TryBuildCriteria(out var criteria))
            return;

        PlaylistName = NameTextBox.Text?.Trim();
        Criteria = criteria;
        Close(true);
    }

    private void CancelButton_OnClick(object? sender, RoutedEventArgs e) => Close(false);

    private bool TryBuildCriteria(out SmartPlaylistCriteria criteria)
    {
        if (TryBuildCriteriaCore(out criteria))
        {
            ValidationTextBlock.IsVisible = false;
            return true;
        }

        ValidationTextBlock.Text = LocalizationManager.Current.InvalidSmartPlaylistCriteria;
        ValidationTextBlock.IsVisible = true;
        return false;
    }

    private bool TryBuildCriteriaCore(out SmartPlaylistCriteria criteria)
    {
        criteria = new SmartPlaylistCriteria();
        if (!TryOptionalInt(MinimumYearTextBox.Text, out var minimumYear) ||
            !TryOptionalInt(MaximumYearTextBox.Text, out var maximumYear) ||
            !TryOptionalDouble(MinimumDurationTextBox.Text, out var minimumDurationMinutes) ||
            !TryOptionalDouble(MaximumDurationTextBox.Text, out var maximumDurationMinutes) ||
            !TryOptionalInt(AddedWithinDaysTextBox.Text, out var addedWithinDays) ||
            !TryOptionalInt(PlayedWithinDaysTextBox.Text, out var playedWithinDays) ||
            !TryOptionalInt(MinimumPlayCountTextBox.Text, out var minimumPlayCount) ||
            !TryOptionalInt(MaximumPlayCountTextBox.Text, out var maximumPlayCount) ||
            !TryOptionalInt(ResultLimitTextBox.Text, out var resultLimit) ||
            !TryOptionalDouble(SimilarityMinimumScoreTextBox.Text, out var similarityMinimumScore) ||
            !IsSimilarityScoreValid(similarityMinimumScore) ||
            !TryIntegerList(BitratesTextBox.Text, out var bitrates) ||
            !IsPositive(minimumYear) ||
            !IsPositive(maximumYear) ||
            !IsNonNegative(minimumDurationMinutes) ||
            !IsNonNegative(maximumDurationMinutes) ||
            !IsPositive(addedWithinDays) ||
            !IsPositive(playedWithinDays) ||
            !IsNonNegative(minimumPlayCount) ||
            !IsNonNegative(maximumPlayCount) ||
            !IsPositive(resultLimit) ||
            minimumYear > maximumYear ||
            minimumDurationMinutes > maximumDurationMinutes ||
            minimumPlayCount > maximumPlayCount ||
            (NeverPlayedCheckBox.IsChecked == true &&
             (playedWithinDays.HasValue || minimumPlayCount is > 0)))
        {
            return false;
        }

        // The similarity reference cannot be rebuilt from the editor fields, so it
        // must be carried over explicitly instead of being silently dropped.
        var similarity = SmartPlaylistCriteriaEditing.ResolveSimilarityReference(
            _initialCriteria,
            _similarityReferenceCleared,
            similarityMinimumScore,
            _similarityReferenceOverride);
        criteria = new SmartPlaylistCriteria
        {
            FavoritesOnly = FavoritesOnlyCheckBox.IsChecked == true,
            SearchText = NullIfWhiteSpace(SearchTextTextBox.Text),
            Genres = ParseStringList(GenresTextBox.Text),
            Formats = ParseStringList(FormatsTextBox.Text)
                .Select(value => value.ToLowerInvariant())
                .ToList(),
            Bitrates = bitrates,
            SourceKeys = ParseStringList(SourcesTextBox.Text)
                .Select(value => value.ToLowerInvariant())
                .ToList(),
            MinimumYear = minimumYear,
            MaximumYear = maximumYear,
            ArtistContains = NullIfWhiteSpace(ArtistTextBox.Text),
            AlbumContains = NullIfWhiteSpace(AlbumTextBox.Text),
            MinimumDurationSeconds = minimumDurationMinutes * 60d,
            MaximumDurationSeconds = maximumDurationMinutes * 60d,
            AddedWithinDays = addedWithinDays,
            PlayedWithinDays = playedWithinDays,
            NeverPlayed = NeverPlayedCheckBox.IsChecked == true,
            MinimumPlayCount = minimumPlayCount,
            MaximumPlayCount = maximumPlayCount,
            SortOrder = (SortOrderComboBox.SelectedItem as SortOrderOption)?.Value
                        ?? SmartPlaylistSortOrder.Title,
            ResultLimit = resultLimit,
            SimilaritySourceKey = similarity.SourceKey,
            SimilarityTrackId = similarity.TrackId,
            SimilarityMinimumScore = similarity.MinimumScore
        };
        return true;
    }

    /// <summary>Subscribes every criteria input to the debounced live-preview refresh.</summary>
    private void WirePreviewTriggers()
    {
        TextBox[] textBoxes =
        [
            SearchTextTextBox, GenresTextBox, FormatsTextBox, BitratesTextBox, SourcesTextBox,
            MinimumYearTextBox, MaximumYearTextBox, ArtistTextBox, AlbumTextBox,
            MinimumDurationTextBox, MaximumDurationTextBox, AddedWithinDaysTextBox,
            PlayedWithinDaysTextBox, MinimumPlayCountTextBox, MaximumPlayCountTextBox, ResultLimitTextBox,
            SimilarityMinimumScoreTextBox
        ];
        foreach (var box in textBoxes)
            box.TextChanged += (_, _) => SchedulePreview();

        FavoritesOnlyCheckBox.IsCheckedChanged += (_, _) => SchedulePreview();
        NeverPlayedCheckBox.IsCheckedChanged += (_, _) => SchedulePreview();
        SortOrderComboBox.SelectionChanged += (_, _) => SchedulePreview();
    }

    /// <summary>Cancels obsolete work immediately and restarts the preview debounce timer.</summary>
    private void SchedulePreview()
    {
        if (CountResolver is null)
            return;
        _previewCts?.Cancel();
        PreviewTextBlock.Text = LocalizationManager.Current.SmartPlaylistPreviewComputing;
        _previewTimer ??= CreatePreviewTimer();
        _previewTimer.Stop();
        _previewTimer.Start();
    }

    private DispatcherTimer CreatePreviewTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            _ = UpdatePreviewAsync();
        };
        return timer;
    }

    /// <summary>Resolves the current criteria to a match count and shows it in the preview line.</summary>
    /// <returns>A task representing the asynchronous preview refresh.</returns>
    private async Task UpdatePreviewAsync()
    {
        if (CountResolver is null)
        {
            PreviewTextBlock.IsVisible = false;
            return;
        }

        PreviewTextBlock.IsVisible = true;
        _previewCts?.Cancel();
        if (!TryBuildCriteriaCore(out var criteria))
        {
            PreviewTextBlock.Text = LocalizationManager.Current.SmartPlaylistPreviewInvalid;
            return;
        }

        _previewCts?.Cancel();
        _previewCts?.Dispose();
        _previewCts = new CancellationTokenSource();
        var ct = _previewCts.Token;

        PreviewTextBlock.Text = LocalizationManager.Current.SmartPlaylistPreviewComputing;
        try
        {
            var count = await CountResolver(criteria, ct);
            if (ct.IsCancellationRequested)
                return;
            PreviewTextBlock.Text = count.HasValue
                ? string.Format(LocalizationManager.Current.SmartPlaylistPreviewCount, count.Value)
                : LocalizationManager.Current.SmartPlaylistPreviewUnavailable;
        }
        catch (OperationCanceledException) { }
        catch
        {
            if (!ct.IsCancellationRequested)
                PreviewTextBlock.Text = LocalizationManager.Current.SmartPlaylistPreviewUnavailable;
        }
    }

    private static List<string> ParseStringList(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .ToList();

    private static bool TryIntegerList(string? value, out List<int> result)
    {
        result = [];
        foreach (var item in ParseStringList(value))
        {
            if (!int.TryParse(item, NumberStyles.Integer, CultureInfo.CurrentCulture, out var number) ||
                number <= 0)
                return false;
            result.Add(number);
        }
        result = result.Distinct().Order().ToList();
        return true;
    }

    private static bool TryOptionalInt(string? value, out int? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(value))
            return true;
        if (!int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var parsed))
            return false;
        result = parsed;
        return true;
    }

    private static bool TryOptionalDouble(string? value, out double? result)
    {
        result = null;
        if (string.IsNullOrWhiteSpace(value))
            return true;
        if (!double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.CurrentCulture, out var parsed))
            return false;
        result = parsed;
        return true;
    }

    private static bool IsNonNegative(int? value) => !value.HasValue || value.Value >= 0;

    private static bool IsNonNegative(double? value) => !value.HasValue || value.Value >= 0;

    private static bool IsPositive(int? value) => !value.HasValue || value.Value > 0;

    private static bool IsSimilarityScoreValid(double? value) =>
        !value.HasValue || (value.Value >= 0d && value.Value <= 1d);

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? FormatNumber<T>(T? value) where T : struct, IFormattable =>
        value?.ToString(null, CultureInfo.CurrentCulture);

    /// <summary>
    /// Associates a persisted sort value with its localized display label.
    /// </summary>
    /// <param name="Value">Persisted sort value.</param>
    /// <param name="Label">Localized display label.</param>
    private sealed record SortOrderOption(SmartPlaylistSortOrder Value, string Label)
    {
        /// <summary>Returns the localized display label.</summary>
        /// <returns>The localized display label.</returns>
        public override string ToString() => Label;
    }
}
