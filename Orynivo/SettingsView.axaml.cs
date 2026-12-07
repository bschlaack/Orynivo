using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Threading;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Orynivo.Audio;
using Orynivo.Controls;
using Orynivo.Library;
using Orynivo.Localization;
using Orynivo.Visualization;
using Orynivo.Streaming;
using Orynivo.Web;
using Orynivo.Updates;
using Orynivo.AI;
using System.Reflection;
using System.Security.Cryptography;
using AvaloniaApp = Avalonia.Application;
using UiLanguage = Orynivo.Localization.Language;

namespace Orynivo;

/// <summary>Provides the complete settings experience embedded in the main window.</summary>
internal partial class SettingsView : UserControl
{
    private const int MaximumEqualizerFilters = 512;

    private sealed record SettingChoice<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }


    /// <summary>A missing-image identity with its original source ownership.</summary>
    /// <param name="ArtistId">Source-local artist identifier.</param>
    /// <param name="ArtistName">Original artist name.</param>
    /// <param name="MusicBrainzArtistId">Optional provider lookup identifier.</param>
    /// <param name="SourceName">Source display label.</param>
    /// <param name="Server">Copied remote connection, or null for local artists.</param>
    /// <param name="IsSourceCurrent">Original source configuration guard.</param>
    private sealed record MissingArtistImageTarget(
        long ArtistId, string ArtistName, string? MusicBrainzArtistId,
        string SourceName, OrynivoServerSettings? Server, Func<bool> IsSourceCurrent);

    /// <summary>Gets or sets ordered persistence shared with the owning window.</summary>
    internal MissingArtistImageWriter ArtistImageWriter { get; set; } = new(new ArtistImageWriteQueue());

    /// <summary>Raised after an admitted artist image mutation invalidates catalog snapshots.</summary>
    internal event Action? ArtistImagesChanged;

    private sealed record OrynivoServerScanAction(
        OrynivoServerSettings Server,
        TextBlock Detail,
        StatusBadge StatusBadge,
        CancellationToken CancellationToken,
        bool ReplayGainOnly);

    private readonly AppSettings _settings;
    private readonly SettingsStore _settingsStore = new();
    private readonly List<string> _libraryPaths = [];
    private string _scheduledBackupDirectory = string.Empty;
    private string _visualizerPresetDirectory = string.Empty;
    private readonly List<string> _disabledVisualizerPresets = [];
    private long _scheduledBackupLastRunUnix;
    private readonly List<PlexServerSettings> _plexServers = [];
    private readonly Dictionary<string, string> _plexTokens = [];
    private readonly List<OrynivoServerSettings> _orynivoServers = [];
    /// <summary>Owns active directory scans through completion, including cancellation after removal.</summary>
    private readonly Dictionary<string, CancellationTokenSource> _activeScans = new(StringComparer.OrdinalIgnoreCase);
    private readonly Action<List<string>>? _onLibraryPathsChanged;
    private readonly Action<bool, EqualizerProfile?>? _onEqualizerPreviewChanged;
    private readonly Func<Task<string?>>? _onLastFmBeginAuthorization;
    private readonly Func<Task<string?>>? _onLastFmCompleteAuthorization;
    private readonly Action? _onLastFmDisconnect;
    private string? _lastFmPendingAuthorization;
    private readonly bool _originalEqualizerEnabled;
    private readonly EqualizerProfile? _originalEqualizerProfile;
    private readonly List<EqualizerProfile> _equalizerProfiles = [];
    private readonly List<OutputProfile> _outputProfiles = [];
    private readonly List<string> _aiModels = [];
    private readonly AiEndpointService _aiEndpointService = new();
    private EqualizerProfile? _equalizerProfile;
    private OutputProfile? _outputProfile;
    private int _equalizerPreviewVersion;
    private bool _initializing = true;
    private bool _rebuildingEqualizerEditor;
    private bool _settingsAccepted;
    private UserProfileManager? _profileManager;
    private bool _profileSelectionUpdating;

    /// <summary>
    /// Occurs after a local-library scan has added, updated, or removed
    /// indexed tracks so catalog consumers can invalidate their session caches.
    /// </summary>
    internal event Action? LocalLibraryChanged;

    /// <summary>Runs ordinary directory scans; isolated workflow checks may replace the transport.</summary>
    internal Func<string, IProgress<ScanProgress>?, bool, CancellationToken, Task<ScanResult>> DirectoryScanner { get; set; }
        = LibraryScanner.ScanAsync;

    /// <summary>Raised when the user asks to review and resolve duplicate files.</summary>
    internal event Action? DuplicateResolutionRequested;
    /// <summary>Raised after the active user profile changes.</summary>
    internal event Action<string>? ProfileChanged;
    private bool _plexCredentialsChanged;
    private bool _metadataAnalysisLoaded;
    private IReadOnlyList<MetadataProblemRow> _metadataDoctorRows = [];
    private int _metadataDoctorUnavailableServers;
    private CancellationTokenSource? _metadataAnalysisCts;
    private bool _metadataAnalysisRunning;
    private bool _metadataRepairRunning;
    private bool _metadataDeactivated;
    private CancellationTokenSource? _missingArtistImagesCts;
    private CancellationTokenSource? _replayGainCalculationCts;
    private CancellationTokenSource? _audioFeatureAnalysisCts;
    private CancellationTokenSource? _aiEndpointProbeCts;
    private string? _aiModelsLoadedForSignature;

    /// <summary>
    /// Initializes a runtime-loader instance with default settings.
    /// </summary>
    public SettingsView()
        : this(new AppSettings())
    {
    }

    /// <summary>Initializes the settings view from persisted application settings.</summary>
    /// <param name="settings">Settings displayed and edited by the window.</param>
    /// <param name="onLibraryPathsChanged">Optional callback for immediate library-path updates.</param>
    /// <param name="onEqualizerPreviewChanged">Optional callback for live equalizer preview changes.</param>
    /// <param name="onLastFmBeginAuthorization">Optional callback returning the Last.fm authorization URL.</param>
    /// <param name="onLastFmCompleteAuthorization">Optional callback completing Last.fm authorization and returning the username.</param>
    /// <param name="onLastFmDisconnect">Optional callback clearing the Last.fm session.</param>
    public SettingsView(
        AppSettings settings,
        Action<List<string>>? onLibraryPathsChanged = null,
        Action<bool, EqualizerProfile?>? onEqualizerPreviewChanged = null,
        Func<Task<string?>>? onLastFmBeginAuthorization = null,
        Func<Task<string?>>? onLastFmCompleteAuthorization = null,
        Action? onLastFmDisconnect = null)
    {
        InitializeComponent();
        _settings = settings;
        _profileManager = new UserProfileManager(settings);
        _onLibraryPathsChanged = onLibraryPathsChanged;
        _onEqualizerPreviewChanged = onEqualizerPreviewChanged;
        _onLastFmBeginAuthorization = onLastFmBeginAuthorization;
        _onLastFmCompleteAuthorization = onLastFmCompleteAuthorization;
        _onLastFmDisconnect = onLastFmDisconnect;
        _originalEqualizerEnabled = settings.EqualizerEnabled;
        _originalEqualizerProfile = settings.EqualizerProfile?.Clone();
        _outputProfiles.AddRange((settings.OutputProfiles ?? []).Select(CloneOutputProfile));
        OutputProfileComboBox.ItemsSource = _outputProfiles;
        OutputProfileComboBox.DisplayMemberBinding = new Avalonia.Data.Binding(nameof(OutputProfile.Name));
        _outputProfile = _outputProfiles.FirstOrDefault(profile =>
            string.Equals(
                profile.Name,
                settings.SelectedOutputProfileName,
                StringComparison.OrdinalIgnoreCase));
        OutputProfileComboBox.SelectedItem = _outputProfile;
        var themeChoices = new[]
        {
            new SettingChoice<AppTheme>(AppTheme.Light, LocalizationManager.Current.ThemeLight),
            new SettingChoice<AppTheme>(AppTheme.Dark, LocalizationManager.Current.ThemeDark)
        };
        ThemeComboBox.ItemsSource = themeChoices;
        ThemeComboBox.SelectedItem = themeChoices.First(choice => choice.Value == settings.Theme);
        var languageChoices = new[]
        {
            new SettingChoice<UiLanguage>(UiLanguage.German, LocalizationManager.Current.LanguageGerman),
            new SettingChoice<UiLanguage>(UiLanguage.English, LocalizationManager.Current.LanguageEnglish),
            new SettingChoice<UiLanguage>(UiLanguage.French, LocalizationManager.Current.LanguageFrench),
            new SettingChoice<UiLanguage>(UiLanguage.Spanish, LocalizationManager.Current.LanguageSpanish),
            new SettingChoice<UiLanguage>(UiLanguage.Russian, LocalizationManager.Current.LanguageRussian),
            new SettingChoice<UiLanguage>(UiLanguage.ChineseSimplified, LocalizationManager.Current.LanguageChineseSimplified),
            new SettingChoice<UiLanguage>(UiLanguage.Hindi, LocalizationManager.Current.LanguageHindi)
        };
        LanguageComboBox.ItemsSource = languageChoices;
        LanguageComboBox.SelectedItem = languageChoices.First(choice => choice.Value == settings.Language);
        var genreCloudBackgroundChoices = new[]
        {
            new SettingChoice<GenreCloudBackgroundMode>(GenreCloudBackgroundMode.None, LocalizationManager.Current.GenreCloudBackgroundNone),
            new SettingChoice<GenreCloudBackgroundMode>(GenreCloudBackgroundMode.Albums, LocalizationManager.Current.GenreCloudBackgroundAlbums),
            new SettingChoice<GenreCloudBackgroundMode>(GenreCloudBackgroundMode.Artists, LocalizationManager.Current.GenreCloudBackgroundArtists)
        };
        GenreCloudBackgroundComboBox.ItemsSource = genreCloudBackgroundChoices;
        GenreCloudBackgroundComboBox.SelectedItem = genreCloudBackgroundChoices.FirstOrDefault(
            choice => choice.Value == settings.GenreCloudBackground) ?? genreCloudBackgroundChoices[2];
        GenreCloudVisibilitySlider.Value = Math.Round(
            Math.Clamp(settings.GenreCloudBackgroundOpacity, 0, 1) * 100);
        UpdateGenreCloudVisibilityText();
        UpdateGenreCloudVisibilityEnabled();
        // A cap keeps a driver that advertises an unusable maximum rate out of reach; zero
        // leaves the choice entirely to the device.
        var maxOutputSampleRateChoices = new[]
        {
            new SettingChoice<int>(0, LocalizationManager.Current.MaxOutputSampleRateAutomatic),
            new SettingChoice<int>(384_000, "384 kHz"),
            new SettingChoice<int>(352_800, "352.8 kHz"),
            new SettingChoice<int>(192_000, "192 kHz"),
            new SettingChoice<int>(176_400, "176.4 kHz"),
            new SettingChoice<int>(96_000, "96 kHz"),
            new SettingChoice<int>(88_200, "88.2 kHz"),
            new SettingChoice<int>(48_000, "48 kHz"),
            new SettingChoice<int>(44_100, "44.1 kHz")
        };
        var replayGainChoices = new[]
        {
            new SettingChoice<ReplayGainMode>(ReplayGainMode.Off, LocalizationManager.Current.ReplayGainOff),
            new SettingChoice<ReplayGainMode>(ReplayGainMode.Track, LocalizationManager.Current.ReplayGainTrack),
            new SettingChoice<ReplayGainMode>(ReplayGainMode.Album, LocalizationManager.Current.ReplayGainAlbum)
        };
        ReplayGainModeComboBox.ItemsSource = replayGainChoices;
        ReplayGainModeComboBox.SelectedItem =
            replayGainChoices.FirstOrDefault(choice => choice.Value == settings.ReplayGainMode)
            ?? replayGainChoices[0];
        CalculateReplayGainDuringScanCheckBox.IsChecked = settings.CalculateMissingReplayGainDuringScan;
        AlwaysConvertDsdToPcmCheckBox.IsChecked = settings.AlwaysConvertDsdToPcm;
        DsdOverPcmCheckBox.IsChecked = settings.DsdOverPcmEnabled;
        AlwaysConvertDsdToPcmCheckBox.IsCheckedChanged += AlwaysConvertDsdToPcmCheckBox_OnIsCheckedChanged;
        PcmOutputBoostCheckBox.IsChecked = settings.PcmOutputBoostEnabled;
        _visualizerPresetDirectory = settings.VisualizerPresetDirectory ?? string.Empty;
        _disabledVisualizerPresets.Clear();
        _disabledVisualizerPresets.AddRange(settings.DisabledVisualizerPresets ?? []);
        UpdateVisualizerPresetFolder();
        VisualizerAlwaysShowOverlayCheckBox.IsChecked = settings.VisualizerAlwaysShowOverlay;
        VisualizerAutoAdvanceCheckBox.IsChecked = settings.VisualizerAutoAdvanceEnabled;
        VisualizerAutoAdvanceSecondsNumericUpDown.Value = (decimal)Math.Clamp(
            settings.VisualizerAutoAdvanceSeconds,
            1,
            600);
        VisualizerPresetBlendSecondsNumericUpDown.Value = (decimal)Math.Clamp(
            settings.VisualizerPresetBlendSeconds,
            0d,
            10d);
        var visualizerResolutionChoices = new[]
        {
            new SettingChoice<VisualizerResolution>(new VisualizerResolution(3840, 2160), "3840 × 2160"),
            new SettingChoice<VisualizerResolution>(new VisualizerResolution(2560, 1440), "2560 × 1440"),
            new SettingChoice<VisualizerResolution>(new VisualizerResolution(1920, 1080), "1920 × 1080"),
            new SettingChoice<VisualizerResolution>(new VisualizerResolution(1280, 720), "1280 × 720"),
            new SettingChoice<VisualizerResolution>(new VisualizerResolution(960, 540), "960 × 540"),
            new SettingChoice<VisualizerResolution>(new VisualizerResolution(640, 360), "640 × 360"),
            new SettingChoice<VisualizerResolution>(new VisualizerResolution(480, 270), "480 × 270"),
            new SettingChoice<VisualizerResolution>(new VisualizerResolution(320, 180), "320 × 180")
        };
        VisualizerResolutionComboBox.ItemsSource = visualizerResolutionChoices;
        VisualizerResolutionComboBox.SelectedItem = visualizerResolutionChoices
            .FirstOrDefault(choice => choice.Value.Width == settings.VisualizerRenderWidth &&
                                      choice.Value.Height == settings.VisualizerRenderHeight)
            ?? visualizerResolutionChoices
                .FirstOrDefault(choice => choice.Value.Width == 640 && choice.Value.Height == 360)
            ?? visualizerResolutionChoices[0];
        var visualizerFrameRateChoices = new[]
        {
            new SettingChoice<int>(120, "120"),
            new SettingChoice<int>(60, "60"),
            new SettingChoice<int>(30, "30"),
            new SettingChoice<int>(24, "24")
        };
        VisualizerFrameRateComboBox.ItemsSource = visualizerFrameRateChoices;
        VisualizerFrameRateComboBox.SelectedItem = visualizerFrameRateChoices
            .FirstOrDefault(choice => choice.Value == Math.Clamp(settings.VisualizerFrameRate, 5, 240))
            ?? visualizerFrameRateChoices[1];
        MaxOutputSampleRateComboBox.ItemsSource = maxOutputSampleRateChoices;
        MaxOutputSampleRateComboBox.SelectedItem = maxOutputSampleRateChoices
            .FirstOrDefault(choice => choice.Value == Math.Clamp(settings.MaxOutputSampleRateHz, 0, 768_000))
            ?? maxOutputSampleRateChoices[0];
        NonGaplessCrossfadeNumericUpDown.Value = (decimal)Math.Clamp(
            settings.NonGaplessCrossfadeSeconds,
            0,
            10);
        _equalizerProfiles.AddRange((settings.EqualizerProfiles ?? [])
            .Select(static profile => profile.Clone()));
        if (_equalizerProfiles.Count == 0 && settings.EqualizerProfile is not null)
            _equalizerProfiles.Add(settings.EqualizerProfile.Clone());
        EqualizerProfileComboBox.ItemsSource = _equalizerProfiles;
        EqualizerProfileComboBox.DisplayMemberBinding =
            new Avalonia.Data.Binding(nameof(EqualizerProfile.Name));
        _equalizerProfile = _equalizerProfiles.FirstOrDefault(profile =>
            string.Equals(
                profile.Name,
                settings.SelectedEqualizerProfileName ?? settings.EqualizerProfile?.Name,
                StringComparison.OrdinalIgnoreCase));
        EqualizerProfileComboBox.SelectedItem = _equalizerProfile;
        EqualizerEnabledCheckBox.IsChecked = settings.EqualizerEnabled;
        CrossfeedEnabledCheckBox.IsChecked = settings.CrossfeedEnabled;
        CrossfeedStrengthComboBox.ItemsSource = new[]
        {
            LocalizationManager.Current.CrossfeedLight,
            LocalizationManager.Current.CrossfeedMedium,
            LocalizationManager.Current.CrossfeedStrong
        };
        CrossfeedStrengthComboBox.SelectedIndex = Math.Clamp((int)settings.CrossfeedStrength, 0, 2);
        StreamingLoudnessNormalizationCheckBox.IsChecked = settings.StreamingLoudnessNormalizationEnabled;
        RefreshEqualizerProfileText();
        RebuildEqualizerEditor();
        McpServerEnabledCheckBox.IsChecked        = settings.McpServerEnabled;
        McpServerPortNumericUpDown.Value          = settings.McpServerPort;
        McpNetworkAccessCheckBox.IsChecked        = settings.McpNetworkAccessEnabled;
        McpAccessTokenTextBox.Text                = settings.McpAccessToken;
        MobileRemoteEnabledCheckBox.IsChecked     = settings.MobileRemoteEnabled;
        MobileRemotePortNumericUpDown.Value       = settings.MobileRemotePort;
        MobileRemoteAccessTokenTextBox.Text       = settings.MobileRemoteAccessToken;
        InitMcpToolCheckBoxes(settings.DisabledMcpTools);
        UpdateSubsystemStatusBadges();
        SetMcpRuntimeStatus(false, false);
        McpNetworkAccessCheckBox.IsCheckedChanged += (_, _) =>
        {
            if (McpNetworkAccessCheckBox.IsChecked == true && string.IsNullOrWhiteSpace(McpAccessTokenTextBox.Text))
                McpAccessTokenTextBox.Text = GenerateMcpAccessToken();
        };
        MobileRemoteEnabledCheckBox.IsCheckedChanged += (_, _) =>
        {
            if (MobileRemoteEnabledCheckBox.IsChecked == true &&
                string.IsNullOrWhiteSpace(MobileRemoteAccessTokenTextBox.Text))
            {
                MobileRemoteAccessTokenTextBox.Text = GenerateMcpAccessToken();
            }
            UpdateMobileRemoteStatus();
        };
        MobileRemotePortNumericUpDown.ValueChanged += (_, _) => UpdateMobileRemoteStatus();
        InitializeMobileRemoteAddresses();
        UpdateMobileRemoteStatus();
        AiChatEnabledCheckBox.IsChecked         = settings.AiChat.Enabled;
        AiChatEndpointUrlTextBox.Text           = settings.AiChat.EndpointUrl;
        AiChatApiKeyTextBox.Text                = settings.AiChat.ApiKey;
        AiChatModelComboBox.ItemsSource         = _aiModels;
        AiChatModelTextBox.Text                 = settings.AiChat.ModelName;
        AiChatMaxTokensNumericUpDown.Value      = settings.AiChat.MaxTokens;
        WebBrowsingEnabledCheckBox.IsChecked    = settings.WebBrowsing.Enabled;
        SearxngUrlTextBox.Text                  = settings.WebBrowsing.SearxngUrl;
        WebBlockPrivateCheckBox.IsChecked       = settings.WebBrowsing.BlockPrivateNetworks;
        WebMaxResultsNumericUpDown.Value        = settings.WebBrowsing.MaxResults;
        WebTimeoutNumericUpDown.Value           = settings.WebBrowsing.TimeoutSeconds;
        WebMaxResponseKbNumericUpDown.Value     = settings.WebBrowsing.MaxResponseKilobytes;
        ShowInternetRadioItemCheckBox.IsChecked = settings.ShowInternetRadioItem;
        ShowPodcastsItemCheckBox.IsChecked      = settings.ShowPodcastsItem;
        ShowQueueItemCheckBox.IsChecked         = settings.ShowQueueItem;
        ShowAiChatItemCheckBox.IsChecked        = settings.ShowAiChatItem;
        ReduceMotionCheckBox.IsChecked          = settings.ReduceMotion;
        CheckForUpdatesOnStartupCheckBox.IsChecked = settings.CheckForUpdatesOnStartup;
        StartMaximizedCheckBox.IsChecked             = settings.StartMaximized;
        ShowLocalLibrarySectionCheckBox.IsChecked = settings.ShowLocalLibrarySection;
        ShowOwnRadiosSectionCheckBox.IsChecked = settings.ShowOwnRadiosSection;
        ShowMyPodcastsSectionCheckBox.IsChecked = settings.ShowMyPodcastsSection;
        ShowPlexSectionCheckBox.IsChecked          = settings.ShowPlexSection;
        ArtistInfoSourceComboBox.ItemsSource = Enum.GetValues<ArtistInfoSource>();
        ArtistInfoSourceComboBox.SelectedItem = settings.ArtistInfoSource;
        LastFmApiKeyTextBox.Text = settings.LastFmApiKey ?? string.Empty;
        LastFmApiSecretTextBox.Text = settings.LastFmApiSecret ?? string.Empty;
        LastFmScrobblingEnabledCheckBox.IsChecked = settings.LastFmScrobblingEnabled;
        FanartTvApiKeyTextBox.Text = settings.FanartTvApiKey ?? string.Empty;
        QobuzApplicationIdTextBox.Text = settings.QobuzApplicationId ?? string.Empty;
        UpdateLastFmScrobblingStatus();
        _libraryPaths.AddRange(settings.LibraryPaths);
        _scheduledBackupDirectory = settings.ScheduledBackup.ResolveDirectory();
        _scheduledBackupLastRunUnix = settings.ScheduledBackup.LastRunAtUnix;
        ScheduledBackupEnabledCheckBox.IsChecked = settings.ScheduledBackup.Enabled;
        ScheduledBackupIntervalInput.Value = Math.Clamp(settings.ScheduledBackup.IntervalDays, 1, 365);
        ScheduledBackupRetentionInput.Value = Math.Clamp(settings.ScheduledBackup.RetentionCount, 1, 50);
        settings.BackupTarget ??= new BackupTargetSettings();
        BackupTargetEnabledCheckBox.IsChecked = settings.BackupTarget.Enabled;
        BackupTargetUrlInput.Text = settings.BackupTarget.UploadUrl ?? string.Empty;
        BackupTargetDirectoryInput.Text = settings.BackupTarget.RemoteDirectory ?? string.Empty;
        BackupTargetUserNameInput.Text = settings.BackupTarget.UserName ?? string.Empty;
        BackupTargetPasswordInput.Text = settings.BackupTarget.Password ?? string.Empty;
        PodcastDownloadLimitInput.Value = Math.Clamp(settings.PodcastDownloadLimitMb, 0, 102400);
        UpdateScheduledBackupStatus();
        _plexServers.AddRange((settings.PlexServers ?? []).Select(ClonePlexServer));
        _orynivoServers.AddRange((settings.OrynivoServers ?? []).Select(CloneOrynivoServer));
        UserProfileComboBox.ItemsSource = _profileManager.Profiles;
        UserProfileComboBox.DisplayMemberBinding = new Avalonia.Data.Binding(nameof(UserProfile.DisplayName));
        UserProfileComboBox.SelectedItem = _profileManager.ActiveProfile;
        try
        {
            foreach (var credential in new WindowsPlexCredentialStore().LoadAll())
                _plexTokens[credential.Key] = credential.Value;
        }
        catch { }
        RebuildDirectoryList();
        RebuildPlexServerList();
        RebuildOrynivoServerList();
        _initializing = false;
        RefreshOutputProfileButtons();
        NavListBox.SelectedIndex = 1;
    }

    /// <summary>Updates the platform-appropriate audio subsystem status badges.</summary>
    private void UpdateSubsystemStatusBadges()
    {
        var loc = LocalizationManager.Current;

        bool ffmpeg = FfmpegLocator.IsAvailable();
        FfmpegStatusBadge.State = ffmpeg ? StatusBadgeState.Ok : StatusBadgeState.Warning;
        FfmpegStatusBadge.Text = ffmpeg ? loc.StatusReady : loc.StatusUnavailable;

        var showAsio = OperatingSystem.IsWindows();
        AsioStatusPanel.IsVisible = showAsio;
        CwAsioStatusPanel.IsVisible = showAsio;
        if (!showAsio) return;

        bool asio = SteinbergAsioStream.IsAvailable;
        AsioStatusBadge.State = asio ? StatusBadgeState.Ok : StatusBadgeState.Off;
        AsioStatusBadge.Text = asio ? loc.StatusAvailable : loc.StatusUnavailable;

        bool cwAsio = SteinbergAsioStream.IsCwAsioAvailable;
        CwAsioStatusBadge.State = cwAsio ? StatusBadgeState.Ok : StatusBadgeState.Off;
        CwAsioStatusBadge.Text = cwAsio ? loc.StatusAvailable : loc.StatusUnavailable;
    }

    /// <summary>Publishes the actual server state independently of the unsaved enable checkbox.</summary>
    /// <param name="running">Whether the embedded server is accepting requests.</param>
    /// <param name="startFailed">Whether the last attempt to start the server failed.</param>
    internal void SetMcpRuntimeStatus(bool running, bool startFailed)
    {
        var loc = LocalizationManager.Current;
        McpStatusBadge.State = running ? StatusBadgeState.Ok :
            startFailed ? StatusBadgeState.Warning : StatusBadgeState.Off;
        McpStatusBadge.Text = running ? loc.StatusReady :
            startFailed ? loc.StatusUnavailable : loc.McpServerStopped;
        McpServerStatusTextBlock.IsVisible = startFailed;
        McpServerStatusTextBlock.Text = startFailed ? loc.McpServerStartFailed : string.Empty;
        Avalonia.Automation.AutomationProperties.SetHelpText(
            McpServerPortNumericUpDown, McpServerStatusTextBlock.Text);
    }

    /// <summary>Returns focus to the MCP port so a failed start can be corrected and retried.</summary>
    internal void FocusMcpRetry()
    {
        NavigateToSection("Mcp");
        Dispatcher.UIThread.Post(() =>
        {
            if (TopLevel.GetTopLevel(this) is null || !McpPortSettingsGroup.IsEffectivelyVisible)
                return;
            McpServerPortNumericUpDown.Focus(NavigationMethod.Tab);
            McpPortSettingsGroup.BringIntoView();
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Updates the separate mobile-remote status and browser address.</summary>
    private void UpdateMobileRemoteStatus()
    {
        var enabled = MobileRemoteEnabledCheckBox.IsChecked == true;
        MobileRemoteStatusBadge.State = enabled ? StatusBadgeState.Ok : StatusBadgeState.Off;
        MobileRemoteStatusBadge.Text = enabled
            ? LocalizationManager.Current.StatusEnabled
            : LocalizationManager.Current.StatusDisabled;
        var port = (int)(MobileRemotePortNumericUpDown.Value ?? 49201);
        UpdateMobileRemoteQr(port, enabled);
    }

    /// <summary>Replaces the MCP network-access token with a cryptographically random value.</summary>
    private void GenerateMcpAccessToken_Click(object? sender, RoutedEventArgs e) =>
        McpAccessTokenTextBox.Text = GenerateMcpAccessToken();

    /// <summary>Replaces the mobile remote token with a cryptographically random value.</summary>
    /// <param name="sender">Event sender.</param>
    /// <param name="e">Click event arguments.</param>
    private void GenerateMobileRemoteAccessToken_Click(object? sender, RoutedEventArgs e) =>
        MobileRemoteAccessTokenTextBox.Text = GenerateMcpAccessToken();

    /// <summary>Creates a URL-safe 256-bit bearer token.</summary>
    private static string GenerateMcpAccessToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    /// <summary>Raised when the embedded settings view requests save or cancel.</summary>
    internal event EventHandler<bool>? CompletionRequested;

    /// <summary>Gets the driver name of the selected output profile.</summary>
    public string? SelectedDriverName => _outputProfile?.SelectedDriverName;
    /// <summary>Gets the WASAPI device ID of the selected output profile.</summary>
    public string? SelectedWasapiDeviceId => _outputProfile?.SelectedWasapiDeviceId;
    /// <summary>Gets the WASAPI device display name of the selected output profile.</summary>
    public string? SelectedWasapiDeviceName => _outputProfile?.SelectedWasapiDeviceName;
    /// <summary>Gets the selected AirPlay service identifier.</summary>
    public string? SelectedAirPlayDeviceId => _outputProfile?.SelectedAirPlayDeviceId;
    /// <summary>Gets the selected AirPlay receiver display name.</summary>
    public string? SelectedAirPlayDeviceName => _outputProfile?.SelectedAirPlayDeviceName;
    /// <summary>Gets the last resolved AirPlay receiver address.</summary>
    public string? SelectedAirPlayHost => _outputProfile?.SelectedAirPlayHost;
    /// <summary>Gets the selected AirPlay receiver port.</summary>
    public int SelectedAirPlayPort => _outputProfile?.SelectedAirPlayPort ?? 0;
    /// <summary>Gets the output backend of the selected output profile.</summary>
    public OutputBackend SelectedOutputBackend => _outputProfile?.Backend ?? OutputBackend.Wasapi;
    /// <summary>Gets independent copies of all configured output profiles.</summary>
    public IReadOnlyList<OutputProfile> SelectedOutputProfiles =>
        _outputProfiles.Select(CloneOutputProfile).ToList().AsReadOnly();
    /// <summary>Gets the name of the currently selected output profile.</summary>
    public string? SelectedOutputProfileName => _outputProfile?.Name;
    /// <summary>Gets the ReplayGain mode selected in the settings view.</summary>
    public ReplayGainMode SelectedReplayGainMode =>
        ReplayGainModeComboBox.SelectedItem is SettingChoice<ReplayGainMode> choice
            ? choice.Value
            : ReplayGainMode.Off;
    /// <summary>Gets a value indicating whether scans should calculate missing ReplayGain values.</summary>
    public bool CalculateMissingReplayGainDuringScan => CalculateReplayGainDuringScanCheckBox.IsChecked == true;

    /// <summary>Gets whether automatic library backups are enabled.</summary>
    public bool ScheduledBackupEnabledValue => ScheduledBackupEnabledCheckBox.IsChecked == true;

    /// <summary>Gets the configured minimum number of days between automatic backups.</summary>
    public int ScheduledBackupIntervalValue =>
        (int)Math.Clamp(ScheduledBackupIntervalInput.Value ?? 7m, 1m, 365m);

    /// <summary>Gets the configured number of backups kept before older ones are removed.</summary>
    public int ScheduledBackupRetentionValue =>
        (int)Math.Clamp(ScheduledBackupRetentionInput.Value ?? 3m, 1m, 50m);

    /// <summary>Gets a value indicating whether completed backups are uploaded to the cloud target.</summary>
    public bool BackupTargetEnabledValue => BackupTargetEnabledCheckBox.IsChecked == true;

    /// <summary>Gets the configured WebDAV collection base URL.</summary>
    public string BackupTargetUrlValue => BackupTargetUrlInput.Text?.Trim() ?? string.Empty;

    /// <summary>Gets the configured sub-directory inside the WebDAV collection.</summary>
    public string BackupTargetDirectoryValue => BackupTargetDirectoryInput.Text?.Trim() ?? string.Empty;

    /// <summary>Gets the configured WebDAV user name.</summary>
    public string BackupTargetUserNameValue => BackupTargetUserNameInput.Text?.Trim() ?? string.Empty;

    /// <summary>Gets the configured WebDAV password.</summary>
    public string BackupTargetPasswordValue => BackupTargetPasswordInput.Text ?? string.Empty;

    /// <summary>Gets the configured maximum podcast download cache size in megabytes.</summary>
    public int PodcastDownloadLimitMbValue =>
        (int)Math.Clamp(PodcastDownloadLimitInput.Value ?? 2048m, 0m, 102400m);

    /// <summary>Gets the configured backup folder.</summary>
    public string ScheduledBackupDirectoryValue => _scheduledBackupDirectory;

    /// <summary>
    /// Gets or sets the callback that runs a library backup. The argument forces a
    /// run regardless of the configured interval.
    /// </summary>
    public Func<bool, Task<bool>>? RunScheduledBackup { get; set; }

    /// <summary>Updates the displayed last-run timestamp after an automatic or manual backup.</summary>
    /// <param name="unixSeconds">Unix timestamp of the completed backup.</param>
    public void SetScheduledBackupLastRun(long unixSeconds)
    {
        _scheduledBackupLastRunUnix = unixSeconds;
        UpdateScheduledBackupStatus();
    }

    private void UpdateScheduledBackupStatus()
    {
        ScheduledBackupFolderTextBlock.Text = _scheduledBackupDirectory;
        ScheduledBackupStatusTextBlock.Text = string.Format(
            CultureInfo.CurrentCulture,
            LocalizationManager.Current.ScheduledBackupLastRun,
            _scheduledBackupLastRunUnix > 0
                ? DateTimeOffset.FromUnixTimeSeconds(_scheduledBackupLastRunUnix)
                    .ToLocalTime()
                    .ToString("g", CultureInfo.CurrentCulture)
                : LocalizationManager.Current.ScheduledBackupNever);
    }

    private void UpdateVisualizerPresetFolder() =>
        VisualizerPresetFolderTextBlock.Text = string.IsNullOrWhiteSpace(_visualizerPresetDirectory)
            ? VisualizerPresetLibrary.DefaultDirectory
            : _visualizerPresetDirectory;

    private async void VisualizerPresetFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel)
            return;
        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizationManager.Current.VisualizerPresetFolder,
            AllowMultiple = false
        });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { Length: > 0 } path)
            return;
        _visualizerPresetDirectory = path;
        UpdateVisualizerPresetFolder();
    }

    private async void VisualizerSelectPresetsButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new VisualizerPresetSelectionDialog(_visualizerPresetDirectory, _disabledVisualizerPresets);
        await dialog.ShowDialog(GetHostWindow());
        if (!dialog.Confirmed)
            return;

        _disabledVisualizerPresets.Clear();
        _disabledVisualizerPresets.AddRange(dialog.DisabledKeys);
    }

    /// <summary>Opens the MilkDrop 2 preset collection page in the default browser.</summary>
    /// <param name="sender">Button that raised the event.</param>
    /// <param name="e">Event arguments.</param>
    private void VisualizerDownloadPresetsButton_OnClick(object? sender, RoutedEventArgs e)
    {
        // Orynivo bundles no third-party presets; this only points at a public collection so a user
        // can download their own.
        try
        {
            Process.Start(new ProcessStartInfo("https://github.com/projectM-visualizer/presets-cream-of-the-crop")
            {
                UseShellExecute = true
            });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }
    }

    private async void ScheduledBackupFolderButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not { } topLevel)
            return;
        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizationManager.Current.ScheduledBackupFolder,
            AllowMultiple = false
        });
        if (folders.Count == 0 || folders[0].TryGetLocalPath() is not { Length: > 0 } path)
            return;
        _scheduledBackupDirectory = path;
        UpdateScheduledBackupStatus();
    }

    private async void RunScheduledBackupNowButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (RunScheduledBackup is null)
            return;
        RunScheduledBackupNowButton.IsEnabled = false;
        ScheduledBackupStatusTextBlock.Text = LocalizationManager.Current.ScheduledBackupRunning;
        try
        {
            var completed = await RunScheduledBackup(true);
            ScheduledBackupStatusTextBlock.Text = completed
                ? LocalizationManager.Current.ScheduledBackupFinished
                : LocalizationManager.Current.ScheduledBackupFailed;
        }
        finally
        {
            RunScheduledBackupNowButton.IsEnabled = true;
        }
    }
    /// <summary>Gets a value indicating whether DSF and DFF sources should always be converted to PCM.</summary>
    public bool AlwaysConvertDsdToPcm => AlwaysConvertDsdToPcmCheckBox.IsChecked == true;
    /// <summary>Gets a value indicating whether DSD should be transported through DoP.</summary>
    public bool DsdOverPcmEnabled => DsdOverPcmCheckBox.IsChecked == true;
    /// <summary>Gets a value indicating whether PCM playback should receive the additional output boost.</summary>
    public bool PcmOutputBoostEnabled => PcmOutputBoostCheckBox.IsChecked == true;

    /// <summary>Gets the configured visualizer preset folder, or an empty string for the default.</summary>
    public string VisualizerPresetDirectoryValue => _visualizerPresetDirectory;

    /// <summary>Gets the stable keys of the visualizer presets the user deactivated.</summary>
    public IReadOnlyList<string> DisabledVisualizerPresets => _disabledVisualizerPresets;

    /// <summary>Gets a value indicating whether the visualizer always shows its overlay.</summary>
    public bool VisualizerAlwaysShowOverlay => VisualizerAlwaysShowOverlayCheckBox.IsChecked == true;

    /// <summary>Gets the configured visualizer frame width in pixels.</summary>
    public int VisualizerRenderWidthValue =>
        VisualizerResolutionComboBox.SelectedItem is SettingChoice<VisualizerResolution> choice
            ? choice.Value.Width
            : 640;

    /// <summary>Gets the configured visualizer frame height in pixels.</summary>
    public int VisualizerRenderHeightValue =>
        VisualizerResolutionComboBox.SelectedItem is SettingChoice<VisualizerResolution> choice
            ? choice.Value.Height
            : 360;

    /// <summary>Gets the configured visualizer target frame rate.</summary>
    public int VisualizerFrameRateValue =>
        VisualizerFrameRateComboBox.SelectedItem is SettingChoice<int> choice ? choice.Value : 60;

    /// <summary>Gets a value indicating whether the visualizer advances to the next preset automatically.</summary>
    public bool VisualizerAutoAdvanceEnabled => VisualizerAutoAdvanceCheckBox.IsChecked == true;

    /// <summary>Gets the seconds the visualizer shows one preset before advancing.</summary>
    public int VisualizerAutoAdvanceSeconds =>
        (int)Math.Clamp(VisualizerAutoAdvanceSecondsNumericUpDown.Value ?? 15m, 1m, 600m);

    /// <summary>Gets the seconds a visualizer preset switch cross-fades over, or zero to switch hard.</summary>
    public double VisualizerPresetBlendSeconds =>
        (double)Math.Clamp(VisualizerPresetBlendSecondsNumericUpDown.Value ?? 0m, 0m, 10m);

    /// <summary>Gets the configured maximum PCM output sample rate in hertz, or zero for automatic.</summary>
    public int MaxOutputSampleRateHz =>
        MaxOutputSampleRateComboBox.SelectedItem is SettingChoice<int> choice ? choice.Value : 0;

    /// <summary>Disables forced PCM conversion when DoP is selected.</summary>
    /// <param name="sender">DoP checkbox.</param>
    /// <param name="e">Check-state event arguments.</param>
    private void DsdOverPcmCheckBox_OnIsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (DsdOverPcmCheckBox.IsChecked == true)
            AlwaysConvertDsdToPcmCheckBox.IsChecked = false;
    }

    /// <summary>Disables DoP when lossy DSD-to-PCM conversion is selected.</summary>
    /// <param name="sender">PCM-conversion checkbox.</param>
    /// <param name="e">Check-state event arguments.</param>
    private void AlwaysConvertDsdToPcmCheckBox_OnIsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (AlwaysConvertDsdToPcmCheckBox.IsChecked == true)
            DsdOverPcmCheckBox.IsChecked = false;
    }
    /// <summary>Gets the configured non-gapless queue fade duration in seconds.</summary>
    public double NonGaplessCrossfadeSeconds => (double)(NonGaplessCrossfadeNumericUpDown.Value ?? 0);
    /// <summary>Gets a value indicating whether the imported equalizer profile is enabled.</summary>
    public bool EqualizerEnabled =>
        _equalizerProfile is not null && EqualizerEnabledCheckBox.IsChecked == true;
    /// <summary>Gets an independent copy of the imported equalizer profile.</summary>
    public EqualizerProfile? SelectedEqualizerProfile => _equalizerProfile?.Clone();
    /// <summary>Gets independent copies of all configured equalizer profiles.</summary>
    public IReadOnlyList<EqualizerProfile> SelectedEqualizerProfiles =>
        _equalizerProfiles.Select(static profile => profile.Clone()).ToList().AsReadOnly();
    /// <summary>Gets the selected equalizer profile name.</summary>
    public string? SelectedEqualizerProfileName => _equalizerProfile?.Name;
    /// <summary>Gets a value indicating whether headphone crossfeed is enabled.</summary>
    public bool SelectedCrossfeedEnabled => CrossfeedEnabledCheckBox.IsChecked == true;
    /// <summary>Gets a value indicating whether radio and podcast streams are loudness-normalized.</summary>
    public bool SelectedStreamingLoudnessNormalizationEnabled =>
        StreamingLoudnessNormalizationCheckBox.IsChecked == true;
    /// <summary>Gets the selected headphone crossfeed strength.</summary>
    public CrossfeedStrength SelectedCrossfeedStrength => CrossfeedStrengthComboBox.SelectedIndex switch
    {
        0 => CrossfeedStrength.Light,
        2 => CrossfeedStrength.Strong,
        _ => CrossfeedStrength.Medium
    };
    public IReadOnlyList<string> SelectedLibraryPaths => _libraryPaths.AsReadOnly();
    public AppTheme SelectedTheme =>
        ThemeComboBox.SelectedItem is SettingChoice<AppTheme> theme ? theme.Value : AppTheme.Dark;
    public UiLanguage SelectedLanguage =>
        LanguageComboBox.SelectedItem is SettingChoice<UiLanguage> language ? language.Value : UiLanguage.German;
    /// <summary>Gets the selected artwork source for Genre Cloud backgrounds.</summary>
    public GenreCloudBackgroundMode SelectedGenreCloudBackground =>
        GenreCloudBackgroundComboBox.SelectedItem is SettingChoice<GenreCloudBackgroundMode> choice
            ? choice.Value
            : GenreCloudBackgroundMode.Artists;
    /// <summary>Gets the selected Genre Cloud tile opacity from zero to one.</summary>
    public double SelectedGenreCloudBackgroundOpacity =>
        Math.Clamp(GenreCloudVisibilitySlider.Value / 100d, 0, 1);
    public ArtistInfoSource SelectedArtistInfoSource =>
        ArtistInfoSourceComboBox.SelectedItem is ArtistInfoSource src ? src : ArtistInfoSource.Wikipedia;
    public string SelectedLastFmApiKey => LastFmApiKeyTextBox.Text?.Trim() ?? string.Empty;
    /// <summary>Gets the entered Last.fm API secret without surrounding whitespace.</summary>
    public string SelectedLastFmApiSecret => LastFmApiSecretTextBox.Text?.Trim() ?? string.Empty;
    /// <summary>Gets a value indicating whether Last.fm scrobbling is enabled.</summary>
    public bool SelectedLastFmScrobblingEnabled => LastFmScrobblingEnabledCheckBox.IsChecked == true;
    /// <summary>Gets the configured Fanart.tv API key without surrounding whitespace.</summary>
    public string SelectedFanartTvApiKey => FanartTvApiKeyTextBox.Text?.Trim() ?? string.Empty;
    public string SelectedQobuzApplicationId => QobuzApplicationIdTextBox.Text?.Trim() ?? string.Empty;
    public IReadOnlyList<PlexServerSettings> SelectedPlexServers =>
        _plexServers.Select(ClonePlexServer).ToList().AsReadOnly();
    public IReadOnlyDictionary<string, string> SelectedPlexTokens => _plexTokens;
    /// <summary>Gets a value indicating whether Plex credentials were edited in this window.</summary>
    public bool PlexCredentialsChanged => _plexCredentialsChanged;
    /// <summary>Gets independent copies of all configured Orynivo Server connections.</summary>
    public IReadOnlyList<OrynivoServerSettings> SelectedOrynivoServers =>
        _orynivoServers.Select(CloneOrynivoServer).ToList().AsReadOnly();
    /// <summary>Gets a value indicating whether the MCP server should be enabled.</summary>
    public bool McpServerEnabled => McpServerEnabledCheckBox.IsChecked == true;
    /// <summary>Gets the TCP port configured for the MCP server.</summary>
    public int McpServerPort => (int)(McpServerPortNumericUpDown.Value ?? 49200);

    /// <summary>Gets whether MCP connections from the local network are enabled.</summary>
    public bool McpNetworkAccessEnabled => McpNetworkAccessCheckBox.IsChecked == true;

    /// <summary>Gets the bearer token used to authenticate network MCP requests.</summary>
    public string McpAccessToken
    {
        get
        {
            var token = McpAccessTokenTextBox.Text?.Trim() ?? string.Empty;
            if (McpNetworkAccessEnabled && string.IsNullOrEmpty(token))
            {
                token = GenerateMcpAccessToken();
                McpAccessTokenTextBox.Text = token;
            }
            return token;
        }
    }
    /// <summary>Gets whether LAN access to the mobile web remote is enabled.</summary>
    public bool MobileRemoteEnabled => MobileRemoteEnabledCheckBox.IsChecked == true;
    /// <summary>Gets the mobile web remote TCP port.</summary>
    public int MobileRemotePort => (int)(MobileRemotePortNumericUpDown.Value ?? 49201);
    /// <summary>Gets the dedicated mobile web remote bearer token, generating one when required.</summary>
    public string MobileRemoteAccessToken
    {
        get
        {
            var token = MobileRemoteAccessTokenTextBox.Text?.Trim() ?? string.Empty;
            if (MobileRemoteEnabled && string.IsNullOrEmpty(token))
            {
                token = GenerateMcpAccessToken();
                MobileRemoteAccessTokenTextBox.Text = token;
            }
            return token;
        }
    }
    /// <summary>Gets the set of MCP tool names that should be disabled.</summary>
    public HashSet<string> DisabledMcpTools => ReadDisabledMcpTools();
    /// <summary>Gets the current AI chat settings from the UI controls.</summary>
    public AI.AiChatSettings AiChatSettingsValue => new()
    {
        Enabled      = AiChatEnabledCheckBox.IsChecked == true,
        EndpointUrl  = AiChatEndpointUrlTextBox.Text?.Trim() ?? "http://localhost:1234/v1",
        ApiKey       = AiChatApiKeyTextBox.Text?.Trim() ?? string.Empty,
        ModelName    = AiChatModelTextBox.Text?.Trim() ?? string.Empty,
        MaxTokens    = (int)(AiChatMaxTokensNumericUpDown.Value ?? 2048)
    };
    /// <summary>Gets the web-browsing options from the UI, preserving the non-UI domain allowlist and redirect limit.</summary>
    public WebBrowsingOptions WebBrowsingValue => new()
    {
        Enabled              = WebBrowsingEnabledCheckBox.IsChecked == true,
        SearxngUrl           = SearxngUrlTextBox.Text?.Trim() ?? string.Empty,
        BlockPrivateNetworks = WebBlockPrivateCheckBox.IsChecked == true,
        MaxResults           = (int)(WebMaxResultsNumericUpDown.Value ?? 5),
        TimeoutSeconds       = (int)(WebTimeoutNumericUpDown.Value ?? 15),
        MaxResponseKilobytes = (int)(WebMaxResponseKbNumericUpDown.Value ?? 2048),
        MaxRedirects         = _settings.WebBrowsing.MaxRedirects,
        DomainAllowlist      = _settings.WebBrowsing.DomainAllowlist,
    };
    /// <summary>Gets a value indicating whether the Internet Radio sidebar item should be visible.</summary>
    public bool ShowInternetRadioItem => ShowInternetRadioItemCheckBox.IsChecked == true;
    /// <summary>Gets a value indicating whether the Podcasts sidebar item should be visible.</summary>
    public bool ShowPodcastsItem => ShowPodcastsItemCheckBox.IsChecked == true;
    /// <summary>Gets a value indicating whether the Up Next sidebar item should be visible.</summary>
    public bool ShowQueueItem => ShowQueueItemCheckBox.IsChecked == true;
    /// <summary>Gets a value indicating whether the AI Chat sidebar item should be visible.</summary>
    public bool ShowAiChatItem => ShowAiChatItemCheckBox.IsChecked == true;

    /// <summary>Gets a value indicating whether optional UI motion is disabled.</summary>
    public bool ReduceMotionValue => ReduceMotionCheckBox.IsChecked == true;
    /// <summary>Gets a value indicating whether signed updates should be checked at application startup.</summary>
    public bool CheckForUpdatesOnStartup => CheckForUpdatesOnStartupCheckBox.IsChecked == true;
    /// <summary>Gets a value indicating whether the main window should start maximized.</summary>
    public bool StartMaximized => StartMaximizedCheckBox.IsChecked == true;
    /// <summary>Gets a value indicating whether the Library sidebar section should be visible.</summary>
    public bool ShowLocalLibrarySection => ShowLocalLibrarySectionCheckBox.IsChecked == true;
    /// <summary>Gets a value indicating whether the Own Radios sidebar section should be visible.</summary>
    public bool ShowOwnRadiosSection => ShowOwnRadiosSectionCheckBox.IsChecked == true;
    /// <summary>Gets a value indicating whether the My Podcasts sidebar section should be visible.</summary>
    public bool ShowMyPodcastsSection => ShowMyPodcastsSectionCheckBox.IsChecked == true;
    /// <summary>Gets a value indicating whether the Plex sidebar section should be visible.</summary>
    public bool ShowPlexSection => ShowPlexSectionCheckBox.IsChecked == true;

    private static PlexServerSettings ClonePlexServer(PlexServerSettings server) => new()
    {
        Id = server.Id,
        Name = server.Name,
        BaseUrl = server.BaseUrl
    };

    /// <summary>Copies the complete in-memory server connection and streaming preferences.</summary>
    /// <param name="server">Original server configuration.</param>
    /// <returns>An independent connection retaining profile and streaming identity.</returns>
    private static OrynivoServerSettings CloneOrynivoServer(OrynivoServerSettings server) => new()
    {
        Id = server.Id,
        Name = server.Name,
        BaseUrl = server.BaseUrl,
        ApiKey = server.ApiKey,
        ProfileId = server.ProfileId,
        StreamingFormat = server.StreamingFormat,
        StreamingBitrateKbps = server.StreamingBitrateKbps
    };

    private static OutputProfile CloneOutputProfile(OutputProfile profile) => new()
    {
        Name = profile.Name,
        Backend = profile.Backend,
        SelectedDriverName = profile.SelectedDriverName,
        SelectedWasapiDeviceId = profile.SelectedWasapiDeviceId,
        SelectedWasapiDeviceName = profile.SelectedWasapiDeviceName,
        CoreAudioMatchRate = profile.CoreAudioMatchRate,
        CoreAudioExclusive = profile.CoreAudioExclusive,
        CoreAudioRestoreRate = profile.CoreAudioRestoreRate,
        CoreAudioBypass = profile.CoreAudioBypass,
        SelectedAirPlayDeviceId = profile.SelectedAirPlayDeviceId,
        SelectedAirPlayDeviceName = profile.SelectedAirPlayDeviceName,
        SelectedAirPlayHost = profile.SelectedAirPlayHost,
        SelectedAirPlayPort = profile.SelectedAirPlayPort
    };

    private Button CreateStyledButton(string content, double width, double height, Thickness margin = default)
    {
        var btn = new Button
        {
            Content = content,
            Width = width,
            Height = height,
            Margin = margin
        };
        if (TryGetResource("SettingsButtonTheme", ThemeVariant.Default, out var res) && res is ControlTheme theme)
            btn.Theme = theme;
        return btn;
    }

    private CancellationTokenSource? _orynivoStatusCts;
    private CancellationTokenSource? _plexStatusCts;

    /// <summary>
    /// Probes a server's reachability off the UI thread and updates its badge, so opening Settings
    /// never blocks on network calls. Stale results are ignored once the list is rebuilt or closed.
    /// </summary>
    /// <param name="badge">The badge to update with the outcome.</param>
    /// <param name="probe">The asynchronous connectivity probe returning success.</param>
    /// <param name="cancellationToken">Token cancelling a superseded or closed check.</param>
    private async void CheckServerStatusAsync(
        StatusBadge badge,
        TextBlock detail,
        string serverId,
        Func<CancellationToken, Task<bool>> probe,
        CancellationToken cancellationToken)
    {
        bool ok;
        try { ok = await probe(cancellationToken); }
        catch { ok = false; }
        if (cancellationToken.IsCancellationRequested)
            return;
        var loc = LocalizationManager.Current;
        if (ok)
        {
            ServerConnectionStore.RecordSuccess(serverId);
            badge.State = StatusBadgeState.Ok;
            badge.Text = loc.StatusAvailable;
            detail.IsVisible = false;
            return;
        }

        // Unreachable: show a clear status plus the last successful connection so the
        // user can tell a transient outage apart from a server that never worked.
        badge.State = StatusBadgeState.Warning;
        badge.Text = loc.ServerUnreachable;
        var last = ServerConnectionStore.GetLastConnected(serverId);
        detail.Text = last is long ts
            ? string.Format(
                loc.ServerLastConnected,
                DateTimeOffset.FromUnixTimeSeconds(ts).LocalDateTime.ToString("g", CultureInfo.CurrentCulture))
            : loc.ServerNeverConnected;
        detail.IsVisible = true;
    }

    /// <summary>Creates the muted per-server status-detail line shown when a server is unreachable.</summary>
    /// <returns>A collapsed detail text block.</returns>
    private static TextBlock CreateServerStatusDetail() => new()
    {
        FontSize = 11,
        IsVisible = false,
        Foreground = AvaloniaApp.Current!.Resources["AppMutedTextBrush"] as IBrush,
        TextTrimming = TextTrimming.CharacterEllipsis,
        Margin = new Thickness(0, 2, 0, 0)
    };

    /// <summary>Tests whether a Plex server responds to a music-library listing.</summary>
    /// <param name="server">The server to probe.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns><see langword="true"/> when the server responds successfully.</returns>
    private async Task<bool> ProbePlexServerAsync(PlexServerSettings server, CancellationToken cancellationToken)
    {
        var token = _plexTokens.GetValueOrDefault(server.Id);
        await new PlexServerClient().GetAudioLibrariesAsync(server, token, cancellationToken);
        return true;
    }

    /// <summary>Creates a live connection-status badge for a server row.</summary>
    /// <returns>A badge in the pending "checking" state.</returns>
    private static StatusBadge CreateServerStatusBadge() => new()
    {
        State = StatusBadgeState.Off,
        Text = LocalizationManager.Current.StatusChecking,
        Margin = new Thickness(8, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center
    };

    /// <summary>Creates the initially hidden badge that displays an Orynivo Server version.</summary>
    /// <returns>A collapsed version badge.</returns>
    private static StatusBadge CreateServerVersionBadge() => new()
    {
        State = StatusBadgeState.Off,
        IsVisible = false,
        Margin = new Thickness(8, 0, 0, 0),
        VerticalAlignment = VerticalAlignment.Center
    };

    /// <summary>Probes an Orynivo Server and updates its connection and version badges.</summary>
    /// <param name="statusBadge">Connection-status badge.</param>
    /// <param name="versionBadge">Badge that displays the returned server version.</param>
    /// <param name="detail">Muted failure detail.</param>
    /// <param name="server">Server configuration to probe.</param>
    /// <param name="cancellationToken">Token cancelling a superseded list probe.</param>
    private async void CheckOrynivoServerStatusAsync(
        StatusBadge statusBadge,
        StatusBadge versionBadge,
        TextBlock detail,
        OrynivoServerSettings server,
        CancellationToken cancellationToken)
    {
        OrynivoServerInfo? info;
        try
        {
            using var client = new OrynivoServerClient();
            info = await client.TestConnectionAsync(server, cancellationToken);
        }
        catch
        {
            info = null;
        }
        if (cancellationToken.IsCancellationRequested)
            return;

        if (info is not null)
        {
            ServerConnectionStore.RecordSuccess(server.Id);
            statusBadge.State = StatusBadgeState.Ok;
            statusBadge.Text = LocalizationManager.Current.StatusAvailable;
            versionBadge.Text = string.Format(LocalizationManager.Current.VersionLabel, info.Version);
            versionBadge.IsVisible = true;
            detail.IsVisible = false;
            return;
        }

        statusBadge.State = StatusBadgeState.Warning;
        statusBadge.Text = LocalizationManager.Current.ServerUnreachable;
        versionBadge.IsVisible = false;
        var last = ServerConnectionStore.GetLastConnected(server.Id);
        detail.Text = last is long timestamp
            ? string.Format(
                LocalizationManager.Current.ServerLastConnected,
                DateTimeOffset.FromUnixTimeSeconds(timestamp).ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
            : LocalizationManager.Current.ServerNeverConnected;
        detail.IsVisible = true;
    }

    private void RebuildPlexServerList()
    {
        PlexServersPanel.Children.Clear();
        _plexStatusCts?.Cancel();
        _plexStatusCts?.Dispose();
        _plexStatusCts = new CancellationTokenSource();
        var statusToken = _plexStatusCts.Token;
        var primaryBrush = AvaloniaApp.Current!.Resources["AppPrimaryTextBrush"] as IBrush;
        var mutedBrush = AvaloniaApp.Current!.Resources["AppMutedTextBrush"] as IBrush;
        foreach (var server in _plexServers)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var description = new StackPanel();
            description.Children.Add(new TextBlock
            {
                Text = server.Name,
                FontWeight = FontWeight.SemiBold,
                Foreground = primaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            description.Children.Add(new TextBlock
            {
                Text = server.BaseUrl,
                FontSize = 11,
                Foreground = mutedBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            var statusDetail = CreateServerStatusDetail();
            description.Children.Add(statusDetail);
            row.Children.Add(description);

            var statusBadge = CreateServerStatusBadge();
            Grid.SetColumn(statusBadge, 1);
            row.Children.Add(statusBadge);

            var editButton = CreateStyledButton(LocalizationManager.Current.PlexEditServer, 80, 28, new Thickness(8, 0, 0, 0));
            editButton.Tag = server.Id;
            editButton.Click += EditPlexServerButton_OnClick;
            Grid.SetColumn(editButton, 2);
            row.Children.Add(editButton);

            var removeButton = CreateStyledButton(LocalizationManager.Current.PlexRemoveServer, 80, 28, new Thickness(8, 0, 0, 0));
            removeButton.Tag = server.Id;
            removeButton.Click += RemovePlexServerButton_OnClick;
            Grid.SetColumn(removeButton, 3);
            row.Children.Add(removeButton);

            PlexServersPanel.Children.Add(row);

            var plexServer = server;
            CheckServerStatusAsync(statusBadge, statusDetail, plexServer.Id, ct => ProbePlexServerAsync(plexServer, ct), statusToken);
        }
    }

    private async void AddPlexServerButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new PlexServerDialog();
        if (await dialog.ShowDialog<bool?>(GetHostWindow()) != true)
            return;
        _plexServers.Add(dialog.Server);
        _plexTokens[dialog.Server.Id] = dialog.Token;
        _plexCredentialsChanged = true;
        RebuildPlexServerList();
    }

    private async void EditPlexServerButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id })
            return;
        var index = _plexServers.FindIndex(server => server.Id == id);
        if (index < 0)
            return;
        var dialog = new PlexServerDialog(_plexServers[index], _plexTokens.GetValueOrDefault(id));
        if (await dialog.ShowDialog<bool?>(GetHostWindow()) != true)
            return;
        _plexServers[index] = dialog.Server;
        _plexTokens[id] = dialog.Token;
        _plexCredentialsChanged = true;
        RebuildPlexServerList();
    }

    private void RemovePlexServerButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id })
            return;
        _plexServers.RemoveAll(server => server.Id == id);
        _plexTokens.Remove(id);
        _plexCredentialsChanged = true;
        RebuildPlexServerList();
    }

    private void RebuildOrynivoServerList()
    {
        OrynivoServersPanel.Children.Clear();
        _orynivoStatusCts?.Cancel();
        _orynivoStatusCts?.Dispose();
        _orynivoStatusCts = new CancellationTokenSource();
        var statusToken = _orynivoStatusCts.Token;
        var primaryBrush = AvaloniaApp.Current!.Resources["AppPrimaryTextBrush"] as IBrush;
        var mutedBrush   = AvaloniaApp.Current!.Resources["AppMutedTextBrush"]   as IBrush;
        foreach (var server in _orynivoServers)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var description = new StackPanel();
            description.Children.Add(new TextBlock
            {
                Text = server.Name,
                FontWeight = FontWeight.SemiBold,
                Foreground = primaryBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            description.Children.Add(new TextBlock
            {
                Text = server.BaseUrl,
                FontSize = 11,
                Foreground = mutedBrush,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
            var statusDetail = CreateServerStatusDetail();
            description.Children.Add(statusDetail);
            var capabilityDetail = CreateServerStatusDetail();
            description.Children.Add(capabilityDetail);
            row.Children.Add(description);

            var statusBadge = CreateServerStatusBadge();
            Grid.SetColumn(statusBadge, 1);
            row.Children.Add(statusBadge);

            var versionBadge = CreateServerVersionBadge();
            Grid.SetColumn(versionBadge, 2);
            row.Children.Add(versionBadge);

            var scanDetail = CreateServerStatusDetail();
            description.Children.Add(scanDetail);

            var scanButton = CreateStyledButton(
                LocalizationManager.Current.OrynivoStartServerScan,
                double.NaN,
                28,
                new Thickness(8, 0, 0, 0));
            scanButton.Tag = new OrynivoServerScanAction(server, scanDetail, statusBadge, statusToken, false);
            scanButton.Click += ScanOrynivoServerButton_OnClick;
            Grid.SetColumn(scanButton, 3);
            row.Children.Add(scanButton);

            var replayGainButton = CreateStyledButton(
                LocalizationManager.Current.OrynivoCalculateServerReplayGain,
                double.NaN,
                28,
                new Thickness(8, 0, 0, 0));
            replayGainButton.Tag = new OrynivoServerScanAction(server, scanDetail, statusBadge, statusToken, true);
            replayGainButton.Click += ScanOrynivoServerButton_OnClick;
            Grid.SetColumn(replayGainButton, 4);
            row.Children.Add(replayGainButton);

            var editButton = CreateStyledButton(LocalizationManager.Current.OrynivoEditServer, 80, 28, new Thickness(8, 0, 0, 0));
            editButton.Tag    = server.Id;
            editButton.Click += EditOrynivoServerButton_OnClick;
            Grid.SetColumn(editButton, 5);
            row.Children.Add(editButton);

            var cacheButton = CreateStyledButton(LocalizationManager.Current.ClearCache, 90, 28, new Thickness(8, 0, 0, 0));
            cacheButton.Tag    = server.Id;
            cacheButton.Click += ClearOrynivoServerCacheButton_OnClick;
            Grid.SetColumn(cacheButton, 6);
            row.Children.Add(cacheButton);

            var updateButton = CreateStyledButton(LocalizationManager.Current.UpdateServer, double.NaN, 28, new Thickness(8, 0, 0, 0));
            updateButton.Tag = server;
            updateButton.Click += UpdateOrynivoServerButton_OnClick;
            Grid.SetColumn(updateButton, 7);
            row.Children.Add(updateButton);

            var removeButton = CreateStyledButton(LocalizationManager.Current.OrynivoRemoveServer, 80, 28, new Thickness(8, 0, 0, 0));
            removeButton.Tag    = server.Id;
            removeButton.Click += RemoveOrynivoServerButton_OnClick;
            Grid.SetColumn(removeButton, 8);
            row.Children.Add(removeButton);

            OrynivoServersPanel.Children.Add(row);

            var orynivoServer = server;
            CheckOrynivoServerStatusAsync(statusBadge, versionBadge, statusDetail, orynivoServer, statusToken);
            CheckServerCapabilitiesAsync(capabilityDetail, orynivoServer, statusToken);
        }

        RefreshRemoteCacheSize();
    }

    private async void ScanOrynivoServerButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button
            {
                Tag: OrynivoServerScanAction action
            } button)
        {
            return;
        }

        SetOrynivoServerOperationButtonsEnabled(button, false);
        action.Detail.IsVisible = true;
        action.Detail.Text = action.ReplayGainOnly
            ? LocalizationManager.Current.ReplayGainCalculating
            : LocalizationManager.Current.OrynivoServerScanStarting;
        action.StatusBadge.State = StatusBadgeState.Off;
        action.StatusBadge.Text = LocalizationManager.Current.ScanRunning;
        try
        {
            using var client = new OrynivoServerClient();
            var started = action.ReplayGainOnly
                ? await client.TriggerReplayGainCalculationAsync(
                    action.Server,
                    action.CancellationToken)
                : await client.TriggerScanAsync(
                    action.Server,
                    cancellationToken: action.CancellationToken);
            if (!started)
            {
                action.Detail.Text = LocalizationManager.Current.OrynivoServerScanStartFailed;
                action.StatusBadge.State = StatusBadgeState.Warning;
                action.StatusBadge.Text = LocalizationManager.Current.ServerUnreachable;
                return;
            }

            while (!action.CancellationToken.IsCancellationRequested)
            {
                var status = await client.GetScanStatusAsync(
                    action.Server,
                    action.CancellationToken);
                if (status is null)
                {
                    action.Detail.Text = LocalizationManager.Current.OrynivoServerScanStartFailed;
                    action.StatusBadge.State = StatusBadgeState.Warning;
                    action.StatusBadge.Text = LocalizationManager.Current.ServerUnreachable;
                    return;
                }

                action.Detail.Text = action.ReplayGainOnly
                    ? FormatOrynivoServerReplayGainStatus(status)
                    : FormatOrynivoServerScanStatus(status);
                if (!status.IsRunning)
                {
                    action.StatusBadge.State = string.IsNullOrWhiteSpace(status.Error)
                        ? StatusBadgeState.Ok
                        : StatusBadgeState.Warning;
                    action.StatusBadge.Text = string.IsNullOrWhiteSpace(status.Error)
                        ? LocalizationManager.Current.StatusAvailable
                        : LocalizationManager.Current.ServerUnreachable;
                    return;
                }

                await Task.Delay(1000, action.CancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (!action.CancellationToken.IsCancellationRequested)
                SetOrynivoServerOperationButtonsEnabled(button, true);
        }
    }

    private static void SetOrynivoServerOperationButtonsEnabled(Button source, bool enabled)
    {
        if (source.Parent is not Grid row)
        {
            source.IsEnabled = enabled;
            return;
        }

        foreach (var operationButton in row.Children
                     .OfType<Button>()
                     .Where(static candidate => candidate.Tag is OrynivoServerScanAction))
        {
            operationButton.IsEnabled = enabled;
        }
    }

    private static string FormatOrynivoServerScanStatus(OrynivoScanStatus status)
    {
        var localization = LocalizationManager.Current;
        if (!string.IsNullOrWhiteSpace(status.Error))
            return string.Format(localization.OrynivoServerScanFailed, status.Error);
        if (status.IsRunning)
        {
            return status.Total > 0
                ? string.Format(
                    localization.OrynivoServerScanProgress,
                    status.Current,
                    status.Total,
                    Path.GetFileName(status.CurrentFile) is { Length: > 0 } name
                        ? name
                        : status.Path ?? string.Empty)
                : string.Format(
                    localization.OrynivoServerScanDiscovering,
                    status.Path ?? status.CurrentFile ?? string.Empty);
        }

        return status.LastResult is { } result
            ? string.Format(
                localization.OrynivoServerScanCompleted,
                result.Total,
                result.Added,
                result.Updated,
                result.Removed,
                result.Failed)
            : localization.OrynivoServerScanIdle;
    }

    private static string FormatOrynivoServerReplayGainStatus(OrynivoScanStatus status)
    {
        var localization = LocalizationManager.Current;
        if (!string.IsNullOrWhiteSpace(status.Error))
            return string.Format(localization.ReplayGainCalculationFailed, status.Error);
        if (status.IsRunning)
        {
            return status.Total > 0
                ? $"{localization.ReplayGainCalculating} {status.Current}/{status.Total} – {Path.GetFileName(status.CurrentFile)}"
                : localization.ReplayGainCalculating;
        }

        return string.Format(
            localization.ReplayGainCalculated,
            status.LastResult?.Updated ?? 0);
    }

    /// <summary>Downloads, verifies, relays, and starts a supported Orynivo Server package update.</summary>
    private async void UpdateOrynivoServerButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: OrynivoServerSettings server } button)
            return;
        button.IsEnabled = false;
        button.Content = LocalizationManager.Current.UpdatingServer;
        string? packagePath = null;
        try
        {
            using var serverClient = new OrynivoServerClient();
            var info = await serverClient.TestConnectionAsync(server);
            var status = await serverClient.GetUpdateStatusAsync(server);
            if (info is null || status is not { Enabled: true, Supported: true })
                throw new InvalidOperationException();
            var key = typeof(SettingsView).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(attribute => attribute.Key == "OrynivoUpdatePublicKey")?.Value ?? string.Empty;
            using var releases = new ReleaseUpdateService(key);
            var verified = await releases.GetLatestManifestBundleAsync();
            if (!ReleaseUpdateService.IsNewer(info.Version, verified.Manifest.Version))
                throw new InvalidOperationException();
            var asset = verified.Manifest.Assets.FirstOrDefault(candidate =>
                candidate.Component == "server" && candidate.OperatingSystem == "linux" &&
                candidate.Architecture == status.Architecture && candidate.Type == status.InstallType)
                ?? throw new InvalidOperationException();
            packagePath = await releases.DownloadAssetAsync(asset);
            if (!await serverClient.UploadUpdateAsync(server, verified, packagePath, asset.File) ||
                !await serverClient.ApplyUpdateAsync(server))
                throw new InvalidOperationException();
            button.Content = LocalizationManager.Current.ServerUpdateQueued;
        }
        catch (HttpRequestException exception) when (exception.StatusCode.HasValue)
        {
            CrashLogger.Log(exception, $"Server update rejected ({server.Name})");
            button.Content = string.Format(
                LocalizationManager.Current.ServerUpdateRejected,
                (int)exception.StatusCode.Value);
            button.IsEnabled = true;
        }
        catch (Exception exception)
        {
            CrashLogger.Log(exception, $"Server update failed ({server.Name})");
            button.Content = LocalizationManager.Current.ServerUpdateFailed;
            button.IsEnabled = true;
        }
        finally
        {
            if (packagePath is not null)
                File.Delete(packagePath);
        }
    }

    /// <summary>
    /// Probes the server's newer feature endpoints and, if any are missing, shows a concrete
    /// "server does not support …" line so older servers are clearly identified.
    /// </summary>
    /// <param name="target">The detail text block to populate.</param>
    /// <param name="server">The server to probe.</param>
    /// <param name="cancellationToken">Cancellation token tied to the server-list rebuild.</param>
    private async void CheckServerCapabilitiesAsync(
        TextBlock target,
        OrynivoServerSettings server,
        CancellationToken cancellationToken)
    {
        OrynivoServerCapabilities caps;
        try
        {
            using var client = new OrynivoServerClient();
            caps = await client.GetCapabilitiesAsync(server, cancellationToken);
        }
        catch { return; }
        if (cancellationToken.IsCancellationRequested)
            return;

        var loc = LocalizationManager.Current;
        var missing = new List<string>();
        if (caps.TrackFacets == false) missing.Add(loc.CapabilityTrackFacets);
        if (caps.RecentAlbums == false) missing.Add(loc.CapabilityRecentAlbums);
        if (caps.Waveforms == false) missing.Add(loc.CapabilityWaveforms);

        if (missing.Count > 0)
        {
            target.Text = string.Format(loc.ServerMissingFeatures, string.Join(", ", missing));
            target.IsVisible = true;
        }
        else
        {
            target.IsVisible = false;
        }
    }

    /// <summary>Recomputes the combined remote-server cache size off the UI thread and updates the label.</summary>
    private async void RefreshRemoteCacheSize()
    {
        long bytes = 0;
        try { bytes = await Task.Run(RemoteServerCache.GetTotalSizeBytes); }
        catch { /* Size reporting is best-effort. */ }
        RemoteCacheSizeText.Text = string.Format(
            LocalizationManager.Current.RemoteCacheSize, FormatCacheSize(bytes));
    }

    /// <summary>Formats a byte count as a compact human-readable size.</summary>
    /// <param name="bytes">The size in bytes.</param>
    /// <returns>A localized-invariant size string (e.g. "12.3 MB").</returns>
    private static string FormatCacheSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double size = bytes;
        var unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }
        return unit == 0
            ? $"{bytes} {units[unit]}"
            : string.Create(CultureInfo.CurrentCulture, $"{size:0.0} {units[unit]}");
    }

    private void ClearAllRemoteCacheButton_OnClick(object? sender, RoutedEventArgs e)
    {
        RemoteServerCache.ClearAll();
        RefreshRemoteCacheSize();
    }

    private void ClearOrynivoServerCacheButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id })
            return;
        var server = _orynivoServers.FirstOrDefault(item => item.Id == id);
        if (server is null)
            return;
        RemoteServerCache.ClearServer(server);
        RefreshRemoteCacheSize();
    }

    private async void AddOrynivoServerButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new OrynivoServerDialog();
        if (await dialog.ShowDialog<bool?>(GetHostWindow()) != true)
            return;
        _orynivoServers.Add(dialog.Server);
        RebuildOrynivoServerList();
    }

    private async void EditOrynivoServerButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id })
            return;
        var index = _orynivoServers.FindIndex(s => s.Id == id);
        if (index < 0)
            return;
        var dialog = new OrynivoServerDialog(_orynivoServers[index]);
        if (await dialog.ShowDialog<bool?>(GetHostWindow()) != true)
            return;
        _orynivoServers[index] = dialog.Server;
        RebuildOrynivoServerList();
    }

    private void RemoveOrynivoServerButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string id })
            return;
        _orynivoServers.RemoveAll(s => s.Id == id);
        RebuildOrynivoServerList();
    }

    /// <summary>Stops background work and restores the original live equalizer preview when needed.</summary>
    internal void Deactivate()
    {
        _metadataDeactivated = true;
        _mobileRemoteClosed = true;
        MobileRemoteQrImage.Source = null;
        _mobileRemoteQr?.Dispose();
        _mobileRemoteQr = null;
        foreach (var cts in _activeScans.Values)
            cts.Cancel();
        _orynivoStatusCts?.Cancel();
        _plexStatusCts?.Cancel();
        _missingArtistImagesCts?.Cancel();
        _metadataAnalysisCts?.Cancel();
        _replayGainCalculationCts?.Cancel();
        _audioFeatureAnalysisCts?.Cancel();
        _aiEndpointProbeCts?.Cancel();
        _aiEndpointService.Dispose();
        Interlocked.Increment(ref _equalizerPreviewVersion);
        if (!_settingsAccepted)
        {
            var originalProfile = _originalEqualizerProfile?.Clone();
            _ = Task.Run(() => _onEqualizerPreviewChanged?.Invoke(
                _originalEqualizerEnabled,
                originalProfile));
        }
    }

    /// <summary>Returns the main window hosting this settings view.</summary>
    /// <returns>The hosting window.</returns>
    private Window GetHostWindow() =>
        TopLevel.GetTopLevel(this) as Window
        ?? throw new InvalidOperationException("The settings view is not attached to a window.");

    // ------------------------------------------------------------------
    // Navigation
    // ------------------------------------------------------------------

    private void NavListBox_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (NavListBox.SelectedItem is not ListBoxItem { Tag: string tag })
            return;
        AudioDevicePanel.IsVisible             = tag == "AudioDevice";
        VisualizerPanel.IsVisible              = tag == "Visualizer";
        LibraryPanel.IsVisible                 = tag == "Library";
        OrynivoServersSettingsPanel.IsVisible  = tag == "OrynivoServers";
        MetadataPanel.IsVisible                = tag == "Metadata";
        StreamingPanel.IsVisible               = tag == "Streaming";
        AppearancePanel.IsVisible              = tag == "Appearance";
        UserProfilesPanel.IsVisible            = tag == "UserProfiles";
        ArtistInfoPanel.IsVisible              = tag == "ArtistInfo";
        McpPanel.IsVisible                     = tag == "Mcp";
        MobileRemotePanel.IsVisible            = tag == "MobileRemote";
        AiChatPanel.IsVisible                  = tag == "AiChat";
        if (tag == "AiChat" && _aiModelsLoadedForSignature is null &&
            !string.IsNullOrWhiteSpace(AiChatEndpointUrlTextBox.Text))
        {
            _ = RefreshAiModelsAsync(showConnectionSuccess: false);
        }
        if (tag == "Metadata" && !_metadataAnalysisLoaded)
            _ = LoadMetadataProblemsAsync();
    }

    private void UserProfileComboBox_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_profileSelectionUpdating || UserProfileComboBox.SelectedItem is not UserProfile profile ||
            _profileManager is null || !_profileManager.Activate(profile.Id))
            return;
        AudioDatabase.SetActiveProfile(profile.Id);
        ProfileChanged?.Invoke(profile.Id);
    }

    private async void CreateUserProfileButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_profileManager is null)
            return;
        var dialog = new UserProfileDialog();
        if (await dialog.ShowDialog<bool>(GetHostWindow()) != true)
            return;
        try
        {
            var profile = _profileManager.Create(dialog.ProfileName, dialog.MigrateFavorites);
            _profileSelectionUpdating = true;
            UserProfileComboBox.SelectedItem = profile;
            _profileSelectionUpdating = false;
            AudioDatabase.SetActiveProfile(profile.Id);
            _settingsStore.Save(_settings);
            ProfileChanged?.Invoke(profile.Id);
        }
        catch (Exception ex)
        {
            await AppMessageBox.ShowAsync(ex.Message, LocalizationManager.Current.UserProfiles, GetHostWindow());
        }
    }

    private async void RenameUserProfileButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_profileManager is null || UserProfileComboBox.SelectedItem is not UserProfile profile)
            return;
        var dialog = new UserProfileDialog(showMigration: false);
        if (await dialog.ShowDialog<bool>(GetHostWindow()) != true)
            return;
        try
        {
            _profileManager.Rename(profile.Id, dialog.ProfileName);
            UserProfileComboBox.ItemsSource = null;
            UserProfileComboBox.ItemsSource = _profileManager.Profiles;
            UserProfileComboBox.DisplayMemberBinding = new Avalonia.Data.Binding(nameof(UserProfile.DisplayName));
            UserProfileComboBox.SelectedItem = profile;
            _settingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            await AppMessageBox.ShowAsync(ex.Message, LocalizationManager.Current.UserProfiles, GetHostWindow());
        }
    }

    private async void DeleteUserProfileButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_profileManager is null || UserProfileComboBox.SelectedItem is not UserProfile profile)
            return;
        if (!await AppMessageBox.ConfirmAsync(
                string.Format(LocalizationManager.Current.UserProfileDeleteConfirm, profile.DisplayName),
                LocalizationManager.Current.UserProfileDelete,
                GetHostWindow()))
            return;
        try
        {
            _profileManager.Delete(profile.Id);
            UserProfileComboBox.ItemsSource = null;
            UserProfileComboBox.ItemsSource = _profileManager.Profiles;
            UserProfileComboBox.DisplayMemberBinding = new Avalonia.Data.Binding(nameof(UserProfile.DisplayName));
            UserProfileComboBox.SelectedItem = _profileManager.ActiveProfile;
            AudioDatabase.SetActiveProfile(_profileManager.ActiveProfile.Id);
            _settingsStore.Save(_settings);
            ProfileChanged?.Invoke(_profileManager.ActiveProfile.Id);
        }
        catch (Exception ex)
        {
            await AppMessageBox.ShowAsync(ex.Message, LocalizationManager.Current.UserProfiles, GetHostWindow());
        }
    }

    private async void AiChatConnectionValue_OnLostFocus(object? sender, RoutedEventArgs e)
    {
        var signature = GetAiEndpointSignature();
        if (AiChatPanel.IsVisible && signature != _aiModelsLoadedForSignature)
            await RefreshAiModelsAsync(showConnectionSuccess: false);
    }

    private async void AiChatLoadModelsButton_OnClick(object? sender, RoutedEventArgs e) =>
        await RefreshAiModelsAsync(showConnectionSuccess: false);

    private async void AiChatTestConnectionButton_OnClick(object? sender, RoutedEventArgs e) =>
        await RefreshAiModelsAsync(showConnectionSuccess: true);

    private void AiChatModelComboBox_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (AiChatModelComboBox.SelectedItem is string model)
            AiChatModelTextBox.Text = model;
    }

    /// <summary>Loads available models and optionally presents the request as an explicit connection test.</summary>
    /// <param name="showConnectionSuccess">Whether a successful result should be phrased as a connection test.</param>
    /// <returns>A task representing the endpoint request and UI update.</returns>
    private async Task RefreshAiModelsAsync(bool showConnectionSuccess)
    {
        _aiEndpointProbeCts?.Cancel();
        _aiEndpointProbeCts?.Dispose();
        _aiEndpointProbeCts = new CancellationTokenSource();
        var cancellationToken = _aiEndpointProbeCts.Token;
        var endpoint = AiChatEndpointUrlTextBox.Text?.Trim() ?? string.Empty;
        var apiKey = AiChatApiKeyTextBox.Text?.Trim() ?? string.Empty;
        var selectedModel = AiChatModelTextBox.Text?.Trim() ?? string.Empty;

        AiChatLoadModelsButton.IsEnabled = false;
        AiChatTestConnectionButton.IsEnabled = false;
        AiChatConnectionStatusTextBlock.Text = LocalizationManager.Current.AiChatConnectionTesting;
        try
        {
            var models = await _aiEndpointService.GetModelsAsync(endpoint, apiKey, cancellationToken);
            _aiModels.Clear();
            _aiModels.AddRange(models);
            AiChatModelComboBox.ItemsSource = null;
            AiChatModelComboBox.ItemsSource = _aiModels;
            var selectedIndex = _aiModels.FindIndex(model =>
                string.Equals(model, selectedModel, StringComparison.OrdinalIgnoreCase));
            if (selectedIndex >= 0)
                AiChatModelComboBox.SelectedIndex = selectedIndex;
            else if (string.IsNullOrWhiteSpace(selectedModel) && _aiModels.Count > 0)
                AiChatModelComboBox.SelectedIndex = 0;

            _aiModelsLoadedForSignature = GetAiEndpointSignature();
            AiChatConnectionStatusTextBlock.Text = _aiModels.Count == 0
                ? LocalizationManager.Current.AiChatNoModels
                : string.Format(
                    showConnectionSuccess
                        ? LocalizationManager.Current.AiChatConnectionSucceeded
                        : LocalizationManager.Current.AiChatModelsLoaded,
                    _aiModels.Count);
        }
        catch (OperationCanceledException)
        {
        }
        catch
        {
            _aiModelsLoadedForSignature = null;
            AiChatConnectionStatusTextBlock.Text = LocalizationManager.Current.AiChatConnectionFailed;
        }
        finally
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                AiChatLoadModelsButton.IsEnabled = true;
                AiChatTestConnectionButton.IsEnabled = true;
            }
        }
    }

    private string GetAiEndpointSignature() => string.Concat(
        AiChatEndpointUrlTextBox.Text?.Trim(),
        "\n",
        AiChatApiKeyTextBox.Text?.Trim());

    private async Task LoadMetadataProblemsAsync()
    {
        if (_metadataDeactivated || _metadataAnalysisRunning || _metadataRepairRunning)
            return;
        _metadataAnalysisCts?.Cancel();
        _metadataAnalysisCts?.Dispose();
        _metadataAnalysisCts = new CancellationTokenSource();
        var cancellationToken = _metadataAnalysisCts.Token;
        _metadataAnalysisLoaded = true;
        InitializeMetadataFilters();
        _metadataAnalysisRunning = true;
        var inspectFiles = MetadataInspectFilesCheckBox.IsChecked == true;
        var activity = new MetadataReviewActivity();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        void UpdateProgress()
        {
            var snapshot = activity.Snapshot();
            MetadataActivityTextBlock.Text = snapshot.Text;
            MetadataAnalysisProgressBar.IsIndeterminate = !snapshot.Percent.HasValue;
            MetadataAnalysisProgressBar.Value = snapshot.Percent ?? 0;
        }
        timer.Tick += (_, _) => UpdateProgress();
        MetadataProgressPanel.IsVisible = true;
        UpdateProgress();
        timer.Start();
        RefreshMetadataAnalysisButton.IsEnabled = false;
        CancelMetadataAnalysisButton.IsEnabled = true;
        MetadataInspectFilesCheckBox.IsEnabled = false;
        _metadataDoctorRows = [];
        _metadataDoctorUnavailableServers = 0;
        ApplyMetadataDoctorFilter();
        try
        {
            var localTask = Task.Run(() =>
            {
                using var database = AudioDatabase.OpenDefault();
                return LibraryMetadataRepairService.Analyze(
                    database.GetMetadataRepairTracks(), cancellationToken: cancellationToken,
                    inspectFiles: inspectFiles, progress: activity);
            }, cancellationToken);
            using var serverClient = new OrynivoServerClient();
            var remoteTasks = _orynivoServers.Select(async server =>
                (Server: server, Candidates: await serverClient.GetLibraryDoctorAsync(server, cancellationToken, inspectFiles)))
                .ToList();
            var localCandidates = await localTask;
            cancellationToken.ThrowIfCancellationRequested();
            var rows = localCandidates.Select(candidate => CreateMetadataProblemRow(
                    LocalizationManager.Current.LocalSource,
                    candidate.FolderPath,
                    candidate.Tracks.Count,
                    candidate.HighestSeverity,
                    candidate.Findings.Select<LibraryDoctorFinding, (string Code, int Count)>(
                        finding => (finding.Code, finding.AffectedTrackCount)),
                    candidate))
                .ToList();
            _metadataDoctorRows = rows;
            ApplyMetadataDoctorFilter();
            activity.Report(new("servers", 0, 0));
            while (remoteTasks.Count > 0)
            {
                var finished = await Task.WhenAny(remoteTasks);
                remoteTasks.Remove(finished);
                var result = await finished;
                cancellationToken.ThrowIfCancellationRequested();
                if (result.Candidates is null)
                    _metadataDoctorUnavailableServers++;
                else
                    rows.AddRange(result.Candidates.Select(candidate => CreateMetadataProblemRow(
                    result.Server.Name,
                    candidate.FolderPath,
                    candidate.TrackCount,
                    candidate.HighestSeverity,
                    candidate.Findings.Select(finding => (Code: finding.Code, Count: finding.Count)),
                    null)));
                _metadataDoctorRows = rows.ToList();
                ApplyMetadataDoctorFilter();
            }
            _metadataDoctorRows = rows;
            ApplyMetadataDoctorFilter();
        }
        catch (OperationCanceledException)
        {
            _metadataAnalysisLoaded = false;
            MetadataStatusTextBlock.Text = LocalizationManager.Current.MetadataAnalysisCancelled;
        }
        catch (Exception ex)
        {
            _metadataAnalysisLoaded = false;
            CrashLogger.Log(ex, "Library Doctor analysis");
            _metadataDoctorRows = [];
            _metadataDoctorUnavailableServers = 0;
            MetadataProblemsDataGrid.ItemsSource = null;
            MetadataStatusTextBlock.Text = LocalizationManager.Current.MetadataAnalysisFailed;
        }
        finally
        {
            timer.Stop();
            _metadataAnalysisRunning = false;
            MetadataProgressPanel.IsVisible = false;
            MetadataInspectFilesCheckBox.IsEnabled = true;
            if (_metadataAnalysisCts?.Token == cancellationToken)
            {
                RefreshMetadataAnalysisButton.IsEnabled = true;
                CancelMetadataAnalysisButton.IsEnabled = false;
            }
        }
    }

    private void InitializeMetadataFilters()
    {
        if (MetadataSeverityFilterComboBox.ItemsSource is null)
        {
            var localized = LocalizationManager.Current;
            MetadataSeverityFilterComboBox.ItemsSource = new[]
            {
                new SettingChoice<LibraryDoctorSeverity?>(null, localized.MetadataSeverityAll),
                new SettingChoice<LibraryDoctorSeverity?>(LibraryDoctorSeverity.Error, localized.MetadataSeverityError),
                new SettingChoice<LibraryDoctorSeverity?>(LibraryDoctorSeverity.Warning, localized.MetadataSeverityWarning),
                new SettingChoice<LibraryDoctorSeverity?>(LibraryDoctorSeverity.Information, localized.MetadataSeverityInformation)
            };
            MetadataSeverityFilterComboBox.SelectedIndex = 0;
        }
        if (MetadataIssueFilterComboBox.ItemsSource is null)
        {
            var localized = LocalizationManager.Current;
            MetadataIssueFilterComboBox.ItemsSource = new[]
            {
                new SettingChoice<string?>(null, localized.MetadataIssueAll),
                new SettingChoice<string?>("album", localized.MetadataIssueAlbums),
                new SettingChoice<string?>("album-artist", localized.MetadataIssueArtists),
                new SettingChoice<string?>("title", localized.MetadataIssueMissingTitles),
                new SettingChoice<string?>("track-number", localized.MetadataIssueMissingNumbers),
                new SettingChoice<string?>("duplicate-track-number", localized.MetadataIssueDuplicateNumbers),
                new SettingChoice<string?>("replaygain", localized.MetadataIssueReplayGain),
                new SettingChoice<string?>("musicbrainz-id", localized.MetadataIssueMusicBrainzIds),
                new SettingChoice<string?>("incomplete-album", localized.MetadataIssueIncompleteAlbum),
                new SettingChoice<string?>("album-artwork", localized.MetadataIssueAlbumArtwork),
                new SettingChoice<string?>("artist-image", localized.MetadataIssueArtistImage),
                new SettingChoice<string?>("missing-file", localized.MetadataIssueMissingFiles),
                new SettingChoice<string?>("unreadable-file", localized.MetadataIssueUnreadableFiles),
                new SettingChoice<string?>("likely-duplicate", localized.MetadataIssueLikelyDuplicates),
                new SettingChoice<string?>("exact-duplicate", localized.MetadataIssueExactDuplicates),
                new SettingChoice<string?>("alternate-recording", localized.MetadataIssueAlternateRecordings),
                new SettingChoice<string?>("artist-name-variant", localized.MetadataIssueArtistNameVariants)
            };
            MetadataIssueFilterComboBox.SelectedIndex = 0;
        }
    }

    private void ApplyMetadataDoctorFilter()
    {
        var selected = (MetadataSeverityFilterComboBox.SelectedItem as SettingChoice<LibraryDoctorSeverity?>)?.Value;
        var issueCode = (MetadataIssueFilterComboBox.SelectedItem as SettingChoice<string?>)?.Value;
        IEnumerable<MetadataProblemRow> filtered = selected.HasValue
            ? _metadataDoctorRows.Where(row => row.SeverityValue == selected.Value)
            : _metadataDoctorRows;
        if (!string.IsNullOrWhiteSpace(issueCode))
            filtered = filtered.Where(row => row.FindingCodes.Contains(issueCode));
        var candidates = filtered.ToList();
        var previousSelection = MetadataProblemsDataGrid.SelectedItem as MetadataProblemRow;
        MetadataProblemsDataGrid.ItemsSource = candidates;
        if (previousSelection is not null && candidates.Contains(previousSelection))
            MetadataProblemsDataGrid.SelectedItem = previousSelection;
        var strings = LocalizationManager.Current;
        var summary = candidates.Count == 0
            ? strings.MetadataNoFindings
            : string.Format(CultureInfo.CurrentCulture, strings.MetadataDoctorSummary,
                candidates.Count(candidate => candidate.SeverityValue == LibraryDoctorSeverity.Error),
                candidates.Count(candidate => candidate.SeverityValue == LibraryDoctorSeverity.Warning),
                candidates.Count(candidate => candidate.SeverityValue == LibraryDoctorSeverity.Information));
        MetadataStatusTextBlock.Text = _metadataDoctorUnavailableServers == 0
            ? summary
            : $"{summary} · {string.Format(CultureInfo.CurrentCulture, strings.MetadataDoctorServersUnavailable, _metadataDoctorUnavailableServers)}";
    }

    private void MetadataSeverityFilter_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_metadataAnalysisLoaded)
            ApplyMetadataDoctorFilter();
    }

    private static string FormatDoctorSeverity(LibraryDoctorSeverity severity) => severity switch
    {
        LibraryDoctorSeverity.Error => LocalizationManager.Current.MetadataSeverityError,
        LibraryDoctorSeverity.Warning => LocalizationManager.Current.MetadataSeverityWarning,
        _ => LocalizationManager.Current.MetadataSeverityInformation
    };

    private static string BuildMetadataIssueSummary(MetadataFolderCandidate candidate)
        => BuildMetadataIssueSummary(candidate.Findings
            .Select<LibraryDoctorFinding, (string Code, int Count)>(
                finding => (finding.Code, finding.AffectedTrackCount)));

    private static string BuildMetadataIssueSummary(IEnumerable<(string Code, int Count)> findings)
    {
        var strings = LocalizationManager.Current;
        var issues = new List<string>();
        foreach (var (code, count) in findings)
        {
            issues.Add(code switch
            {
                "album" => strings.MetadataIssueAlbums,
                "album-artist" => strings.MetadataIssueArtists,
                "title" => strings.MetadataIssueMissingTitles,
                "track-number" => strings.MetadataIssueMissingNumbers,
                "duplicate-track-number" => strings.MetadataIssueDuplicateNumbers,
                "replaygain" => string.Format(CultureInfo.CurrentCulture, strings.MetadataIssueMissingReplayGain, count),
                "musicbrainz-id" => string.Format(CultureInfo.CurrentCulture, strings.MetadataIssueMissingMusicBrainzIds, count),
                "incomplete-album" => string.Format(CultureInfo.CurrentCulture, strings.MetadataIssueIncompleteAlbum, count),
                "album-artwork" => strings.MetadataIssueAlbumArtwork,
                "artist-image" => strings.MetadataIssueArtistImage,
                "missing-file" => string.Format(CultureInfo.CurrentCulture, strings.MetadataIssueMissingFiles, count),
                "unreadable-file" => string.Format(CultureInfo.CurrentCulture, strings.MetadataIssueUnreadableFiles, count),
                "likely-duplicate" => string.Format(CultureInfo.CurrentCulture, strings.MetadataIssueLikelyDuplicates, count),
                "exact-duplicate" => string.Format(CultureInfo.CurrentCulture, strings.MetadataIssueExactDuplicates, count),
                "alternate-recording" => string.Format(CultureInfo.CurrentCulture, strings.MetadataIssueAlternateRecordings, count),
                "artist-name-variant" => string.Format(CultureInfo.CurrentCulture, strings.MetadataIssueArtistNameVariants, count),
                _ => code
            });
        }
        return string.Join(" · ", issues);
    }

    private static MetadataProblemRow CreateMetadataProblemRow(
        string source,
        string folder,
        int trackCount,
        LibraryDoctorSeverity severity,
        IEnumerable<(string Code, int Count)> findings,
        MetadataFolderCandidate? candidate)
    {
        var materialized = findings.ToList();
        return new MetadataProblemRow(
            source,
            folder,
            severity,
            FormatDoctorSeverity(severity),
            BuildMetadataIssueSummary(materialized),
            trackCount,
            materialized.Select(finding => finding.Code).ToHashSet(StringComparer.Ordinal),
            candidate);
    }

    private async Task OpenSelectedMetadataRepairAsync()
    {
        if (_metadataRepairRunning)
            return;
        if (MetadataProblemsDataGrid.SelectedItem is not MetadataProblemRow row)
            return;
        if (row.Candidate is null)
            return;
        _metadataRepairRunning = true;
        OpenMetadataRepairButton.IsEnabled = false;
        RefreshMetadataAnalysisButton.IsEnabled = false;
        try
        {
            var dialog = new MetadataRepairDialog(row.Candidate);
            if (await dialog.ShowDialog<bool>(GetHostWindow()) != true || dialog.SelectedMatch is null)
                return;
            // A pending server result must not republish the old local finding after a repair.
            _metadataAnalysisCts?.Cancel();
            while (_metadataAnalysisRunning)
                await Task.Delay(50);
            var overrides = LibraryMetadataRepairService.CreateOverrides(row.Candidate, dialog.SelectedMatch);
            MetadataStatusTextBlock.Text = LocalizationManager.Current.MetadataPhaseSaving;
            await Task.Run(() =>
            {
                using var database = AudioDatabase.OpenDefault();
                database.ApplyTrackMetadataOverrides(overrides);
                TrackSearchIndex.Rebuild(database.GetAll());
            });
            MetadataStatusTextBlock.Text = LocalizationManager.Current.MetadataRepairSuccess;
            LocalLibraryChanged?.Invoke();
            _metadataAnalysisLoaded = false;
        }
        catch (Exception ex)
        {
            CrashLogger.Log(ex, "Metadata review correction");
            MetadataStatusTextBlock.Text = LocalizationManager.Current.MetadataAnalysisFailed;
        }
        finally
        {
            _metadataRepairRunning = false;
            RefreshMetadataAnalysisButton.IsEnabled = !_metadataAnalysisRunning;
            OpenMetadataRepairButton.IsEnabled = MetadataProblemsDataGrid.SelectedItem is MetadataProblemRow { Candidate: not null };
        }
        if (!_metadataAnalysisLoaded && !_metadataDeactivated)
            await LoadMetadataProblemsAsync();
    }

    private async void MetadataProblemsDataGrid_OnDoubleTapped(object? sender, Avalonia.Input.TappedEventArgs e) =>
        await OpenSelectedMetadataRepairAsync();

    private void MetadataProblemsDataGrid_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        var row = MetadataProblemsDataGrid.SelectedItem as MetadataProblemRow;
        OpenMetadataRepairButton.IsEnabled = !_metadataRepairRunning && row?.Candidate is not null;
        MetadataSelectionTextBlock.Text = row is null ? LocalizationManager.Current.MetadataSelectHint
            : row.Candidate is null ? LocalizationManager.Current.MetadataRemoteReadOnly
            : LocalizationManager.Current.MetadataActionGuide;
    }

    private async void OpenMetadataRepairButton_OnClick(object? sender, RoutedEventArgs e) =>
        await OpenSelectedMetadataRepairAsync();

    private async void RefreshMetadataAnalysisButton_OnClick(object? sender, RoutedEventArgs e)
    {
        _metadataAnalysisLoaded = false;
        await LoadMetadataProblemsAsync();
    }

    private void CancelMetadataAnalysisButton_OnClick(object? sender, RoutedEventArgs e) =>
        _metadataAnalysisCts?.Cancel();

    /// <summary>Requests a duplicate-resolution review from the host window.</summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">The click event data.</param>
    private void ResolveDuplicatesButton_OnClick(object? sender, RoutedEventArgs e)
        => DuplicateResolutionRequested?.Invoke();

    /// <summary>Refreshes the Last.fm scrobbling connection status text.</summary>
    private void UpdateLastFmScrobblingStatus()
    {
        var username = _settings.LastFmUsername;
        LastFmScrobblingStatusTextBlock.Text = string.IsNullOrWhiteSpace(username)
            ? LocalizationManager.Current.LastFmScrobblingNotConnected
            : string.Format(LocalizationManager.Current.LastFmScrobblingConnected, username);
    }

    /// <summary>Starts or completes the two-step Last.fm authorization flow.</summary>
    /// <param name="sender">The connect button.</param>
    /// <param name="e">The click event data.</param>
    private async void LastFmConnectButton_OnClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            if (_lastFmPendingAuthorization is null)
            {
                var url = _onLastFmBeginAuthorization is null ? null : await _onLastFmBeginAuthorization();
                if (string.IsNullOrEmpty(url))
                {
                    LastFmScrobblingStatusTextBlock.Text = LocalizationManager.Current.LastFmScrobblingConnectFailed;
                    return;
                }

                _lastFmPendingAuthorization = url;
                if (TopLevel.GetTopLevel(this)?.Launcher is { } launcher)
                    await launcher.LaunchUriAsync(new Uri(url));
                LastFmScrobblingStatusTextBlock.Text = LocalizationManager.Current.LastFmScrobblingAuthorizeHint;
                return;
            }

            var username = _onLastFmCompleteAuthorization is null ? null : await _onLastFmCompleteAuthorization();
            _lastFmPendingAuthorization = null;
            if (string.IsNullOrEmpty(username))
            {
                LastFmScrobblingStatusTextBlock.Text = LocalizationManager.Current.LastFmScrobblingConnectFailed;
                return;
            }

            UpdateLastFmScrobblingStatus();
        }
        catch
        {
            LastFmScrobblingStatusTextBlock.Text = LocalizationManager.Current.LastFmScrobblingConnectFailed;
        }
    }

    /// <summary>Clears the Last.fm session.</summary>
    /// <param name="sender">The disconnect button.</param>
    /// <param name="e">The click event data.</param>
    private void LastFmDisconnectButton_OnClick(object? sender, RoutedEventArgs e)
    {
        _lastFmPendingAuthorization = null;
        _onLastFmDisconnect?.Invoke();
        UpdateLastFmScrobblingStatus();
    }

    // ------------------------------------------------------------------
    // Ausgabeprofile
    // ------------------------------------------------------------------

    private void OutputProfileComboBox_OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        _outputProfile = OutputProfileComboBox.SelectedItem as OutputProfile;
        RefreshOutputProfileButtons();
    }

    /// <summary>Creates a new output profile via dialog and selects it immediately.</summary>
    /// <param name="sender">Control that raised the event.</param>
    /// <param name="e">Event data.</param>
    private async void CreateOutputProfileButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new OutputProfileDialog(
            _outputProfiles.Select(static p => p.Name));
        if (await dialog.ShowDialog<bool>(GetHostWindow()) != true || dialog.Result is null)
            return;
        _outputProfiles.Add(dialog.Result);
        RefreshOutputProfileChoices(dialog.Result);
    }

    /// <summary>Opens the selected output profile for editing.</summary>
    /// <param name="sender">Control that raised the event.</param>
    /// <param name="e">Event data.</param>
    private async void ConfigureOutputProfileButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_outputProfile is null)
            return;
        var dialog = new OutputProfileDialog(
            _outputProfiles
                .Where(p => p != _outputProfile)
                .Select(static p => p.Name),
            _outputProfile);
        if (await dialog.ShowDialog<bool>(GetHostWindow()) != true || dialog.Result is null)
            return;
        var index = _outputProfiles.IndexOf(_outputProfile);
        if (index >= 0)
            _outputProfiles[index] = dialog.Result;
        RefreshOutputProfileChoices(dialog.Result);
    }

    /// <summary>Deletes the selected output profile after confirmation.</summary>
    /// <param name="sender">Control that raised the event.</param>
    /// <param name="e">Event data.</param>
    private async void DeleteOutputProfileButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_outputProfile is null)
            return;
        var confirmed = await AppMessageBox.ConfirmAsync(
            string.Format(
                LocalizationManager.Current.OutputProfileDeleteConfirm,
                _outputProfile.Name),
            LocalizationManager.Current.OutputProfileDeleteTitle,
            GetHostWindow());
        if (!confirmed)
            return;
        _outputProfiles.Remove(_outputProfile);
        _outputProfile = null;
        RefreshOutputProfileChoices(null);
    }

    /// <summary>Refreshes the profile dropdown and applies the requested selection.</summary>
    /// <param name="selectedProfile">Profile to select, or <see langword="null"/> for no selection.</param>
    private void RefreshOutputProfileChoices(OutputProfile? selectedProfile)
    {
        OutputProfileComboBox.ItemsSource = null;
        OutputProfileComboBox.ItemsSource = _outputProfiles;
        OutputProfileComboBox.SelectedItem = selectedProfile;
        _outputProfile = selectedProfile;
        RefreshOutputProfileButtons();
    }

    /// <summary>Updates the enabled state of the configure and delete buttons and the summary label.</summary>
    private void RefreshOutputProfileButtons()
    {
        var hasSelection = _outputProfile is not null;
        ConfigureOutputProfileButton.IsEnabled = hasSelection;
        DeleteOutputProfileButton.IsEnabled    = hasSelection;
        OutputProfileSummaryTextBlock.Text     = _outputProfile is null
            ? string.Empty
            : BuildOutputSummary(_outputProfile);
    }

    private static string BuildOutputSummary(OutputProfile profile)
    {
        var backend = profile.Backend switch
        {
            OutputBackend.Asio   => LocalizationManager.Current.SteinbergAsio,
            OutputBackend.CwAsio => LocalizationManager.Current.CwAsio,
            OutputBackend.AirPlay => LocalizationManager.Current.AirPlay,
            OutputBackend.CoreAudio => LocalizationManager.Current.CoreAudio,
            _                    => !OperatingSystem.IsWindows()
                ? profile.SelectedWasapiDeviceId?.StartsWith("alsa:", StringComparison.Ordinal) == true
                    ? LocalizationManager.Current.DirectAlsa
                    : LocalizationManager.Current.OpenAl
                : "WASAPI"
        };
        var device = profile.Backend switch
        {
            OutputBackend.Asio or OutputBackend.CwAsio => profile.SelectedDriverName,
            OutputBackend.AirPlay => profile.SelectedAirPlayDeviceName,
            _ => profile.SelectedWasapiDeviceName
        };
        return string.IsNullOrEmpty(device) ? backend : $"{backend}  ·  {device}";
    }

    /// <summary>Programmatically navigates to a settings section.</summary>
    /// <param name="tag">Tag that identifies the section to select.</param>
    internal void NavigateToSection(string tag)
    {
        var item = NavListBox.Items
            .OfType<ListBoxItem>()
            .FirstOrDefault(i => string.Equals(i.Tag as string, tag, StringComparison.Ordinal));
        if (item is not null)
            NavListBox.SelectedItem = item;
    }

    /// <summary>Scrolls to and focuses the selected settings navigation item.</summary>
    internal void FocusCurrentSection()
    {
        if (NavListBox.SelectedItem is ListBoxItem item)
        {
            NavListBox.ScrollIntoView(item);
            if (item.Focus(NavigationMethod.Tab))
                return;
        }

        NavListBox.Focus(NavigationMethod.Tab);
    }

    /// <summary>Scrolls the content area to make the equalizer profile selector visible.</summary>
    internal void ScrollToEqualizerSection()
    {
        Dispatcher.UIThread.Post(
            () => EqualizerProfileComboBox.BringIntoView(),
            DispatcherPriority.Loaded);
    }

    /// <summary>Imports an Equalizer APO or AutoEQ text profile.</summary>
    /// <param name="sender">Control that raised the event.</param>
    /// <param name="e">Event data.</param>
    private async void ImportEqualizerProfileButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var files = await GetHostWindow().StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = LocalizationManager.Current.EqualizerImportTitle,
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType(LocalizationManager.Current.EqualizerProfileFileType)
                {
                    Patterns = ["*.txt", "*.cfg"]
                }
            ]
        });
        if (files.Count == 0)
            return;

        var path = files[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(path))
            return;
        ImportEqualizerProfileButton.IsEnabled = false;
        EqualizerProfileTextBlock.Text = LocalizationManager.Current.EqualizerImporting;
        try
        {
            if (_equalizerProfile is null)
                return;
            var importedProfile = await Task.Run(() => EqualizerApoParser.ParseFile(path));
            _equalizerProfile.PreampDb = importedProfile.PreampDb;
            _equalizerProfile.Filters = importedProfile.Filters
                .Select(static filter => filter.Clone())
                .ToList();
            EqualizerEnabledCheckBox.IsChecked = true;
            RefreshEqualizerProfileText();
            RebuildEqualizerEditor();
            QueueEqualizerPreview();
        }
        catch
        {
            EqualizerProfileTextBlock.Text = LocalizationManager.Current.EqualizerImportFailed;
        }
        finally
        {
            ImportEqualizerProfileButton.IsEnabled = true;
        }
    }

    /// <summary>Refreshes the imported equalizer profile summary.</summary>
    private void RefreshEqualizerProfileText()
    {
        var hasProfile = _equalizerProfile is not null;
        EqualizerEditorPanel.IsVisible = hasProfile;
        DeleteEqualizerProfileButton.IsVisible = hasProfile;
        EqualizerEnabledCheckBox.IsEnabled = hasProfile;
        EqualizerProfileTextBlock.Text = _equalizerProfile is null
            ? string.Empty
            : string.Format(
                LocalizationManager.Current.EqualizerProfileSummary,
                _equalizerProfile.Name,
                _equalizerProfile.PreampDb,
                _equalizerProfile.Filters.Count);
    }

    /// <summary>Switches the editable and active equalizer profile.</summary>
    /// <param name="sender">Control that raised the event.</param>
    /// <param name="e">Selection-change event data.</param>
    private void EqualizerProfileComboBox_OnSelectionChanged(
        object? sender,
        SelectionChangedEventArgs e)
    {
        _equalizerProfile = EqualizerProfileComboBox.SelectedItem as EqualizerProfile;
        if (_initializing)
            return;
        if (_equalizerProfile is null)
            EqualizerEnabledCheckBox.IsChecked = false;
        RefreshEqualizerProfileText();
        RebuildEqualizerEditor();
        QueueEqualizerPreview();
    }

    /// <summary>Creates and selects a new empty equalizer profile.</summary>
    /// <param name="sender">Control that raised the event.</param>
    /// <param name="e">Event data.</param>
    private async void CreateEqualizerProfileButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var dialog = new EqualizerProfileNameDialog(
            _equalizerProfiles.Select(static profile => profile.Name));
        if (await dialog.ShowDialog<bool>(GetHostWindow()) != true
            || string.IsNullOrWhiteSpace(dialog.ProfileName))
        {
            return;
        }

        var profile = new EqualizerProfile { Name = dialog.ProfileName };
        _equalizerProfiles.Add(profile);
        RefreshEqualizerProfileChoices(profile);
        EqualizerEnabledCheckBox.IsChecked = true;
        QueueEqualizerPreview();
    }

    /// <summary>Deletes the selected equalizer profile after confirmation.</summary>
    /// <param name="sender">Control that raised the event.</param>
    /// <param name="e">Event data.</param>
    private async void DeleteEqualizerProfileButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_equalizerProfile is null)
            return;
        var confirmed = await AppMessageBox.ConfirmAsync(
            string.Format(
                LocalizationManager.Current.EqualizerDeleteConfirm,
                _equalizerProfile.Name),
            LocalizationManager.Current.EqualizerDeleteTitle,
            GetHostWindow());
        if (!confirmed)
            return;

        _equalizerProfiles.Remove(_equalizerProfile);
        _equalizerProfile = null;
        EqualizerEnabledCheckBox.IsChecked = false;
        RefreshEqualizerProfileChoices(null);
        QueueEqualizerPreview();
    }

    /// <summary>Refreshes the profile dropdown and applies the requested selection.</summary>
    /// <param name="selectedProfile">Profile to select, or <see langword="null"/> for no selection.</param>
    private void RefreshEqualizerProfileChoices(EqualizerProfile? selectedProfile)
    {
        EqualizerProfileComboBox.ItemsSource = null;
        EqualizerProfileComboBox.ItemsSource = _equalizerProfiles;
        EqualizerProfileComboBox.SelectedItem = selectedProfile;
        _equalizerProfile = selectedProfile;
        RefreshEqualizerProfileText();
        RebuildEqualizerEditor();
    }

    /// <summary>Rebuilds the dynamic equalizer filter editor from the active profile.</summary>
    private void RebuildEqualizerEditor()
    {
        _rebuildingEqualizerEditor = true;
        try
        {
            EqualizerFiltersPanel.Children.Clear();
            EqualizerPreampNumericUpDown.Value = (decimal)(_equalizerProfile?.PreampDb ?? 0);
            EqualizerPreampNumericUpDown.IsEnabled = _equalizerProfile is not null;
            AddEqualizerFilterButton.IsEnabled =
                (_equalizerProfile?.Filters.Count ?? 0) < MaximumEqualizerFilters;
            EqualizerResponseGraph.SetProfile(_equalizerProfile);
            if (_equalizerProfile is null)
                return;

            for (var index = 0; index < _equalizerProfile.Filters.Count; index++)
                EqualizerFiltersPanel.Children.Add(
                    CreateEqualizerFilterRow(_equalizerProfile.Filters[index], index));
        }
        finally
        {
            _rebuildingEqualizerEditor = false;
        }
    }

    /// <summary>Creates one editable row for a parametric equalizer filter.</summary>
    /// <param name="filter">Filter edited by the row.</param>
    /// <param name="index">Zero-based filter index.</param>
    /// <returns>The configured filter row.</returns>
    private Control CreateEqualizerFilterRow(EqualizerFilter filter, int index)
    {
        var loc = LocalizationManager.Current;
        var row = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("28,*,Auto"),
            RowDefinitions = new RowDefinitions("Auto,Auto"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 0, 0, 12)
        };
        var number = new TextBlock
        {
            Classes = { "equalizerFilterLabel" },
            Text = (index + 1).ToString(CultureInfo.CurrentCulture),
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, 6)
        };
        row.Children.Add(number);

        var typeChoices = CreateEqualizerTypeChoices();
        var typeComboBox = new ComboBox
        {
            ItemsSource = typeChoices,
            SelectedItem = typeChoices.First(choice => choice.Value == filter.Type),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var typeField = CreateEqualizerFilterField(loc.EqualizerFilterType, typeComboBox);
        Grid.SetColumn(typeField, 1);
        row.Children.Add(typeField);

        var frequency = CreateEqualizerNumber(filter.Frequency, 1, 100000, 10, "0");
        var gain = CreateEqualizerNumber(filter.GainDb, -100, 100, 0.5, "0.0");
        gain.IsEnabled = SupportsEqualizerGain(filter.Type);
        var quality = CreateEqualizerNumber(filter.Q, 0.05, 100, 0.05, "0.00");
        var numericFields = new WrapPanel
        {
            ItemWidth = 138,
            Margin = new Thickness(0, 6, 0, 0),
            Children =
            {
                CreateEqualizerFilterField(loc.EqualizerFrequency, frequency, new Thickness(0, 0, 8, 4)),
                CreateEqualizerFilterField(loc.EqualizerGain, gain, new Thickness(0, 0, 8, 4)),
                CreateEqualizerFilterField(loc.EqualizerQ, quality, new Thickness(0, 0, 8, 4))
            }
        };
        Grid.SetRow(numericFields, 1);
        Grid.SetColumnSpan(numericFields, 3);
        row.Children.Add(numericFields);

        var remove = CreateStyledButton("×", 30, 30);
        remove.Classes.Add("setupAction");
        remove.Margin = new Thickness(8, 0, 0, 0);
        remove.VerticalAlignment = VerticalAlignment.Bottom;
        AutomationProperties.SetName(remove, $"{loc.EqualizerRemoveFilter} {number.Text}");
        ToolTip.SetTip(remove, loc.EqualizerRemoveFilter);
        Grid.SetColumn(remove, 2);
        row.Children.Add(remove);

        typeComboBox.SelectionChanged += (_, _) =>
        {
            if (typeComboBox.SelectedItem is not SettingChoice<EqualizerFilterType> choice)
                return;
            filter.Type = choice.Value;
            gain.IsEnabled = SupportsEqualizerGain(filter.Type);
            EqualizerEditorChanged();
        };
        frequency.ValueChanged += (_, args) =>
        {
            if (args.NewValue is decimal value)
            {
                filter.Frequency = (double)value;
                EqualizerEditorChanged();
            }
        };
        gain.ValueChanged += (_, args) =>
        {
            if (args.NewValue is decimal value)
            {
                filter.GainDb = (double)value;
                EqualizerEditorChanged();
            }
        };
        quality.ValueChanged += (_, args) =>
        {
            if (args.NewValue is decimal value)
            {
                filter.Q = (double)value;
                EqualizerEditorChanged();
            }
        };
        remove.Click += (_, _) =>
        {
            if (_equalizerProfile is null)
                return;
            _equalizerProfile.Filters.Remove(filter);
            RebuildEqualizerEditor();
            EqualizerEditorChanged();
        };
        return row;
    }

    /// <summary>Pairs an equalizer input with its visible and accessible label.</summary>
    /// <param name="caption">Localized field label.</param>
    /// <param name="editor">Input control for the field.</param>
    /// <param name="margin">Space around the field.</param>
    /// <returns>The labeled field container.</returns>
    private static StackPanel CreateEqualizerFilterField(
        string caption,
        Control editor,
        Thickness margin = default)
    {
        var label = new TextBlock
        {
            Classes = { "equalizerFilterLabel" },
            Text = caption,
            TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetName(editor, caption);
        AutomationProperties.SetLabeledBy(editor, label);
        return new StackPanel
        {
            Margin = margin,
            Spacing = 2,
            Children = { label, editor }
        };
    }

    /// <summary>Creates a numeric editor used by an equalizer filter row.</summary>
    /// <param name="value">Initial value.</param>
    /// <param name="minimum">Minimum accepted value.</param>
    /// <param name="maximum">Maximum accepted value.</param>
    /// <param name="increment">Spinner increment.</param>
    /// <param name="format">Display format.</param>
    /// <returns>The configured numeric editor.</returns>
    private static NumericUpDown CreateEqualizerNumber(
        double value,
        double minimum,
        double maximum,
        double increment,
        string format) =>
        new()
        {
            Value = (decimal)Math.Clamp(value, minimum, maximum),
            Minimum = (decimal)minimum,
            Maximum = (decimal)maximum,
            Increment = (decimal)increment,
            FormatString = format,
            ClipValueToMinMax = true
        };

    /// <summary>Creates localized choices for all supported parametric filter types.</summary>
    /// <returns>The localized filter-type choices.</returns>
    private static SettingChoice<EqualizerFilterType>[] CreateEqualizerTypeChoices() =>
    [
        new(EqualizerFilterType.Peak, LocalizationManager.Current.EqualizerPeak),
        new(EqualizerFilterType.LowShelf, LocalizationManager.Current.EqualizerLowShelf),
        new(EqualizerFilterType.HighShelf, LocalizationManager.Current.EqualizerHighShelf),
        new(EqualizerFilterType.LowPass, LocalizationManager.Current.EqualizerLowPass),
        new(EqualizerFilterType.HighPass, LocalizationManager.Current.EqualizerHighPass)
    ];

    /// <summary>Returns whether a filter type uses a gain value.</summary>
    /// <param name="type">Filter type to inspect.</param>
    /// <returns><see langword="true"/> for peak and shelf filters; otherwise <see langword="false"/>.</returns>
    private static bool SupportsEqualizerGain(EqualizerFilterType type) =>
        type is EqualizerFilterType.Peak
            or EqualizerFilterType.LowShelf
            or EqualizerFilterType.HighShelf;

    /// <summary>Updates the graph, profile summary, and debounced live preview after an edit.</summary>
    private void EqualizerEditorChanged()
    {
        if (_initializing)
            return;
        RefreshEqualizerProfileText();
        EqualizerResponseGraph.SetProfile(_equalizerProfile);
        QueueEqualizerPreview();
    }

    /// <summary>Updates the profile preamplification from the numeric editor.</summary>
    /// <param name="sender">Control that raised the event.</param>
    /// <param name="e">Value-change event data.</param>
    private void EqualizerPreampNumericUpDown_OnValueChanged(
        object? sender,
        NumericUpDownValueChangedEventArgs e)
    {
        if (_initializing
            || _rebuildingEqualizerEditor
            || _equalizerProfile is null
            || e.NewValue is not decimal value)
            return;
        _equalizerProfile.PreampDb = (double)value;
        EqualizerEditorChanged();
    }

    /// <summary>Adds a new peaking filter to the dynamic equalizer profile.</summary>
    /// <param name="sender">Control that raised the event.</param>
    /// <param name="e">Event data.</param>
    private void AddEqualizerFilterButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_equalizerProfile is null)
            return;
        if (_equalizerProfile.Filters.Count >= MaximumEqualizerFilters)
            return;
        _equalizerProfile.Filters.Add(new EqualizerFilter
        {
            Type = EqualizerFilterType.Peak,
            Frequency = 1000,
            GainDb = 0,
            Q = 0.7071067811865476
        });
        EqualizerEnabledCheckBox.IsChecked = true;
        RebuildEqualizerEditor();
        EqualizerEditorChanged();
    }

    private void EqualizerEnabledCheckBox_OnIsCheckedChanged(object? sender, RoutedEventArgs e)
    {
        if (_initializing)
            return;
        QueueEqualizerPreview();
    }

    private void QueueEqualizerPreview()
    {
        var previewVersion = Interlocked.Increment(ref _equalizerPreviewVersion);
        var enabled = EqualizerEnabled;
        var profile = _equalizerProfile?.Clone();
        _ = Task.Run(async () =>
        {
            await Task.Delay(75);
            if (previewVersion != Volatile.Read(ref _equalizerPreviewVersion))
                return;
            try
            {
                _onEqualizerPreviewChanged?.Invoke(enabled, profile);
            }
            catch (Exception ex)
            {
                CrashLogger.Log(ex, "Equalizer live preview");
            }
        });
    }


    // ------------------------------------------------------------------
    // Bibliothek
    // ------------------------------------------------------------------

    /// <summary>Accepts a picker result and starts its initial scan through the existing row controls.</summary>
    /// <param name="sender">Add-directory button.</param>
    /// <param name="e">Click event.</param>
    private async void AddDirectoryButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is { } topLevel)
            await PickAndAddLibraryDirectoryAsync(topLevel.StorageProvider);
    }

    /// <summary>Opens the shared folder picker and admits its result through the Library settings flow.</summary>
    /// <param name="storageProvider">The owning window's storage provider.</param>
    /// <returns>A task that completes after the selected directory's initial scan finishes.</returns>
    internal async Task PickAndAddLibraryDirectoryAsync(IStorageProvider storageProvider)
    {
        var folders = await storageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizationManager.Current.AddMusicDirectory,
            AllowMultiple = false
        });
        if (folders.Count == 0)
            return;
        var path = folders[0].TryGetLocalPath() ?? string.Empty;
        await AddLibraryDirectoryAsync(path);
    }

    /// <summary>Adds a directory and awaits its initial scan without rebuilding active rows.</summary>
    /// <param name="path">Selected local directory path.</param>
    /// <returns>Whether a new directory was admitted, regardless of scan outcome.</returns>
    internal async Task<bool> AddLibraryDirectoryAsync(string path)
    {
        if (_metadataDeactivated || string.IsNullOrWhiteSpace(path) ||
            _libraryPaths.Contains(path, StringComparer.OrdinalIgnoreCase) || _activeScans.ContainsKey(path))
            return false;
        _libraryPaths.Add(path);
        DirectoriesPanel.Children.Add(BuildDirectoryRow(path, out var startScan));
        _onLibraryPathsChanged?.Invoke(_libraryPaths.ToList());
        await startScan();
        return true;
    }

    private void RebuildDirectoryList()
    {
        DirectoriesPanel.Children.Clear();
        foreach (var path in _libraryPaths)
            DirectoriesPanel.Children.Add(BuildDirectoryRow(path));
    }

    private static async Task RefreshCountAsync(string path, TextBlock countBlock)
    {
        try
        {
            var count = await Task.Run(() =>
            {
                using var db = AudioDatabase.OpenDefault();
                return db.CountByDirectory(path);
            });
            countBlock.Text = LocalizationManager.FormatTrackCount(count);
        }
        catch
        {
            countBlock.Text = string.Empty;
        }
    }

    /// <summary>Builds an existing directory row without starting a scan.</summary>
    /// <param name="path">Configured directory.</param>
    /// <returns>The directory controls.</returns>
    private Control BuildDirectoryRow(string path) => BuildDirectoryRow(path, out _);

    /// <summary>Builds row controls and exposes their existing ordinary scan action.</summary>
    /// <param name="path">Configured directory.</param>
    /// <param name="startScan">Initial scan sharing progress, cancellation and completion handling.</param>
    /// <returns>The directory controls.</returns>
    private Control BuildDirectoryRow(string path, out Func<Task> startScan)
    {
        var outer = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var pathBlock = new TextBlock
        {
            Text = path,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 8, 0)
        };
        ToolTip.SetTip(pathBlock, path);
        Grid.SetColumn(pathBlock, 0);

        var countBlock = new TextBlock
        {
            Text = "…",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x88)),
            FontSize = 11,
            Margin = new Thickness(0, 0, 10, 0)
        };
        ToolTip.SetTip(countBlock, LocalizationManager.Current.TrackCountTooltip);
        Grid.SetColumn(countBlock, 1);

        var scanBtn = CreateStyledButton(LocalizationManager.Current.Scan, 80, 26, new Thickness(0, 0, 4, 0));
        Grid.SetColumn(scanBtn, 2);

        var refreshMetadataBtn = CreateStyledButton(
            LocalizationManager.Current.RefreshAllMetadata,
            150,
            26,
            new Thickness(0, 0, 4, 0));
        ToolTip.SetTip(refreshMetadataBtn, LocalizationManager.Current.RefreshAllMetadataHint);
        Grid.SetColumn(refreshMetadataBtn, 3);

        var removeBtn = CreateStyledButton("×", 26, 26);
        removeBtn.FontSize = 14;
        ToolTip.SetTip(removeBtn, LocalizationManager.Current.RemoveDirectory);
        Grid.SetColumn(removeBtn, 4);

        grid.Children.Add(pathBlock);
        grid.Children.Add(countBlock);
        grid.Children.Add(scanBtn);
        grid.Children.Add(refreshMetadataBtn);
        grid.Children.Add(removeBtn);

        _ = RefreshCountAsync(path, countBlock);

        var statusBlock = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55)),
            FontSize = 11,
            Margin = new Thickness(0, 2, 0, 0),
            IsVisible = false
        };

        async Task RunScanAsync(bool forceMetadataRefresh, Button activeButton, Button otherButton)
        {
            if (_activeScans.ContainsKey(path))
            {
                _activeScans[path].Cancel();
                return;
            }
            if (!Directory.Exists(path))
            {
                statusBlock.IsVisible = true;
                statusBlock.Text = LocalizationManager.Current.FolderNotFound;
                return;
            }
            var cts = new CancellationTokenSource();
            _activeScans[path] = cts;
            UpdateBackupButtonAvailability();
            activeButton.Content = LocalizationManager.Current.Cancel;
            otherButton.IsEnabled = false;
            statusBlock.IsVisible = true;
            statusBlock.Text = LocalizationManager.Current.ScanRunning;
            var progress = new Progress<ScanProgress>(p =>
                statusBlock.Text = $"{p.Current}/{p.Total} – {Path.GetFileName(p.CurrentFile)}");
            try
            {
                var result = forceMetadataRefresh
                    ? await LibraryScanner.RefreshMetadataAsync(
                        path,
                        progress,
                        CalculateMissingReplayGainDuringScan,
                        cts.Token)
                    : await DirectoryScanner(
                        path,
                        progress,
                        CalculateMissingReplayGainDuringScan,
                        cts.Token);
                var failed = result.Failed > 0
                    ? $" · {string.Format(LocalizationManager.Current.ScanFailed, result.Failed)}"
                    : string.Empty;
                statusBlock.Text = string.Format(
                    LocalizationManager.Current.ScanCompleted,
                    result.Total, result.Added, result.Updated, result.Removed, failed);
                if (result.Added > 0 || result.Updated > 0 || result.Removed > 0)
                    LocalLibraryChanged?.Invoke();
            }
            catch (OperationCanceledException)
            {
                statusBlock.Text = LocalizationManager.Current.ScanCanceled;
            }
            catch (Exception ex)
            {
                statusBlock.Text = string.Format(LocalizationManager.Current.ScanFailed, ex.Message);
            }
            finally
            {
                _activeScans.Remove(path);
                cts.Dispose();
                activeButton.Content = forceMetadataRefresh
                    ? LocalizationManager.Current.RefreshAllMetadata
                    : LocalizationManager.Current.Scan;
                otherButton.IsEnabled = true;
                UpdateBackupButtonAvailability();
                _ = RefreshCountAsync(path, countBlock);
            }
        }

        startScan = () => RunScanAsync(forceMetadataRefresh: false, scanBtn, refreshMetadataBtn);

        scanBtn.Click += async (_, _) =>
            await RunScanAsync(forceMetadataRefresh: false, scanBtn, refreshMetadataBtn);
        refreshMetadataBtn.Click += async (_, _) =>
            await RunScanAsync(forceMetadataRefresh: true, refreshMetadataBtn, scanBtn);

        removeBtn.Click += (_, _) =>
        {
            if (_activeScans.TryGetValue(path, out var cts))
            {
                cts.Cancel();
            }
            _libraryPaths.Remove(path);
            DirectoriesPanel.Children.Remove(outer);
            _onLibraryPathsChanged?.Invoke(_libraryPaths.ToList());
        };

        outer.Children.Add(grid);
        outer.Children.Add(statusBlock);
        return outer;
    }

    private async void OptimizeDatabaseButton_OnClick(object? sender, RoutedEventArgs e)
    {
        OptimizeDatabaseButton.IsEnabled = false;
        SetBackupButtonsEnabled(false);
        DatabaseMaintenanceStatusTextBlock.Text = LocalizationManager.Current.DatabaseOptimizing;
        try
        {
            await Task.Run(() =>
            {
                using var db = AudioDatabase.OpenDefault();
                db.Optimize();
            });
            DatabaseMaintenanceStatusTextBlock.Text = LocalizationManager.Current.DatabaseOptimized;
        }
        catch (Exception ex)
        {
            DatabaseMaintenanceStatusTextBlock.Text = string.Format(LocalizationManager.Current.DatabaseOptimizeFailed, ex.Message);
        }
        finally
        {
            OptimizeDatabaseButton.IsEnabled = true;
            UpdateBackupButtonAvailability();
        }
    }

    /// <summary>Deletes every rendered Genre Cloud mosaic from the current user's cache.</summary>
    /// <param name="sender">The clear-cache button.</param>
    /// <param name="e">The routed click event.</param>
    private void ClearGenreCloudCacheButton_OnClick(object? sender, RoutedEventArgs e)
    {
        var cacheDirectory = AppPaths.GetDataPath("genre-cloud-backgrounds");
        if (Directory.Exists(cacheDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(cacheDirectory))
            {
                try { File.Delete(file); }
                catch { /* Cache cleanup is best-effort. */ }
            }
        }

        GenreCloudCacheStatusTextBlock.Text = LocalizationManager.Current.GenreCloudCacheCleared;
    }

    /// <summary>Updates the visible percentage beside the Genre Cloud opacity slider.</summary>
    /// <param name="sender">The opacity slider.</param>
    /// <param name="e">The slider value-change event.</param>
    private void GenreCloudVisibilitySlider_OnValueChanged(
        object? sender,
        RangeBaseValueChangedEventArgs e)
        => UpdateGenreCloudVisibilityText();

    /// <summary>Enables the opacity control only when background rendering is active.</summary>
    /// <param name="sender">The background-mode selector.</param>
    /// <param name="e">The selection-change event.</param>
    private void GenreCloudBackgroundComboBox_OnSelectionChanged(
        object? sender,
        SelectionChangedEventArgs e)
        => UpdateGenreCloudVisibilityEnabled();

    /// <summary>Formats the current Genre Cloud opacity as an integer percentage.</summary>
    private void UpdateGenreCloudVisibilityText()
        => GenreCloudVisibilityValueTextBlock.Text = $"{GenreCloudVisibilitySlider.Value:0}%";

    /// <summary>Synchronizes the opacity controls with the selected background mode.</summary>
    private void UpdateGenreCloudVisibilityEnabled()
    {
        var enabled = SelectedGenreCloudBackground != GenreCloudBackgroundMode.None;
        GenreCloudVisibilitySlider.IsEnabled = enabled;
        GenreCloudVisibilityValueTextBlock.Opacity = enabled ? 1 : 0.45;
    }

    private async void RepairAlbumArtworkButton_OnClick(object? sender, RoutedEventArgs e)
    {
        RepairAlbumArtworkButton.IsEnabled = false;
        SetBackupButtonsEnabled(false);
        DatabaseMaintenanceStatusTextBlock.Text = LocalizationManager.Current.AlbumArtworkRepairing;
        var progress = new Progress<ScanProgress>(p =>
            DatabaseMaintenanceStatusTextBlock.Text =
                $"{LocalizationManager.Current.AlbumArtworkRepairing} {p.Current}/{p.Total} – {Path.GetFileName(p.CurrentFile)}");
        try
        {
            var repaired = await LibraryScanner.RepairMissingAlbumArtworkAsync(progress);
            DatabaseMaintenanceStatusTextBlock.Text =
                string.Format(LocalizationManager.Current.AlbumArtworkRepaired, repaired);
        }
        catch (Exception ex)
        {
            DatabaseMaintenanceStatusTextBlock.Text = string.Format(LocalizationManager.Current.AlbumArtworkRepairFailed, ex.Message);
        }
        finally
        {
            RepairAlbumArtworkButton.IsEnabled = true;
            UpdateBackupButtonAvailability();
        }
    }

    private async void NormalizeArtistsButton_OnClick(object? sender, RoutedEventArgs e)
    {
        NormalizeArtistsButton.IsEnabled = false;
        SetBackupButtonsEnabled(false);
        DatabaseMaintenanceStatusTextBlock.Text = LocalizationManager.Current.ArtistsNormalizing;
        try
        {
            var result = await Task.Run(() =>
            {
                using var db = AudioDatabase.OpenDefault();
                var normalization = db.NormalizeArtists();
                TrackSearchIndex.Rebuild(db.GetAll().ToList());
                return normalization;
            });
            DatabaseMaintenanceStatusTextBlock.Text = string.Format(
                LocalizationManager.Current.ArtistsNormalized,
                result.MergedArtists,
                result.UpdatedTracks);
        }
        catch (Exception ex)
        {
            DatabaseMaintenanceStatusTextBlock.Text = string.Format(
                LocalizationManager.Current.ArtistNormalizationFailed, ex.Message);
        }
        finally
        {
            NormalizeArtistsButton.IsEnabled = true;
            UpdateBackupButtonAvailability();
        }
    }

    private async void DownloadMissingArtworkButton_OnClick(object? sender, RoutedEventArgs e)
    {
        DownloadMissingArtworkButton.IsEnabled = false;
        SetBackupButtonsEnabled(false);
        DatabaseMaintenanceStatusTextBlock.Text = LocalizationManager.Current.MissingArtworkDownloading;
        var progress = new Progress<ScanProgress>(p =>
            DatabaseMaintenanceStatusTextBlock.Text =
                $"{LocalizationManager.Current.MissingArtworkDownloading} {p.Current}/{p.Total}");
        try
        {
            var downloaded = await LibraryScanner.DownloadMissingAlbumArtworkAsync(progress);
            DatabaseMaintenanceStatusTextBlock.Text =
                string.Format(LocalizationManager.Current.MissingArtworkDownloaded, downloaded);
        }
        catch (Exception ex)
        {
            DatabaseMaintenanceStatusTextBlock.Text =
                string.Format(LocalizationManager.Current.MissingArtworkDownloadFailed, ex.Message);
        }
        finally
        {
            DownloadMissingArtworkButton.IsEnabled = true;
            UpdateBackupButtonAvailability();
        }
    }

    /// <summary>Reviews missing-image candidates and persists accepted eligible targets in artist write order.</summary>
    /// <param name="sender">Download or cancellation action source.</param>
    /// <param name="e">Button activation event.</param>
    private async void DownloadMissingArtistImagesButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (_missingArtistImagesCts is not null)
        {
            _missingArtistImagesCts.Cancel();
            return;
        }

        var cancellation = new CancellationTokenSource();
        _missingArtistImagesCts = cancellation;
        DownloadMissingArtistImagesButton.Content = LocalizationManager.Current.Cancel;
        var downloaded = 0;
        var rejected = 0;
        var failed = 0;
        var completedSearchDuration = TimeSpan.Zero;
        var hasFanartTvApiKey = !string.IsNullOrWhiteSpace(SelectedFanartTvApiKey);
        var autoAcceptFanartTv = false;

        try
        {
            MissingArtistImagesStatusTextBlock.Text =
                LocalizationManager.Current.MissingArtistImagesLoadingSources;
            var artists = await Task.Run(() =>
            {
                using var db = AudioDatabase.OpenDefault();
                return db.GetArtistsLite()
                    .Where(artist =>
                        !artist.ImageIsManual &&
                        (string.IsNullOrWhiteSpace(artist.ImagePath) || !File.Exists(artist.ImagePath)))
                    .Select(artist => db.GetArtistById(artist.Id))
                    .OfType<ArtistInfo>()
                    .Select(artist => new MissingArtistImageTarget(
                        artist.Id,
                        artist.Artist,
                        artist.MusicBrainzArtistId,
                        LocalizationManager.Current.LocalSource,
                        null, () => true))
                    .ToList();
            }, cancellation.Token);

            using var serverClient = new OrynivoServerClient();
            foreach (var original in _orynivoServers.ToArray())
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var server = CloneOrynivoServer(original);
                bool IsCurrent() => _orynivoServers.Any(candidate => ReferenceEquals(candidate, original) &&
                    candidate.Id == server.Id && candidate.Name == server.Name &&
                    candidate.BaseUrl == server.BaseUrl && candidate.ApiKey == server.ApiKey &&
                    candidate.ProfileId == server.ProfileId);
                var remoteArtists = await serverClient.GetArtistsAsync(server, cancellation.Token);
                if (!IsCurrent()) continue;
                artists.AddRange(remoteArtists
                    .Where(artist => !artist.HasImage && !artist.ImageIsManual)
                    .Select(artist => new MissingArtistImageTarget(
                        artist.Id, artist.Name, null, server.Name, server, IsCurrent)));
            }

            for (var index = 0; index < artists.Count; index++)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var artist = artists[index];
                var estimatedRemaining = index == 0
                    ? LocalizationManager.Current.RemainingTimeEstimating
                    : string.Format(
                        LocalizationManager.Current.RemainingTimeEstimate,
                        FormatRemainingTime(TimeSpan.FromTicks(
                            completedSearchDuration.Ticks / index * (artists.Count - index))));
                MissingArtistImagesStatusTextBlock.Text = string.Format(
                    LocalizationManager.Current.MissingArtistImageDownloading,
                    index + 1,
                    artists.Count,
                    $"{artist.ArtistName} · {artist.SourceName}",
                    estimatedRemaining);

                var searchStarted = DateTimeOffset.UtcNow;
                byte[]? imageData = null;
                string? mimeType = null;
                var sourceName = string.Empty;
                var isFanartTvResult = false;
                if (hasFanartTvApiKey)
                {
                    try
                    {
                        var fanartResult = await FanartTvArtistImageService.FindBestAsync(
                            artist.ArtistName,
                            artist.MusicBrainzArtistId,
                            SelectedFanartTvApiKey,
                            cancellation.Token);
                        if (fanartResult is not null)
                        {
                            imageData = fanartResult.ImageData;
                            mimeType = fanartResult.MimeType;
                            sourceName = "Fanart.tv";
                            isFanartTvResult = true;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch
                    {
                        failed++;
                    }
                }

                if (imageData is null)
                {
                    try
                    {
                        var wikimediaResult = await ArtistImageSearchService.FindBestAsync(
                            artist.ArtistName,
                            cancellation.Token);
                        if (wikimediaResult is not null)
                        {
                            imageData = wikimediaResult.ImageData;
                            mimeType = wikimediaResult.MimeType;
                            sourceName = "Wikimedia Commons";
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch
                    {
                        failed++;
                    }
                }
                completedSearchDuration += DateTimeOffset.UtcNow - searchStarted;

                if (imageData is null)
                    continue;

                var reviewRemaining = string.Format(
                    LocalizationManager.Current.RemainingTimeEstimate,
                    FormatRemainingTime(TimeSpan.FromTicks(
                        completedSearchDuration.Ticks / (index + 1) * (artists.Count - index - 1))));
                MissingArtistImagesStatusTextBlock.Text = string.Format(
                    LocalizationManager.Current.MissingArtistImageReviewing,
                    index + 1,
                    artists.Count,
                    $"{artist.ArtistName} · {artist.SourceName}",
                    reviewRemaining);
                var accepted = isFanartTvResult && autoAcceptFanartTv;
                if (!accepted)
                {
                    var suggestionDialog = new ArtistImageSuggestionDialog(
                        $"{artist.ArtistName} · {artist.SourceName}",
                        sourceName,
                        MissingArtistImagesStatusTextBlock.Text ?? string.Empty,
                        imageData,
                        hasFanartTvApiKey,
                        autoAcceptFanartTv);
                    accepted = await suggestionDialog.ShowDialog<bool>(GetHostWindow());
                    autoAcceptFanartTv = suggestionDialog.AutoAcceptFanartTv;
                    if (suggestionDialog.WasCancelled)
                    {
                        cancellation.Cancel();
                        cancellation.Token.ThrowIfCancellationRequested();
                    }
                    if (!accepted)
                    {
                        rejected++;
                        continue;
                    }
                }

                var stored = await ArtistImageWriter.StoreAsync(artist.ArtistId, artist.ArtistName,
                    artist.Server, imageData, mimeType, serverClient, cancellation.Token,
                    () => ReferenceEquals(_missingArtistImagesCts, cancellation) && artist.IsSourceCurrent(),
                    () =>
                    {
                        if (artist.Server is not null && artist.IsSourceCurrent())
                            MainWindow.DeleteOrynivoArtistListCache(artist.Server);
                        ArtistImagesChanged?.Invoke();
                    });
                cancellation.Token.ThrowIfCancellationRequested();
                if (stored is null) continue;
                if (stored == false)
                {
                    failed++;
                    continue;
                }
                downloaded++;
            }

            MissingArtistImagesStatusTextBlock.Text = string.Format(
                LocalizationManager.Current.MissingArtistImagesDownloaded,
                downloaded,
                rejected,
                failed);
        }
        catch (OperationCanceledException)
        {
            MissingArtistImagesStatusTextBlock.Text =
                LocalizationManager.Current.MissingArtistImagesDownloadCancelled;
        }
        catch (Exception ex)
        {
            MissingArtistImagesStatusTextBlock.Text = string.Format(
                LocalizationManager.Current.MissingArtistImagesDownloadFailed,
                ex.Message);
        }
        finally
        {
            cancellation.Dispose();
            if (ReferenceEquals(_missingArtistImagesCts, cancellation))
                _missingArtistImagesCts = null;
            DownloadMissingArtistImagesButton.Content =
                LocalizationManager.Current.DownloadMissingArtistImages;
        }
    }

    private static string FormatRemainingTime(TimeSpan remaining)
    {
        if (remaining <= TimeSpan.Zero)
            return "00:00";

        remaining = TimeSpan.FromSeconds(Math.Ceiling(remaining.TotalSeconds));
        return remaining.TotalHours >= 1
            ? remaining.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : remaining.ToString(@"m\:ss", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Runs the optional acoustic descriptor and musical-key analysis for the
    /// complete local library and every configured Orynivo Server. The operation
    /// is cancellable, never modifies source media, and leaves failed sources on
    /// their normal retry cooldown.
    /// </summary>
    /// <param name="sender">The analyze action.</param>
    /// <param name="e">Click details.</param>
    private async void AnalyzeAudioFeaturesButton_OnClick(object? sender, RoutedEventArgs e)
    {
        _audioFeatureAnalysisCts?.Cancel();
        _audioFeatureAnalysisCts?.Dispose();
        var cancellation = new CancellationTokenSource();
        _audioFeatureAnalysisCts = cancellation;
        AnalyzeAudioFeaturesButton.IsEnabled = false;
        var stored = 0;
        var failed = 0;
        AudioFeatureAnalysisStatusTextBlock.Text =
            string.Format(LocalizationManager.Current.AudioFeatureAnalyzing, 0);
        try
        {
            while (true)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                var result = await AudioFeatureMaintenanceService.AnalyzeMissingAsync(
                    AudioDatabase.OpenDefault,
                    maximumTracks: 25,
                    delay: TimeSpan.FromMilliseconds(250),
                    cancellationToken: cancellation.Token);
                stored += result.Stored;
                failed += result.Failed;
                AudioFeatureAnalysisStatusTextBlock.Text =
                    string.Format(LocalizationManager.Current.AudioFeatureAnalyzing, stored);
                if (result.Examined == 0)
                    break;
            }

            var unsupportedServers = new List<string>();
            using var client = new OrynivoServerClient();
            foreach (var server in _orynivoServers)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                AudioFeatureAnalysisStatusTextBlock.Text =
                    $"{string.Format(LocalizationManager.Current.AudioFeatureAnalyzing, stored)} – {server.Name}";
                // The endpoint schedules one bounded batch per request, so repeat
                // until the server declines (busy, unsupported, or finished).
                for (var batch = 0; batch < 500; batch++)
                {
                    if (!await client.TriggerAudioFeatureAnalysisAsync(server, 10, cancellation.Token))
                    {
                        if (batch == 0)
                            unsupportedServers.Add(server.Name);
                        break;
                    }

                    await Task.Delay(750, cancellation.Token);
                }
            }

            AudioFeatureAnalysisStatusTextBlock.Text =
                unsupportedServers.Count == 0
                    ? string.Format(LocalizationManager.Current.AudioFeatureAnalysisDone, stored, failed)
                    : $"{string.Format(LocalizationManager.Current.AudioFeatureAnalysisDone, stored, failed)} " +
                      string.Format(
                          LocalizationManager.Current.AudioFeatureAnalysisUnsupported,
                          string.Join(", ", unsupportedServers));
        }
        catch (OperationCanceledException)
        {
            AudioFeatureAnalysisStatusTextBlock.Text = string.Empty;
        }
        catch (Exception ex)
        {
            AudioFeatureAnalysisStatusTextBlock.Text =
                string.Format(LocalizationManager.Current.AudioFeatureAnalysisFailed, ex.Message);
        }
        finally
        {
            AnalyzeAudioFeaturesButton.IsEnabled = true;
            if (ReferenceEquals(_audioFeatureAnalysisCts, cancellation))
                _audioFeatureAnalysisCts = null;
            cancellation.Dispose();
        }
    }

    private async void CalculateReplayGainButton_OnClick(object? sender, RoutedEventArgs e)
    {
        _replayGainCalculationCts?.Cancel();
        _replayGainCalculationCts?.Dispose();
        var cancellation = new CancellationTokenSource();
        _replayGainCalculationCts = cancellation;
        CalculateReplayGainButton.IsEnabled = false;
        ReplayGainCalculationStatusTextBlock.Text = LocalizationManager.Current.ReplayGainCalculating;
        try
        {
            var progress = new Progress<ScanProgress>(p =>
                ReplayGainCalculationStatusTextBlock.Text =
                    $"{LocalizationManager.Current.ReplayGainCalculating} {p.Current}/{p.Total} – {Path.GetFileName(p.CurrentFile)}");
            var updated = await LibraryScanner.CalculateMissingReplayGainAsync(
                progress,
                cancellation.Token);
            var failedServers = new List<string>();
            using var client = new OrynivoServerClient();
            foreach (var server in _orynivoServers)
            {
                cancellation.Token.ThrowIfCancellationRequested();
                ReplayGainCalculationStatusTextBlock.Text =
                    $"{LocalizationManager.Current.ReplayGainCalculating} – {server.Name}";
                if (!await client.TriggerReplayGainCalculationAsync(server, cancellation.Token))
                {
                    failedServers.Add(server.Name);
                    continue;
                }

                while (true)
                {
                    await Task.Delay(750, cancellation.Token);
                    var status = await client.GetScanStatusAsync(server, cancellation.Token);
                    if (status is null)
                    {
                        failedServers.Add(server.Name);
                        break;
                    }

                    ReplayGainCalculationStatusTextBlock.Text = status.Total > 0
                        ? $"{LocalizationManager.Current.ReplayGainCalculating} – {server.Name}: {status.Current}/{status.Total} – {Path.GetFileName(status.CurrentFile)}"
                        : $"{LocalizationManager.Current.ReplayGainCalculating} – {server.Name}";
                    if (status.IsRunning)
                        continue;
                    if (!string.IsNullOrWhiteSpace(status.Error))
                        failedServers.Add(server.Name);
                    else
                        updated += status.LastResult?.Updated ?? 0;
                    break;
                }
            }

            ReplayGainCalculationStatusTextBlock.Text =
                failedServers.Count == 0
                    ? string.Format(LocalizationManager.Current.ReplayGainCalculated, updated)
                    : $"{string.Format(LocalizationManager.Current.ReplayGainCalculated, updated)} {string.Format(LocalizationManager.Current.ReplayGainCalculationFailed, string.Join(", ", failedServers))}";
        }
        catch (OperationCanceledException)
        {
            ReplayGainCalculationStatusTextBlock.Text = string.Empty;
        }
        catch (Exception ex)
        {
            ReplayGainCalculationStatusTextBlock.Text =
                string.Format(LocalizationManager.Current.ReplayGainCalculationFailed, ex.Message);
        }
        finally
        {
            CalculateReplayGainButton.IsEnabled = true;
            if (ReferenceEquals(_replayGainCalculationCts, cancellation))
                _replayGainCalculationCts = null;
            cancellation.Dispose();
        }
    }

    private async void ExportLibraryButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!CanStartLibraryBackupOperation())
            return;
        var topLevel = TopLevel.GetTopLevel(this)!;
        var file = await topLevel.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = LocalizationManager.Current.ExportLibrary,
            FileTypeChoices = [new FilePickerFileType("ZIP") { Patterns = ["*.zip"] }],
            DefaultExtension = "zip",
            SuggestedFileName = $"Orynivo-library-{DateTime.Now:yyyyMMdd-HHmm}.zip"
        });
        if (file is null)
            return;
        var filePath = file.TryGetLocalPath() ?? string.Empty;
        if (string.IsNullOrEmpty(filePath))
            return;

        SetLibraryOperationControlsEnabled(false);
        LibraryBackupStatusTextBlock.Text = LocalizationManager.Current.LibraryExporting;
        LibraryExportProgressBar.Value = 0;
        LibraryExportProgressBar.IsVisible = true;
        var progress = new Progress<LibraryExportProgress>(value =>
        {
            LibraryExportProgressBar.Value = value.Percentage;
            LibraryBackupStatusTextBlock.Text = string.Format(
                LocalizationManager.Current.LibraryExportProgress,
                value.Percentage, value.CurrentFile ?? string.Empty);
        });
        try
        {
            await LibraryBackupService.ExportAsync(filePath, _libraryPaths, progress);
            LibraryExportProgressBar.Value = 100;
            LibraryBackupStatusTextBlock.Text =
                string.Format(LocalizationManager.Current.LibraryExported, filePath);
        }
        catch (Exception ex)
        {
            LibraryExportProgressBar.IsVisible = false;
            LibraryBackupStatusTextBlock.Text =
                string.Format(LocalizationManager.Current.LibraryExportFailed, ex.Message);
        }
        finally
        {
            SetLibraryOperationControlsEnabled(true);
        }
    }

    private async void ImportLibraryButton_OnClick(object? sender, RoutedEventArgs e)
    {
        if (!CanStartLibraryBackupOperation())
            return;
        var topLevel = TopLevel.GetTopLevel(this)!;
        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = LocalizationManager.Current.ImportLibrary,
            FileTypeFilter = [new FilePickerFileType("ZIP") { Patterns = ["*.zip"] }],
            AllowMultiple = false
        });
        if (files.Count == 0)
            return;
        var filePath = files[0].TryGetLocalPath() ?? string.Empty;
        if (string.IsNullOrEmpty(filePath))
            return;

        var confirmed = await AppMessageBox.ConfirmAsync(
            LocalizationManager.Current.LibraryImportConfirm,
            LocalizationManager.Current.ImportLibrary,
            GetHostWindow());
        if (!confirmed)
            return;

        SetLibraryOperationControlsEnabled(false);
        LibraryBackupStatusTextBlock.Text = LocalizationManager.Current.LibraryImporting;
        LibraryExportProgressBar.Value = 0;
        LibraryExportProgressBar.IsVisible = true;
        var progress = new Progress<LibraryImportProgress>(value =>
        {
            LibraryExportProgressBar.Value = value.Percentage;
            LibraryBackupStatusTextBlock.Text = string.Format(
                LocalizationManager.Current.LibraryImportProgress,
                value.Percentage, value.CurrentFile ?? string.Empty);
        });
        try
        {
            if (GetHostWindow() is MainWindow mainWindow)
                mainWindow.PrepareForLibraryImport();

            var importedPaths = await LibraryBackupService.ImportAsync(filePath, progress);
            LibraryExportProgressBar.Value = 100;
            _libraryPaths.Clear();
            _libraryPaths.AddRange(importedPaths);
            _settings.LibraryPaths = _libraryPaths.ToList();
            _onLibraryPathsChanged?.Invoke(_libraryPaths.ToList());
            RebuildDirectoryList();
            LibraryBackupStatusTextBlock.Text = LocalizationManager.Current.LibraryImported;

            await AppMessageBox.ShowAsync(
                LocalizationManager.Current.LibraryImported,
                LocalizationManager.Current.ImportLibrary,
                GetHostWindow());
            if (AvaloniaApp.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                if (desktop.MainWindow is MainWindow playbackWindow)
                    await playbackWindow.PreparePlaybackShutdownAsync();
                desktop.Shutdown();
            }
        }
        catch (Exception ex)
        {
            LibraryExportProgressBar.IsVisible = false;
            LibraryBackupStatusTextBlock.Text =
                string.Format(LocalizationManager.Current.LibraryImportFailed, ex.Message);
            SetLibraryOperationControlsEnabled(true);
        }
    }

    private bool CanStartLibraryBackupOperation()
    {
        var maintenanceActive =
            !OptimizeDatabaseButton.IsEnabled ||
            !RepairAlbumArtworkButton.IsEnabled ||
            !NormalizeArtistsButton.IsEnabled ||
            !DownloadMissingArtworkButton.IsEnabled;
        if (_activeScans.Count == 0 && !maintenanceActive)
            return true;
        LibraryBackupStatusTextBlock.Text = LocalizationManager.Current.LibraryOperationScanActive;
        return false;
    }

    private void SetBackupButtonsEnabled(bool enabled)
    {
        ExportLibraryButton.IsEnabled = enabled;
        ImportLibraryButton.IsEnabled = enabled;
    }

    private void UpdateBackupButtonAvailability()
    {
        SetBackupButtonsEnabled(
            _activeScans.Count == 0 &&
            OptimizeDatabaseButton.IsEnabled &&
            RepairAlbumArtworkButton.IsEnabled &&
            NormalizeArtistsButton.IsEnabled &&
            DownloadMissingArtworkButton.IsEnabled);
    }

    private void SetLibraryOperationControlsEnabled(bool enabled)
    {
        AddDirectoryButton.IsEnabled = enabled;
        OptimizeDatabaseButton.IsEnabled = enabled;
        RepairAlbumArtworkButton.IsEnabled = enabled;
        NormalizeArtistsButton.IsEnabled = enabled;
        DownloadMissingArtworkButton.IsEnabled = enabled;
        SetBackupButtonsEnabled(enabled);
        DirectoriesPanel.IsEnabled = enabled;
    }

    // ------------------------------------------------------------------
    // Dialog
    // ------------------------------------------------------------------

    private void SaveButton_OnClick(object? sender, RoutedEventArgs e)
    {
        Interlocked.Increment(ref _equalizerPreviewVersion);
        CompletionRequested?.Invoke(this, true);
    }

    /// <summary>Records that the form's values were saved and live previews should be retained.</summary>
    internal void MarkSettingsAccepted() => _settingsAccepted = true;

    private void CancelButton_OnClick(object? sender, RoutedEventArgs e) =>
        CompletionRequested?.Invoke(this, false);

    private static readonly (string ToolName, string PropName)[] McpToolDefs =
    [
        ("get_now_playing",       nameof(McpToolGetNowPlaying)),
        ("get_queue",             nameof(McpToolGetQueue)),
        ("get_current_time",      nameof(McpToolGetCurrentTime)),
        ("play",                  nameof(McpToolPlay)),
        ("pause_resume",          nameof(McpToolPauseResume)),
        ("next_track",            nameof(McpToolNextTrack)),
        ("previous_track",        nameof(McpToolPreviousTrack)),
        ("stop",                  nameof(McpToolStop)),
        ("seek",                  nameof(McpToolSeek)),
        ("set_volume",            nameof(McpToolSetVolume)),
        ("queue_append",          nameof(McpToolQueueAppend)),
        ("queue_play_next",       nameof(McpToolQueuePlayNext)),
        ("search_library",        nameof(McpToolSearchLibrary)),
        ("list_playlists",        nameof(McpToolListPlaylists)),
        ("get_playlist_tracks",   nameof(McpToolGetPlaylistTracks)),
        ("create_playlist",       nameof(McpToolCreatePlaylist)),
        ("create_smart_playlist", nameof(McpToolCreateSmartPlaylist)),
        ("get_play_history",      nameof(McpToolGetPlayHistory)),
        ("clear_queue",           nameof(McpToolClearQueue)),
        ("replace_queue",         nameof(McpToolReplaceQueue)),
        ("search_web",            nameof(McpToolSearchWeb)),
        ("fetch_page",            nameof(McpToolFetchPage)),
        ("fetch_page_as_markdown", nameof(McpToolFetchPageMarkdown)),
        ("set_current_favorite", nameof(McpToolSetCurrentFavorite)),
        ("control_infinite_mix", nameof(McpToolControlInfiniteMix)),
        ("list_output_profiles", nameof(McpToolListOutputProfiles)),
        ("select_output_profile", nameof(McpToolSelectOutputProfile)),
        ("list_equalizer_profiles", nameof(McpToolListEqualizerProfiles)),
        ("configure_equalizer", nameof(McpToolConfigureEqualizer)),
        ("get_current_lyrics", nameof(McpToolGetCurrentLyrics)),
        ("list_orynivo_servers", nameof(McpToolListOrynivoServers)),
        ("scan_orynivo_server", nameof(McpToolScanOrynivoServer)),
        ("get_year_in_review",    nameof(McpToolGetYearInReview)),
        ("get_track_key",         nameof(McpToolGetTrackKey)),
        ("set_tracks_favorite",   nameof(McpToolSetTracksFavorite)),
        ("set_tracks_rating",     nameof(McpToolSetTracksRating)),
        ("create_similar_playlist", nameof(McpToolCreateSimilarPlaylist)),
    ];

    /// <summary>Initialises each tool checkbox from the persisted disabled-tool set.</summary>
    /// <param name="disabled">The set of currently disabled tool names.</param>
    private void InitMcpToolCheckBoxes(HashSet<string> disabled)
    {
        McpToolGetNowPlaying.IsChecked       = !disabled.Contains("get_now_playing");
        McpToolGetQueue.IsChecked            = !disabled.Contains("get_queue");
        McpToolGetCurrentTime.IsChecked      = !disabled.Contains("get_current_time");
        McpToolPlay.IsChecked                = !disabled.Contains("play");
        McpToolPauseResume.IsChecked         = !disabled.Contains("pause_resume");
        McpToolNextTrack.IsChecked           = !disabled.Contains("next_track");
        McpToolPreviousTrack.IsChecked       = !disabled.Contains("previous_track");
        McpToolStop.IsChecked                = !disabled.Contains("stop");
        McpToolSeek.IsChecked                = !disabled.Contains("seek");
        McpToolSetVolume.IsChecked           = !disabled.Contains("set_volume");
        McpToolQueueAppend.IsChecked         = !disabled.Contains("queue_append");
        McpToolQueuePlayNext.IsChecked       = !disabled.Contains("queue_play_next");
        McpToolSearchLibrary.IsChecked       = !disabled.Contains("search_library");
        McpToolListPlaylists.IsChecked       = !disabled.Contains("list_playlists");
        McpToolGetPlaylistTracks.IsChecked   = !disabled.Contains("get_playlist_tracks");
        McpToolCreatePlaylist.IsChecked      = !disabled.Contains("create_playlist");
        McpToolCreateSmartPlaylist.IsChecked = !disabled.Contains("create_smart_playlist");
        McpToolGetPlayHistory.IsChecked      = !disabled.Contains("get_play_history");
        McpToolClearQueue.IsChecked          = !disabled.Contains("clear_queue");
        McpToolReplaceQueue.IsChecked        = !disabled.Contains("replace_queue");
        McpToolSearchWeb.IsChecked           = !disabled.Contains("search_web");
        McpToolFetchPage.IsChecked           = !disabled.Contains("fetch_page");
        McpToolFetchPageMarkdown.IsChecked   = !disabled.Contains("fetch_page_as_markdown");
        McpToolSetCurrentFavorite.IsChecked  = !disabled.Contains("set_current_favorite");
        McpToolControlInfiniteMix.IsChecked  = !disabled.Contains("control_infinite_mix");
        McpToolListOutputProfiles.IsChecked  = !disabled.Contains("list_output_profiles");
        McpToolSelectOutputProfile.IsChecked = !disabled.Contains("select_output_profile");
        McpToolListEqualizerProfiles.IsChecked = !disabled.Contains("list_equalizer_profiles");
        McpToolConfigureEqualizer.IsChecked  = !disabled.Contains("configure_equalizer");
        McpToolGetCurrentLyrics.IsChecked    = !disabled.Contains("get_current_lyrics");
        McpToolListOrynivoServers.IsChecked  = !disabled.Contains("list_orynivo_servers");
        McpToolScanOrynivoServer.IsChecked   = !disabled.Contains("scan_orynivo_server");
        McpToolGetYearInReview.IsChecked     = !disabled.Contains("get_year_in_review");
        McpToolGetTrackKey.IsChecked         = !disabled.Contains("get_track_key");
        McpToolSetTracksFavorite.IsChecked   = !disabled.Contains("set_tracks_favorite");
        McpToolSetTracksRating.IsChecked     = !disabled.Contains("set_tracks_rating");
        McpToolCreateSimilarPlaylist.IsChecked = !disabled.Contains("create_similar_playlist");
    }

    /// <summary>Reads the checkbox states and returns the set of tool names that are disabled.</summary>
    /// <returns>A <see cref="HashSet{T}"/> of disabled MCP tool names.</returns>
    private HashSet<string> ReadDisabledMcpTools()
    {
        var disabled = new HashSet<string>();
        if (McpToolGetNowPlaying.IsChecked       != true) disabled.Add("get_now_playing");
        if (McpToolGetQueue.IsChecked            != true) disabled.Add("get_queue");
        if (McpToolGetCurrentTime.IsChecked      != true) disabled.Add("get_current_time");
        if (McpToolPlay.IsChecked                != true) disabled.Add("play");
        if (McpToolPauseResume.IsChecked         != true) disabled.Add("pause_resume");
        if (McpToolNextTrack.IsChecked           != true) disabled.Add("next_track");
        if (McpToolPreviousTrack.IsChecked       != true) disabled.Add("previous_track");
        if (McpToolStop.IsChecked                != true) disabled.Add("stop");
        if (McpToolSeek.IsChecked                != true) disabled.Add("seek");
        if (McpToolSetVolume.IsChecked           != true) disabled.Add("set_volume");
        if (McpToolQueueAppend.IsChecked         != true) disabled.Add("queue_append");
        if (McpToolQueuePlayNext.IsChecked       != true) disabled.Add("queue_play_next");
        if (McpToolSearchLibrary.IsChecked       != true) disabled.Add("search_library");
        if (McpToolListPlaylists.IsChecked       != true) disabled.Add("list_playlists");
        if (McpToolGetPlaylistTracks.IsChecked   != true) disabled.Add("get_playlist_tracks");
        if (McpToolCreatePlaylist.IsChecked      != true) disabled.Add("create_playlist");
        if (McpToolCreateSmartPlaylist.IsChecked != true) disabled.Add("create_smart_playlist");
        if (McpToolGetPlayHistory.IsChecked      != true) disabled.Add("get_play_history");
        if (McpToolClearQueue.IsChecked          != true) disabled.Add("clear_queue");
        if (McpToolReplaceQueue.IsChecked        != true) disabled.Add("replace_queue");
        if (McpToolSearchWeb.IsChecked           != true) disabled.Add("search_web");
        if (McpToolFetchPage.IsChecked           != true) disabled.Add("fetch_page");
        if (McpToolFetchPageMarkdown.IsChecked   != true) disabled.Add("fetch_page_as_markdown");
        if (McpToolSetCurrentFavorite.IsChecked  != true) disabled.Add("set_current_favorite");
        if (McpToolControlInfiniteMix.IsChecked  != true) disabled.Add("control_infinite_mix");
        if (McpToolListOutputProfiles.IsChecked  != true) disabled.Add("list_output_profiles");
        if (McpToolSelectOutputProfile.IsChecked != true) disabled.Add("select_output_profile");
        if (McpToolListEqualizerProfiles.IsChecked != true) disabled.Add("list_equalizer_profiles");
        if (McpToolConfigureEqualizer.IsChecked  != true) disabled.Add("configure_equalizer");
        if (McpToolGetCurrentLyrics.IsChecked    != true) disabled.Add("get_current_lyrics");
        if (McpToolListOrynivoServers.IsChecked  != true) disabled.Add("list_orynivo_servers");
        if (McpToolScanOrynivoServer.IsChecked   != true) disabled.Add("scan_orynivo_server");
        if (McpToolGetYearInReview.IsChecked     != true) disabled.Add("get_year_in_review");
        if (McpToolGetTrackKey.IsChecked         != true) disabled.Add("get_track_key");
        if (McpToolSetTracksFavorite.IsChecked   != true) disabled.Add("set_tracks_favorite");
        if (McpToolSetTracksRating.IsChecked     != true) disabled.Add("set_tracks_rating");
        if (McpToolCreateSimilarPlaylist.IsChecked != true) disabled.Add("create_similar_playlist");
        return disabled;
    }
}

/// <summary>
/// One metadata-review finding shown in the Settings analysis grid. It lives outside
/// the view so XAML can name it in an <c>x:DataType</c> directive, which compiled
/// bindings require (a nested private type cannot be referenced from XAML).
/// </summary>
/// <param name="Source">Display name of the library source.</param>
/// <param name="Folder">Physical folder the finding belongs to.</param>
/// <param name="SeverityValue">Severity used for sorting.</param>
/// <param name="Severity">Localized severity label.</param>
/// <param name="Issues">Localized list of detected issues.</param>
/// <param name="TrackCount">Number of tracks in the folder.</param>
/// <param name="FindingCodes">Stable finding codes used by the filters.</param>
/// <param name="Candidate">Album candidate offered for the folder, when available.</param>
internal sealed record MetadataProblemRow(
    string Source,
    string Folder,
    LibraryDoctorSeverity SeverityValue,
    string Severity,
    string Issues,
    int TrackCount,
    IReadOnlySet<string> FindingCodes,
    MetadataFolderCandidate? Candidate);
