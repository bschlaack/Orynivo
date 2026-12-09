namespace Orynivo.Localization;

/// <summary>
/// Holds all localised UI strings for a single language.
/// One instance per language is created in <see cref="LocalizationManager"/>.
/// </summary>
public sealed record LocalizedStrings(
    string LocalLibrary,
    string Artists,
    string Albums,
    string Tracks,
    string FolderStructure,
    string Search,
    string Playlists,
    string About,
    string Settings,
    string Filter,
    string Favorites,
    string AudioTypes,
    string Bitrate,
    string NoDeviceSelected,
    string Appearance,
    string ColorScheme,
    string Language,
    string Playback,
    string OutputDevice,
    string Library,
    string Directories,
    string AddDirectory,
    string DatabaseMaintenance,
    string OptimizeDatabase,
    string RepairAlbumArtwork,
    string DownloadMissingArtwork,
    string DownloadMissingArtworkHint,
    string CoverNotFound,
    string SearchCover,
    string CoverSearchTitle,
    string CoverSearchRunning,
    string CoverSearchNoResults,
    string CoverSearchQuery,
    string CoverSearchArtistQuery,
    string SearchAgain,
    string UseSelectedCover,
    string DeleteCover,
    string ReassignCover,
    string Author,
    string Licenses,
    string Save,
    string Cancel,
    string Table,
    string Artwork,
    string Unknown,
    string AlbumArtist,
    string Year,
    string Title,
    string Artist,
    string Album,
    string Genre,
    string Duration,
    string Format,
    string SearchTermNotFoundInTracks,
    string SearchTermNotFoundInAlbums,
    string SearchTermNotFoundInArtists,
    string CountEntries,
    string CountTracks,
    string SelectTrackFirst,
    string PlaybackStopped,
    string PlaybackFinished,
    string SelectAsioDevice,
    string SelectWasapiDevice,
    string NotImplemented,
    string SettingsSaved,
    string DeviceInfoFailed,
    string NoWasapiDevices,
    string NoAsioDrivers,
    string SelectAndSave,
    string ScanRunning,
    string FolderNotFound,
    string ScanCanceled,
    string DatabaseOptimizing,
    string DatabaseOptimized,
    string DatabaseOptimizeFailed,
    string AlbumArtworkRepairing,
    string AlbumArtworkRepaired,
    string AlbumArtworkRepairFailed,
    string MissingArtworkDownloading,
    string MissingArtworkDownloaded,
    string MissingArtworkDownloadFailed,
    string AddToPlaylist,
    string NewPlaylist,
    string NewPlaylistDialogTitle,
    string NewPlaylistNameLabel,
    string CreatePlaylist,
    string TrackAddedToPlaylist,
    string TracksAddedToPlaylist,
    string DeletePlaylist,
    string RemoveFromPlaylist,
    string PlaylistDeleted,
    string TrackRemovedFromPlaylist,
    string SaveSmartPlaylist,
    string SmartPlaylistSaved,
    string SaveSmartPlaylistDisabledTooltip,
    string LibraryBackup,
    string LibraryBackupHint,
    string ExportLibrary,
    string ImportLibrary,
    string LibraryExporting,
    string LibraryExported,
    string LibraryExportFailed,
    string LibraryImportConfirm,
    string LibraryImporting,
    string LibraryImported,
    string LibraryImportFailed,
    string LibraryOperationScanActive,
    string LibraryArchiveFilter,
    string LibraryExportProgress,
    string LibraryImportProgress,
    string Lyrics,
    string ShowLyrics,
    string RefreshLyrics,
    string CloseLyrics,
    string LyricsLoading,
    string LyricsDownloading,
    string LyricsUnavailable,
    string LyricsNotFound,
    string LyricsDownloadFailed,
    string ArtistInfo,
    string ShowArtistInfo,
    string RefreshArtistInfo,
    string CloseArtistInfo,
    string ArtistInfoLoading,
    string ArtistInfoDownloading,
    string ArtistInfoNotFound,
    string ArtistInfoDownloadFailed,
    string ArtistInfoNoImage,
    string ArtistInfoImageMissing,
    string ArtistInfoImageLoadError,
    string ArtistInfoSource,
    string ArtistInfoSourceLastFm,
    string ArtistInfoSourceSetting,
    string LastFmApiKey,
    string LastFmCredentialsHint,
    string FanartTvApiKey,
    string FanartTvApiKeyHint,
    string DownloadMissingArtistImages,
    string DownloadMissingArtistImagesHint,
    string MissingArtistImageDownloading,
    string MissingArtistImagesDownloaded,
    string MissingArtistImagesDownloadFailed,
    string MissingArtistImagesDownloadCancelled,
    string MissingArtistImageReviewing,
    string MissingArtistImagesLoadingSources,
    string RemainingTimeEstimating,
    string RemainingTimeEstimate,
    string ArtistImageSuggestionTitle,
    string ArtistImageSuggestionSource,
    string ArtistImageSuggestionHint,
    string AcceptArtistImage,
    string RejectArtistImage,
    string ShowAllAlbumTracks,
    string CrashTitle,
    string CrashMessage,
    string CrashMessageWithoutLog)
{
    /// <summary>Gets the title of the complete track-information dialog.</summary>
    public string TrackInfo { get; init; } = "";
    /// <summary>Gets the context-menu label for opening complete track information.</summary>
    public string ShowTrackInfo { get; init; } = "";
    /// <summary>Gets the label for the physical source path in track information.</summary>
    public string PhysicalPath { get; init; } = "";

    /// <summary>Gets the action label for releasing the currently held exclusive output device.</summary>
    public string ReleaseOutputDevice { get; init; } = "";
    /// <summary>Gets the action label for reacquiring the output device and resuming playback.</summary>
    public string ReacquireOutputDevice { get; init; } = "";
    /// <summary>Gets the status text shown when no output device is currently held.</summary>
    public string OutputDeviceReleased { get; init; } = "";
    /// <summary>Gets the application-version label shown in the About window.</summary>
    public string VersionLabel { get; init; } = "";
    /// <summary>Gets the label for checking GitHub Releases for an update.</summary>
    public string CheckForUpdates { get; init; } = "";
    /// <summary>Gets the Settings section label for application updates.</summary>
    public string Updates { get; init; } = "";
    /// <summary>Gets the option label for checking for signed updates during startup.</summary>
    public string CheckForUpdatesOnStartup { get; init; } = "";
    /// <summary>Gets the Settings heading for main-window startup behavior.</summary>
    public string WindowBehavior { get; init; } = "";
    /// <summary>Gets the option label for starting the main window maximized.</summary>
    public string StartMaximized { get; init; } = "";
    /// <summary>Gets the status shown while checking for an update.</summary>
    public string CheckingForUpdates { get; init; } = "";
    /// <summary>Gets the status shown when a newer version is available.</summary>
    public string UpdateAvailable { get; init; } = "";
    /// <summary>Gets the status shown when the current version is up to date.</summary>
    public string UpToDate { get; init; } = "";
    /// <summary>Gets the status shown when verified updates are not configured.</summary>
    public string UpdateUnavailable { get; init; } = "";
    /// <summary>Gets the label for downloading and installing an update.</summary>
    public string DownloadAndInstall { get; init; } = "";
    /// <summary>Gets the status shown while downloading an update.</summary>
    public string DownloadingUpdate { get; init; } = "";
    /// <summary>Gets the status shown while the platform package installer is running.</summary>
    public string InstallingUpdate { get; init; } = "";
    /// <summary>Gets the generic update failure message.</summary>
    public string UpdateFailed { get; init; } = "";
    /// <summary>Gets the action label for updating a configured Orynivo Server.</summary>
    public string UpdateServer { get; init; } = "";
    /// <summary>Gets the server-update transfer status.</summary>
    public string UpdatingServer { get; init; } = "";
    /// <summary>Gets the server-update queued status.</summary>
    public string ServerUpdateQueued { get; init; } = "";
    /// <summary>Gets the message for disabled or unsupported server updates.</summary>
    public string ServerUpdateUnavailable { get; init; } = "";
    /// <summary>Gets the generic server-update failure message.</summary>
    public string ServerUpdateFailed { get; init; } = "";
    /// <summary>Gets the server-update rejection message containing an HTTP status code.</summary>
    public string ServerUpdateRejected { get; init; } = "";
    /// <summary>Gets the progress text used while updating a named Orynivo Server.</summary>
    public string UpdatingNamedServer { get; init; } = "";
    /// <summary>Gets the platform-neutral confirmation shown when server updates fail before a desktop update.</summary>
    public string ServerUpdatesFailedContinue { get; init; } = "";
    public string OutputType { get; init; } = "";
    /// <summary>Gets the label for the local media node inside the library sidebar section.</summary>
    public string LocalMedia { get; init; } = "";
    public string AsioOutputDevice { get; init; } = "";
    public string CwAsioOutputDevice { get; init; } = "";
    public string SteinbergAsio { get; init; } = "";
    public string CwAsio { get; init; } = "";
    public string WasapiOutputDevice { get; init; } = "";
    /// <summary>Gets the AirPlay output backend label.</summary>
    public string AirPlay { get; init; } = "";
    /// <summary>Gets the AirPlay receiver field label.</summary>
    public string AirPlayOutputDevice { get; init; } = "";
    /// <summary>Gets the message shown when no AirPlay receivers were discovered.</summary>
    public string NoAirPlayDevices { get; init; } = "";
    /// <summary>Gets the message shown when no compatible RAOP sender helper is installed.</summary>
    public string AirPlaySenderMissing { get; init; } = "";
    /// <summary>Gets the message shown when an AirPlay profile has no receiver selected.</summary>
    public string SelectAirPlayDevice { get; init; } = "";
    /// <summary>Gets the localized CoreAudio text.</summary>
    public string CoreAudio { get; init; } = "";
    /// <summary>Gets the localized CoreAudioOutputDevice text.</summary>
    public string CoreAudioOutputDevice { get; init; } = "";
    /// <summary>Gets the localized CoreAudioMatchRate text.</summary>
    public string CoreAudioMatchRate { get; init; } = "";
    /// <summary>Gets the localized CoreAudioExclusive text.</summary>
    public string CoreAudioExclusive { get; init; } = "";
    /// <summary>Gets the localized CoreAudioRestoreRate text.</summary>
    public string CoreAudioRestoreRate { get; init; } = "";
    /// <summary>Gets the localized CoreAudioBypass text.</summary>
    public string CoreAudioBypass { get; init; } = "";
    /// <summary>Gets the localized CoreAudioOptionsHint text.</summary>
    public string CoreAudioOptionsHint { get; init; } = "";
    /// <summary>Gets the localized CoreAudioFailed text.</summary>
    public string CoreAudioFailed { get; init; } = "";
    /// <summary>Gets the localized CoreAudioNoDevices text.</summary>
    public string CoreAudioNoDevices { get; init; } = "";
    /// <summary>Gets the localized CoreAudioEndpointSummary text.</summary>
    public string CoreAudioEndpointSummary { get; init; } = "";
    /// <summary>Gets the OpenAL backend label.</summary>
    public string OpenAl { get; init; } = "";
    /// <summary>Gets the OpenAL output-device field label.</summary>
    public string OpenAlOutputDevice { get; init; } = "";
    /// <summary>Gets the direct ALSA backend label.</summary>
    public string DirectAlsa { get; init; } = "";
    /// <summary>Gets the direct ALSA output-device field label.</summary>
    public string AlsaOutputDevice { get; init; } = "";
    /// <summary>Gets the display name of the system-default Linux audio device.</summary>
    public string LinuxDefaultAudioDevice { get; init; } = "";
    /// <summary>Gets the message shown when OpenAL initialization fails.</summary>
    public string OpenAlInitializationFailed { get; init; } = "";
    /// <summary>Gets the formatted message shown when exact-rate ALSA output cannot be opened.</summary>
    public string AlsaExactOpenFailed { get; init; } = "";
    /// <summary>Gets the formatted guidance shown when another process owns a direct ALSA device.</summary>
    public string AlsaDeviceBusy { get; init; } = "";
    /// <summary>Gets the message shown when ALSA cannot resume after seeking.</summary>
    public string AlsaPrepareFailed { get; init; } = "";
    public string DeviceInfo { get; init; } = "";
    public string DatabaseOptimizeHint { get; init; } = "";
    /// <summary>Gets the Genre Cloud background-cache section heading.</summary>
    public string GenreCloudCache { get; init; } = "";
    /// <summary>Gets the explanation for the Genre Cloud background cache.</summary>
    public string GenreCloudCacheHint { get; init; } = "";
    /// <summary>Gets the confirmation shown after the Genre Cloud background cache was cleared.</summary>
    public string GenreCloudCacheCleared { get; init; } = "";
    /// <summary>Gets the Genre Cloud background setting label.</summary>
    public string GenreCloudBackground { get; init; } = "";
    /// <summary>Gets the Genre Cloud background setting explanation.</summary>
    public string GenreCloudBackgroundHint { get; init; } = "";
    /// <summary>Gets the option that disables Genre Cloud backgrounds.</summary>
    public string GenreCloudBackgroundNone { get; init; } = "";
    /// <summary>Gets the option that uses album covers behind the Genre Cloud.</summary>
    public string GenreCloudBackgroundAlbums { get; init; } = "";
    /// <summary>Gets the option that uses artist images behind the Genre Cloud.</summary>
    public string GenreCloudBackgroundArtists { get; init; } = "";
    /// <summary>Gets the label for the Genre Cloud tile-opacity slider.</summary>
    public string GenreCloudVisibility { get; init; } = "";
    /// <summary>Gets the button label for clearing rendered Genre Cloud backgrounds.</summary>
    public string ClearGenreCloudCache { get; init; } = "";
    /// <summary>Gets the normal-case Appearance navigation item label.</summary>
    public string AppearanceNavItem { get; init; } = "";
    /// <summary>Gets the normal-case artist information navigation item label.</summary>
    public string ArtistInfoNavItem { get; init; } = "";
    public string NormalizeArtists { get; init; } = "";
    public string NormalizeArtistsHint { get; init; } = "";
    public string ArtistsNormalizing { get; init; } = "";
    public string ArtistsNormalized { get; init; } = "";
    public string ArtistNormalizationFailed { get; init; } = "";
    public string AsioBridgeMissing { get; init; } = "";
    public string KernelStreamingUnavailable { get; init; } = "";
    public string AddMusicDirectory { get; init; } = "";
    public string TrackCountTooltip { get; init; } = "";
    public string Scan { get; init; } = "";
    /// <summary>Gets the command label for re-reading metadata from every file.</summary>
    public string RefreshAllMetadata { get; init; } = "";
    /// <summary>Gets the warning that a complete metadata refresh is slower than a normal scan.</summary>
    public string RefreshAllMetadataHint { get; init; } = "";
    public string RemoveDirectory { get; init; } = "";
    public string ScanCompleted { get; init; } = "";
    public string ScanFailed { get; init; } = "";
    public string StartupPreparingLibrary { get; init; } = "";
    /// <summary>Gets the startup status shown while the search index is checked.</summary>
    public string StartupCheckingSearchIndex { get; init; } = "";
    /// <summary>Gets the status shown while the search index is rebuilt in the background.</summary>
    public string SearchIndexRebuilding { get; init; } = "";
    /// <summary>Gets the status shown after the search index was rebuilt.</summary>
    public string SearchIndexReady { get; init; } = "";
    /// <summary>Gets the status shown when rebuilding the search index failed.</summary>
    public string SearchIndexFailed { get; init; } = "";
    public string Back { get; init; } = "";
    public string MarkAsFavorite { get; init; } = "";
    /// <summary>Gets the context-menu action for opening the current album.</summary>
    public string OpenAlbum { get; init; } = "";
    /// <summary>Gets the context-menu action for opening the current artist.</summary>
    public string OpenArtist { get; init; } = "";
    /// <summary>Gets the context-menu action for toggling the current favorite state.</summary>
    public string ToggleFavorite { get; init; } = "";
    public string PlaybackThrough { get; init; } = "";
    public string PlaybackThroughWithDsdConversion { get; init; } = "";
    public string NativeDsdOutput { get; init; } = "";
    public string DsdToPcmOutput { get; init; } = "";
    /// <summary>Gets the short transport label for bit-perfect DoP output.</summary>
    public string DopOutput { get; init; } = "";
    /// <summary>Gets the message shown when DoP is selected without direct ALSA output.</summary>
    public string DopRequiresDirectAlsa { get; init; } = "";
    /// <summary>Gets the ReplayGain settings label.</summary>
    public string ReplayGain { get; init; } = "";
    /// <summary>Gets the explanatory ReplayGain settings text.</summary>
    public string ReplayGainHint { get; init; } = "";
    /// <summary>Gets the disabled ReplayGain mode label.</summary>
    public string ReplayGainOff { get; init; } = "";
    /// <summary>Gets the track ReplayGain mode label.</summary>
    public string ReplayGainTrack { get; init; } = "";
    /// <summary>Gets the album ReplayGain mode label.</summary>
    public string ReplayGainAlbum { get; init; } = "";
    /// <summary>Gets the option label for calculating missing ReplayGain values during library scans.</summary>
    public string CalculateReplayGainDuringScan { get; init; } = "";
    /// <summary>Gets the button label for calculating missing ReplayGain metadata.</summary>
    public string CalculateReplayGain { get; init; } = "";
    /// <summary>Gets the status text shown while missing ReplayGain metadata is calculated.</summary>
    public string ReplayGainCalculating { get; init; } = "";
    /// <summary>Gets the completion text for missing ReplayGain calculation.</summary>
    public string ReplayGainCalculated { get; init; } = "";
    /// <summary>Gets the failure text for missing ReplayGain calculation.</summary>
    public string ReplayGainCalculationFailed { get; init; } = "";
    /// <summary>Gets the settings label for non-gapless queue fade transitions.</summary>
    public string NonGaplessCrossfade { get; init; } = "";
    /// <summary>Gets the explanatory text for non-gapless queue fade transitions.</summary>
    public string NonGaplessCrossfadeHint { get; init; } = "";
    /// <summary>Gets the short transport badge text shown while ReplayGain is active.</summary>
    public string ReplayGainBadge { get; init; } = "";
    /// <summary>Gets the DSD playback settings heading.</summary>
    public string DsdPlayback { get; init; } = "";
    /// <summary>Gets the option label for forcing DSD sources through PCM conversion.</summary>
    public string AlwaysConvertDsdToPcm { get; init; } = "";
    /// <summary>Gets the explanatory text for forced DSD-to-PCM conversion.</summary>
    public string AlwaysConvertDsdToPcmHint { get; init; } = "";
    /// <summary>Gets the option label for bit-perfect DSD over PCM transport.</summary>
    public string DsdOverPcm { get; init; } = "";
    /// <summary>Gets the explanatory text for bit-perfect DSD over PCM transport.</summary>
    public string DsdOverPcmHint { get; init; } = "";
    /// <summary>Gets the option label for applying an additional PCM output boost.</summary>
    public string PcmOutputBoost { get; init; } = "";
    /// <summary>Gets the explanatory text for the additional PCM output boost.</summary>
    public string PcmOutputBoostHint { get; init; } = "";
    /// <summary>Gets the output-device loading status message.</summary>
    public string OutputDevicesLoading { get; init; } = "";
    /// <summary>Gets the parametric equalizer settings label.</summary>
    public string Equalizer { get; init; } = "";
    /// <summary>Gets the label for opening the equalizer settings.</summary>
    public string EqualizerSettings { get; init; } = "";
    /// <summary>Gets the label for opening the audio output settings.</summary>
    public string AudioOutputSettings { get; init; } = "";
    /// <summary>Gets the explanatory equalizer settings text.</summary>
    public string EqualizerHint { get; init; } = "";
    /// <summary>Gets the equalizer enable checkbox label.</summary>
    public string EqualizerEnabled { get; init; } = "";
    /// <summary>Gets the Equalizer APO or AutoEQ import button label.</summary>
    public string EqualizerImport { get; init; } = "";
    /// <summary>Gets the equalizer import activity message.</summary>
    public string EqualizerImporting { get; init; } = "";
    /// <summary>Gets the equalizer profile file-picker title.</summary>
    public string EqualizerImportTitle { get; init; } = "";
    /// <summary>Gets the text displayed when no equalizer profile is loaded.</summary>
    public string EqualizerNoProfile { get; init; } = "";
    /// <summary>Gets the imported equalizer profile summary format.</summary>
    public string EqualizerProfileSummary { get; init; } = "";
    /// <summary>Gets the equalizer import failure format.</summary>
    public string EqualizerImportFailed { get; init; } = "";
    /// <summary>Gets the Equalizer APO or AutoEQ profile file-type label.</summary>
    public string EqualizerProfileFileType { get; init; } = "";
    /// <summary>Gets the equalizer preamplification label.</summary>
    public string EqualizerPreamp { get; init; } = "";
    /// <summary>Gets the equalizer filter-type label.</summary>
    public string EqualizerFilterType { get; init; } = "";
    /// <summary>Gets the equalizer frequency label.</summary>
    public string EqualizerFrequency { get; init; } = "";
    /// <summary>Gets the equalizer gain label.</summary>
    public string EqualizerGain { get; init; } = "";
    /// <summary>Gets the equalizer quality-factor label.</summary>
    public string EqualizerQ { get; init; } = "";
    /// <summary>Gets the label for adding an equalizer filter.</summary>
    public string EqualizerAddFilter { get; init; } = "";
    /// <summary>Gets the tooltip for removing an equalizer filter.</summary>
    public string EqualizerRemoveFilter { get; init; } = "";
    /// <summary>Gets the peaking equalizer filter name.</summary>
    public string EqualizerPeak { get; init; } = "";
    /// <summary>Gets the low-shelf equalizer filter name.</summary>
    public string EqualizerLowShelf { get; init; } = "";
    /// <summary>Gets the high-shelf equalizer filter name.</summary>
    public string EqualizerHighShelf { get; init; } = "";
    /// <summary>Gets the low-pass equalizer filter name.</summary>
    public string EqualizerLowPass { get; init; } = "";
    /// <summary>Gets the high-pass equalizer filter name.</summary>
    public string EqualizerHighPass { get; init; } = "";
    /// <summary>Gets the label for creating an equalizer profile.</summary>
    public string EqualizerCreate { get; init; } = "";
    /// <summary>Gets the equalizer profile creation dialog title.</summary>
    public string EqualizerCreateTitle { get; init; } = "";
    /// <summary>Gets the equalizer profile name label.</summary>
    public string EqualizerName { get; init; } = "";
    /// <summary>Gets the duplicate equalizer profile name validation message.</summary>
    public string EqualizerNameExists { get; init; } = "";
    /// <summary>Gets the output profiles section label.</summary>
    public string OutputProfile { get; init; } = "";
    /// <summary>Gets the label for creating a new output profile.</summary>
    public string OutputProfileCreate { get; init; } = "";
    /// <summary>Gets the label for opening an output profile for editing.</summary>
    public string OutputProfileConfigure { get; init; } = "";
    /// <summary>Gets the label for deleting the selected output profile.</summary>
    public string OutputProfileDelete { get; init; } = "";
    /// <summary>Gets the dialog title for creating a new output profile.</summary>
    public string OutputProfileCreateTitle { get; init; } = "";
    /// <summary>Gets the dialog title for configuring an existing output profile.</summary>
    public string OutputProfileConfigureTitle { get; init; } = "";
    /// <summary>Gets the name-field label in the output profile dialog.</summary>
    public string OutputProfileName { get; init; } = "";
    /// <summary>Gets the duplicate-name validation message in the output profile dialog.</summary>
    public string OutputProfileNameExists { get; init; } = "";
    /// <summary>Gets the output profile deletion confirmation dialog title.</summary>
    public string OutputProfileDeleteTitle { get; init; } = "";
    /// <summary>Gets the output profile deletion confirmation format string (parameter: profile name).</summary>
    public string OutputProfileDeleteConfirm { get; init; } = "";
    /// <summary>Gets the user-profile settings section label.</summary>
    public string UserProfiles { get; init; } = "";
    /// <summary>Gets the active-profile label.</summary>
    public string UserProfileActive { get; init; } = "";
    /// <summary>Gets the profile-create action label.</summary>
    public string UserProfileCreate { get; init; } = "";
    /// <summary>Gets the profile-rename action label.</summary>
    public string UserProfileRename { get; init; } = "";
    /// <summary>Gets the profile-delete action label.</summary>
    public string UserProfileDelete { get; init; } = "";
    /// <summary>Gets the profile name label.</summary>
    public string UserProfileName { get; init; } = "";
    /// <summary>Gets the profile migration confirmation format string.</summary>
    public string UserProfileMigrateFavorites { get; init; } = "";
    /// <summary>Gets the profile deletion confirmation format string.</summary>
    public string UserProfileDeleteConfirm { get; init; } = "";
    /// <summary>Gets the label for deleting an equalizer profile.</summary>
    public string EqualizerDelete { get; init; } = "";
    /// <summary>Gets the equalizer profile deletion dialog title.</summary>
    public string EqualizerDeleteTitle { get; init; } = "";
    /// <summary>Gets the equalizer profile deletion confirmation format.</summary>
    public string EqualizerDeleteConfirm { get; init; } = "";
    /// <summary>Gets the column-selection menu heading.</summary>
    public string SelectColumns { get; init; } = "";
    /// <summary>Gets the file-name column label.</summary>
    public string FileName { get; init; } = "";
    /// <summary>Gets the file-size column label.</summary>
    public string FileSize { get; init; } = "";
    /// <summary>Gets the added-date column label.</summary>
    public string AddedAt { get; init; } = "";
    /// <summary>Gets the sample-rate column label.</summary>
    public string SampleRate { get; init; } = "";
    /// <summary>Gets the bit-depth column label.</summary>
    public string BitDepth { get; init; } = "";
    /// <summary>Gets the channel-count column label.</summary>
    public string Channels { get; init; } = "";
    /// <summary>Gets the track-number column label.</summary>
    public string TrackNumber { get; init; } = "";
    /// <summary>Gets the disc-number column label.</summary>
    public string DiscNumber { get; init; } = "";
    /// <summary>Gets the composer column label.</summary>
    public string Composer { get; init; } = "";
    /// <summary>Gets the beats-per-minute column label.</summary>
    public string Bpm { get; init; } = "";
    /// <summary>Gets the track ReplayGain column label.</summary>
    public string ReplayGainTrackColumn { get; init; } = "";
    /// <summary>Gets the album ReplayGain column label.</summary>
    public string ReplayGainAlbumColumn { get; init; } = "";
    /// <summary>Gets the personal track-rating label.</summary>
    public string PersonalRating { get; init; } = "";
    /// <summary>Gets the MusicBrainz community-rating label.</summary>
    public string MusicBrainzRating { get; init; } = "";
    /// <summary>Gets the action label for an unresolved MusicBrainz rating.</summary>
    public string MusicBrainzLoadRating { get; init; } = "";
    /// <summary>Gets the state shown while a MusicBrainz rating request is running.</summary>
    public string MusicBrainzLoadingRating { get; init; } = "";
    /// <summary>Gets the state shown after a temporary MusicBrainz lookup failure.</summary>
    public string MusicBrainzRetryRating { get; init; } = "";
    /// <summary>Gets the confirmed state for a recording without a community rating.</summary>
    public string MusicBrainzNoRating { get; init; } = "";
    /// <summary>Gets the tooltip for editing a personal rating.</summary>
    public string RatingSetHint { get; init; } = "";
    /// <summary>Gets the message shown when a rating cannot be persisted.</summary>
    public string RatingUpdateFailed { get; init; } = "";
    /// <summary>Gets the codec column label.</summary>
    public string Codec { get; init; } = "";
    /// <summary>Gets the tags column label.</summary>
    public string Tags { get; init; } = "";
    /// <summary>Gets the homepage column label.</summary>
    public string Homepage { get; init; } = "";
    /// <summary>Gets the feed-address column label.</summary>
    public string FeedUrl { get; init; } = "";
    public string SearchResultSummary { get; init; } = "";
    /// <summary>Gets the message for a successful library search with no matching items.</summary>
    public string LibrarySearchNoMatches { get; init; } = "";
    public string RecentAlbums { get; init; } = "";
    /// <summary>Gets the dashboard album-recommendations section title.</summary>
    public string AlbumRecommendations { get; init; } = "";
    /// <summary>Gets the label for the recommendation history period selector.</summary>
    public string RecommendationPeriodLabel { get; init; } = "";
    /// <summary>Gets the label for the recommendation mood selector.</summary>
    public string RecommendationMoodLabel { get; init; } = "";
    /// <summary>Gets the recommendation mood option that applies no mood preference.</summary>
    public string RecommendationMoodAll { get; init; } = "";
    /// <summary>Gets the relaxed recommendation mood option.</summary>
    public string RecommendationMoodRelaxed { get; init; } = "";
    /// <summary>Gets the energetic recommendation mood option.</summary>
    public string RecommendationMoodEnergetic { get; init; } = "";
    /// <summary>Gets the happy recommendation mood option.</summary>
    public string RecommendationMoodHappy { get; init; } = "";
    /// <summary>Gets the melancholic recommendation mood option.</summary>
    public string RecommendationMoodMelancholic { get; init; } = "";
    /// <summary>Gets the message shown while recommendations are updating.</summary>
    public string RecommendationLoading { get; init; } = "";
    /// <summary>Gets the message shown when recommendation refresh fails.</summary>
    public string RecommendationRefreshFailed { get; init; } = "";
    /// <summary>Gets the notice shown when recommendations exclude unavailable sources.</summary>
    public string RecommendationRefreshPartial { get; init; } = "";
    /// <summary>Gets the message shown when listening history yields no matching recommendations.</summary>
    public string RecommendationNoMatches { get; init; } = "";
    /// <summary>Gets the command label for starting playback from similar tracks.</summary>
    public string PlayMoreLikeThis { get; init; } = "";
    /// <summary>Gets the submenu label for starting a mood-ranked mix.</summary>
    public string PlayMoodMix { get; init; } = "";
    /// <summary>Gets the status shown while similarity vectors are loaded.</summary>
    public string SimilarTracksLoading { get; init; } = "";
    /// <summary>Gets the status shown when similarity data is unavailable.</summary>
    public string SimilarTracksUnavailable { get; init; } = "";
    /// <summary>Gets the status shown when no similar candidates were found.</summary>
    public string SimilarTracksNoMatches { get; init; } = "";
    /// <summary>Gets the formatted status after similar tracks were queued.</summary>
    public string SimilarTracksQueued { get; init; } = "";
    /// <summary>Gets the recommendation view-mode label for the horizontal list.</summary>
    public string RecommendationListView { get; init; } = "";
    /// <summary>Gets the recommendation view-mode label for the cover stage.</summary>
    public string RecommendationStageView { get; init; } = "";
    /// <summary>Gets the library metadata-problems navigation and view title.</summary>
    public string MetadataProblems { get; init; } = "";
    /// <summary>Gets the uppercase Settings navigation group heading for metadata tools.</summary>
    /// <summary>Gets the explanatory text for the metadata-problems view.</summary>
    public string MetadataProblemsHint { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataWorkflow text.</summary>
    public string MetadataWorkflow { get; init; } = "";
    /// <summary>Gets the empty-result message for the current review filters.</summary>
    public string MetadataNoFindings { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataInspectFiles text.</summary>
    public string MetadataInspectFiles { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataQuickHint text.</summary>
    public string MetadataQuickHint { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataSelectHint text.</summary>
    public string MetadataSelectHint { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataActionGuide text.</summary>
    public string MetadataActionGuide { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataRemoteReadOnly text.</summary>
    public string MetadataRemoteReadOnly { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataReviewGuide text.</summary>
    public string MetadataReviewGuide { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataPhaseDatabase text.</summary>
    public string MetadataPhaseDatabase { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataPhaseFolders text.</summary>
    public string MetadataPhaseFolders { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataPhaseHashes text.</summary>
    public string MetadataPhaseHashes { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataPhaseServers text.</summary>
    public string MetadataPhaseServers { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataPhaseReleases text.</summary>
    public string MetadataPhaseReleases { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataPhaseSaving text.</summary>
    public string MetadataPhaseSaving { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataRemaining text.</summary>
    public string MetadataRemaining { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataRemainingUnknown text.</summary>
    public string MetadataRemainingUnknown { get; init; } = "";
    /// <summary>Gets the localized metadata-review MetadataElapsed text.</summary>
    public string MetadataElapsed { get; init; } = "";
    /// <summary>Gets the action that identifies a physical folder as an album.</summary>
    public string IdentifyFolderAsAlbum { get; init; } = "";
    /// <summary>Gets the physical-folder column label.</summary>
    public string MetadataFolder { get; init; } = "";
    /// <summary>Gets the detected-problems column label.</summary>
    public string MetadataIssues { get; init; } = "";
    /// <summary>Gets the track-count column label.</summary>
    public string MetadataTrackCount { get; init; } = "";
    /// <summary>Gets the metadata review dialog title.</summary>
    public string MetadataReviewTitle { get; init; } = "";
    /// <summary>Gets the status shown while MusicBrainz is queried.</summary>
    public string MetadataSearching { get; init; } = "";
    /// <summary>Gets the status shown when MusicBrainz returns no suitable release.</summary>
    public string MetadataNoMatch { get; init; } = "";
    /// <summary>Gets the message shown when MusicBrainz cannot complete a metadata search.</summary>
    public string MetadataSearchFailed { get; init; } = "";
    /// <summary>Gets the label introducing MusicBrainz release candidates.</summary>
    public string MetadataFoundReleases { get; init; } = "";
    /// <summary>Gets the action that applies a selected metadata correction.</summary>
    public string MetadataApplyCorrection { get; init; } = "";
    /// <summary>Gets the heading for the metadata correction preview.</summary>
    public string MetadataCorrectionPreview { get; init; } = "";
    /// <summary>Gets the column heading for current metadata values.</summary>
    public string MetadataCurrentValues { get; init; } = "";
    /// <summary>Gets the column heading for proposed metadata values.</summary>
    public string MetadataProposedValues { get; init; } = "";
    /// <summary>Gets the action that refreshes the metadata-problem analysis.</summary>
    public string MetadataRefreshAnalysis { get; init; } = "";
    /// <summary>Gets the editable MusicBrainz album-query label.</summary>
    public string MetadataAlbumQuery { get; init; } = "";
    /// <summary>Gets the editable MusicBrainz artist-query label.</summary>
    public string MetadataArtistQuery { get; init; } = "";
    /// <summary>Gets the success status after a folder correction.</summary>
    public string MetadataRepairSuccess { get; init; } = "";
    /// <summary>Gets the problem label for inconsistent album titles.</summary>
    public string MetadataIssueAlbums { get; init; } = "";
    /// <summary>Gets the problem label for inconsistent album artists.</summary>
    public string MetadataIssueArtists { get; init; } = "";
    /// <summary>Gets the problem label for missing titles.</summary>
    public string MetadataIssueMissingTitles { get; init; } = "";
    /// <summary>Gets the problem label for missing track numbers.</summary>
    public string MetadataIssueMissingNumbers { get; init; } = "";
    /// <summary>Gets the problem label for duplicate track numbers.</summary>
    public string MetadataIssueDuplicateNumbers { get; init; } = "";
    /// <summary>Gets the formatted metadata issue for missing ReplayGain values.</summary>
    public string MetadataIssueMissingReplayGain { get; init; } = "";
    /// <summary>Gets the formatted metadata issue for missing MusicBrainz recording identifiers.</summary>
    public string MetadataIssueMissingMusicBrainzIds { get; init; } = "";
    /// <summary>Gets the Library Doctor severity column label.</summary>
    public string MetadataSeverity { get; init; } = "";
    /// <summary>Gets the option that includes every Library Doctor severity.</summary>
    public string MetadataSeverityAll { get; init; } = "";
    /// <summary>Gets the option that includes every Library Doctor finding type.</summary>
    public string MetadataIssueAll { get; init; } = "";
    /// <summary>Gets the short ReplayGain finding-filter label.</summary>
    public string MetadataIssueReplayGain { get; init; } = "";
    /// <summary>Gets the short MusicBrainz-ID finding-filter label.</summary>
    public string MetadataIssueMusicBrainzIds { get; init; } = "";
    /// <summary>Gets the formatted finding label for demonstrably incomplete albums.</summary>
    public string MetadataIssueIncompleteAlbum { get; init; } = "";
    /// <summary>Gets the missing album-artwork finding label.</summary>
    public string MetadataIssueAlbumArtwork { get; init; } = "";
    /// <summary>Gets the missing artist-image finding label.</summary>
    public string MetadataIssueArtistImage { get; init; } = "";
    /// <summary>Gets the formatted missing-source-file finding label.</summary>
    public string MetadataIssueMissingFiles { get; init; } = "";
    /// <summary>Gets the formatted unreadable-source-file finding label.</summary>
    public string MetadataIssueUnreadableFiles { get; init; } = "";
    /// <summary>Gets the formatted likely-duplicate-file finding label.</summary>
    public string MetadataIssueLikelyDuplicates { get; init; } = "";
    /// <summary>Gets the formatted label for byte-identical duplicate files.</summary>
    public string MetadataIssueExactDuplicates { get; init; } = "";
    /// <summary>Gets the formatted alternate-recording finding label.</summary>
    public string MetadataIssueAlternateRecordings { get; init; } = "";
    /// <summary>Gets the formatted label for conservatively matched artist-name variants.</summary>
    public string MetadataIssueArtistNameVariants { get; init; } = "";
    /// <summary>Gets the informational finding label.</summary>
    public string MetadataSeverityInformation { get; init; } = "";
    /// <summary>Gets the warning finding label.</summary>
    public string MetadataSeverityWarning { get; init; } = "";
    /// <summary>Gets the error finding label.</summary>
    public string MetadataSeverityError { get; init; } = "";
    /// <summary>Gets the formatted Library Doctor severity summary.</summary>
    public string MetadataDoctorSummary { get; init; } = "";
    /// <summary>Gets the message shown when Library Doctor analysis fails.</summary>
    public string MetadataAnalysisFailed { get; init; } = "";
    /// <summary>Gets the formatted notice for servers whose Doctor endpoint is unavailable.</summary>
    public string MetadataDoctorServersUnavailable { get; init; } = "";
    /// <summary>Gets the message shown after Library Doctor analysis is cancelled.</summary>
    public string MetadataAnalysisCancelled { get; init; } = "";
    public string Calendar { get; init; } = "";
    public string TopGenres { get; init; } = "";
    /// <summary>Gets the dashboard "most listened albums" section title.</summary>
    public string TopAlbums { get; init; } = "";
    /// <summary>Gets the dashboard "most listened artists" section title.</summary>
    public string TopArtists { get; init; } = "";
    /// <summary>Gets the dashboard listening-statistics section title.</summary>
    public string ListeningStats { get; init; } = "";
    /// <summary>Gets the "all time" statistics period option.</summary>
    public string PeriodAllTime { get; init; } = "";
    /// <summary>Gets the "this year" statistics period option.</summary>
    public string PeriodThisYear { get; init; } = "";
    /// <summary>Gets the "this month" statistics period option.</summary>
    public string PeriodThisMonth { get; init; } = "";
    /// <summary>Gets the "last 30 days" statistics period option.</summary>
    public string PeriodLast30Days { get; init; } = "";
    /// <summary>Gets the "last 7 days" statistics period option.</summary>
    public string PeriodLast7Days { get; init; } = "";
    /// <summary>Gets the history-source label for remote Orynivo Server tracks.</summary>
    public string HistorySourceRemote { get; init; } = "";
    /// <summary>Gets the history-source label for Plex tracks.</summary>
    public string HistorySourcePlex { get; init; } = "";
    public string NoData { get; init; } = "";
    /// <summary>Gets the subtle sidebar status shown while the library is being scanned/indexed.</summary>
    public string LibraryUpdating { get; init; } = "";
    /// <summary>Gets the subtle sidebar status with file progress ({0} = processed, {1} = total).</summary>
    public string LibraryUpdatingWithCount { get; init; } = "";
    /// <summary>Gets the per-view "new library data available" refresh action label.</summary>
    public string RefreshView { get; init; } = "";
    /// <summary>Gets the tooltip explaining that fresh library data is available for the current view.</summary>
    public string LibraryDataAvailable { get; init; } = "";
    /// <summary>Gets the server status label shown when a remote server cannot be reached.</summary>
    public string ServerUnreachable { get; init; } = "";
    /// <summary>Gets the last-successful-connection line for a server ({0} = timestamp).</summary>
    public string ServerLastConnected { get; init; } = "";
    /// <summary>Gets the status line shown when a server has never successfully connected.</summary>
    public string ServerNeverConnected { get; init; } = "";
    /// <summary>Gets the per-server compatibility line listing unsupported features ({0} = comma-separated list).</summary>
    public string ServerMissingFeatures { get; init; } = "";
    /// <summary>Gets the label for the track-facets server feature.</summary>
    public string CapabilityTrackFacets { get; init; } = "";
    /// <summary>Gets the label for the recent-albums server feature.</summary>
    public string CapabilityRecentAlbums { get; init; } = "";
    /// <summary>Gets the label for the waveforms server feature.</summary>
    public string CapabilityWaveforms { get; init; } = "";
    /// <summary>Gets the remote-cache settings section heading.</summary>
    public string RemoteCache { get; init; } = "";
    /// <summary>Gets the remote-cache size line ({0} = formatted size).</summary>
    public string RemoteCacheSize { get; init; } = "";
    /// <summary>Gets the button label for clearing all remote-server caches.</summary>
    public string ClearRemoteCacheAll { get; init; } = "";
    /// <summary>Gets the per-server "clear cache" button label.</summary>
    public string ClearCache { get; init; } = "";
    /// <summary>Gets the sidebar status shown while a remote server is scanning ({0} = server name).</summary>
    public string RemoteScanning { get; init; } = "";
    /// <summary>Gets the sidebar status with file progress while a remote server scans ({0} = server, {1} = current, {2} = total).</summary>
    public string RemoteScanningWithCount { get; init; } = "";
    /// <summary>Gets the smart-playlist editor live-preview match count ({0} = count).</summary>
    public string SmartPlaylistPreviewCount { get; init; } = "";
    /// <summary>Gets the smart-playlist editor preview status while the count is being computed.</summary>
    public string SmartPlaylistPreviewComputing { get; init; } = "";
    /// <summary>Gets the unavailable smart-playlist match-count preview message.</summary>
    public string SmartPlaylistPreviewUnavailable { get; init; } = "";
    /// <summary>Gets the smart-playlist editor preview status when the criteria are invalid.</summary>
    public string SmartPlaylistPreviewInvalid { get; init; } = "";
    /// <summary>Gets the Up Next "restore last queue" button label.</summary>
    public string RestoreQueue { get; init; } = "";
    /// <summary>Gets the Up Next "restore last queue" button tooltip.</summary>
    public string RestoreQueueTooltip { get; init; } = "";
    /// <summary>Gets the status shown when there is no previous queue to restore.</summary>
    public string NoPreviousQueue { get; init; } = "";
    /// <summary>Gets the Up Next action label for clearing the complete queue.</summary>
    public string ClearQueue { get; init; } = "";
    /// <summary>Asks before removing all tracks from Up Next.</summary>
    public string QueueClearConfirm { get; init; } = "";
    /// <summary>Gets the status shown after the queue has been cleared.</summary>
    public string QueueCleared { get; init; } = "";
    /// <summary>Gets the dashboard "recently played" section title.</summary>
    public string RecentlyPlayed { get; init; } = "";
    /// <summary>Gets the dashboard morning greeting.</summary>
    public string GreetingMorning { get; init; } = "";
    /// <summary>Gets the dashboard afternoon greeting.</summary>
    public string GreetingAfternoon { get; init; } = "";
    /// <summary>Gets the dashboard evening greeting.</summary>
    public string GreetingEvening { get; init; } = "";
    /// <summary>Gets the dashboard personal-hub tagline shown under the greeting.</summary>
    public string DashboardTagline { get; init; } = "";
    /// <summary>Gets the small overline above the dashboard greeting.</summary>
    public string DashboardWelcomeBack { get; init; } = "";
    /// <summary>Gets the longer dashboard hero invitation.</summary>
    public string DashboardHeroHint { get; init; } = "";
    /// <summary>Gets the empty-state message shown before any tracks have been played.</summary>
    public string DashboardRecentlyPlayedEmpty { get; init; } = "";
    public string DashboardCarouselPrevious { get; init; } = "";
    public string DashboardCarouselNext { get; init; } = "";
    /// <summary>Gets the dashboard random-play action label.</summary>
    public string DashboardRandomPlayback { get; init; } = "";
    /// <summary>Gets the dashboard action for replaying a recent track.</summary>
    public string DashboardReplay { get; init; } = "";
    /// <summary>Gets the action label that starts the automatically replenished history-informed mix.</summary>
    public string InfiniteMixStart { get; init; } = "";
    /// <summary>Gets the action that starts Infinite Mix from the genres represented by the cloud.</summary>
    public string GenreCloudInfiniteMix { get; init; } = "";
    /// <summary>Gets the action label that stops automatic Infinite Mix replenishment.</summary>
    public string InfiniteMixStop { get; init; } = "";
    /// <summary>Gets the queue status shown while Infinite Mix is active.</summary>
    public string InfiniteMixActive { get; init; } = "";
    /// <summary>Gets the message shown while the initial Infinite Mix queue is calculated.</summary>
    public string InfiniteMixCalculating { get; init; } = "";
    /// <summary>Gets the Infinite Mix settings dialog title.</summary>
    public string InfiniteMixSettingsTitle { get; init; } = "";
    /// <summary>Gets the Infinite Mix settings explanation.</summary>
    public string InfiniteMixSettingsHint { get; init; } = "";
    /// <summary>Gets the Infinite Mix mood field label.</summary>
    public string InfiniteMixMood { get; init; } = "";
    /// <summary>Gets the calm mood label.</summary>
    public string InfiniteMixMoodCalm { get; init; } = "";
    /// <summary>Gets the balanced mood label.</summary>
    public string InfiniteMixMoodBalanced { get; init; } = "";
    /// <summary>Gets the energetic mood label.</summary>
    public string InfiniteMixMoodEnergetic { get; init; } = "";
    /// <summary>Gets the discovery-level field label.</summary>
    public string InfiniteMixDiscovery { get; init; } = "";
    /// <summary>Gets the familiar end label.</summary>
    public string InfiniteMixFamiliar { get; init; } = "";
    /// <summary>Gets the adventurous end label.</summary>
    public string InfiniteMixAdventurous { get; init; } = "";
    /// <summary>Gets the history-period field label.</summary>
    public string InfiniteMixPeriod { get; init; } = "";
    /// <summary>Gets the source-selection field label.</summary>
    public string InfiniteMixSources { get; init; } = "";
    /// <summary>Gets the favorite-weight option.</summary>
    public string InfiniteMixWeightFavorites { get; init; } = "";
    /// <summary>Gets the rare-track option.</summary>
    public string InfiniteMixPreferRare { get; init; } = "";
    /// <summary>Gets the included-genres field label.</summary>
    public string InfiniteMixIncludeGenres { get; init; } = "";
    /// <summary>Gets the excluded-genres field label.</summary>
    public string InfiniteMixExcludeGenres { get; init; } = "";
    /// <summary>Gets the genre-list input hint.</summary>
    public string InfiniteMixGenresWatermark { get; init; } = "";
    /// <summary>Gets the action label for adding one genre chip.</summary>
    public string InfiniteMixAddGenre { get; init; } = "";
    /// <summary>Gets the tooltip for removing one genre chip.</summary>
    public string InfiniteMixRemoveGenre { get; init; } = "";
    /// <summary>Gets the paused Infinite Mix status.</summary>
    public string InfiniteMixPaused { get; init; } = "";
    /// <summary>Gets the pause action label.</summary>
    public string InfiniteMixPause { get; init; } = "";
    /// <summary>Gets the resume action label.</summary>
    public string InfiniteMixResume { get; init; } = "";
    /// <summary>Gets the adjust-mix action label.</summary>
    public string InfiniteMixAdjust { get; init; } = "";
    /// <summary>Gets the replace-next-suggestion action label.</summary>
    public string InfiniteMixReplaceNext { get; init; } = "";
    /// <summary>Gets the positive-feedback action label.</summary>
    public string InfiniteMixMoreLikeThis { get; init; } = "";
    /// <summary>Gets the negative-feedback action label.</summary>
    public string InfiniteMixLessLikeThis { get; init; } = "";
    /// <summary>Gets the permanent track-exclusion action label.</summary>
    public string InfiniteMixExcludeTrack { get; init; } = "";
    /// <summary>Gets the dashboard quick-access section title.</summary>
    public string DashboardQuickAccess { get; init; } = "";
    /// <summary>Gets the dashboard total-minutes statistic label.</summary>
    public string DashboardTotalMinutes { get; init; } = "";
    /// <summary>Gets the abbreviated minutes unit used by the listening chart axis.</summary>
    public string DashboardMinutesShort { get; init; } = "";
    /// <summary>Gets the comparison label for the preceding statistics period.</summary>
    public string PeriodPrevious { get; init; } = "";
    /// <summary>Gets the "show all" action shown on dashboard section headers.</summary>
    public string ShowAll { get; init; } = "";
    public string DevicePcmSampleRates { get; init; } = "";
    public string DeviceDsdRates { get; init; } = "";
    public string DevicePcmFormats { get; init; } = "";
    public string DeviceDsdFormats { get; init; } = "";
    public string DeviceChannelSummary { get; init; } = "";
    public string DeviceBufferSummary { get; init; } = "";
    public string DriverProvidedNoInformation { get; init; } = "";
    public string DsdSupportedWithoutFormats { get; init; } = "";
    public string Unsupported { get; init; } = "";
    public string DeviceProbeInconclusive { get; init; } = "";
    public string WasapiEndpointSummary { get; init; } = "";
    public string WasapiNoExclusiveFormats { get; init; } = "";
    public string WasapiDsdNotRelevant { get; init; } = "";
    /// <summary>Gets the formatted summary for a direct ALSA output device.</summary>
    public string LinuxAlsaEndpointSummary { get; init; } = "";
    /// <summary>Gets the formatted summary for an OpenAL output device.</summary>
    public string LinuxOpenAlEndpointSummary { get; init; } = "";
    /// <summary>Gets the non-Windows PCM-path native DSD availability message.</summary>
    public string LinuxDsdOutputUnavailable { get; init; } = "";
    public string NativeDsdUsesAsio { get; init; } = "";
    public string Dashboard { get; init; } = "";
    public string DashboardIntroTitle { get; init; } = "";
    public string DashboardIntroHint { get; init; } = "";
    public string ArtistsIntroTitle { get; init; } = "";
    public string ArtistsIntroHint { get; init; } = "";
    public string AlbumsIntroTitle { get; init; } = "";
    public string AlbumsIntroHint { get; init; } = "";
    public string TracksIntroTitle { get; init; } = "";
    public string TracksIntroHint { get; init; } = "";
    public string FoldersIntroTitle { get; init; } = "";
    public string FoldersIntroHint { get; init; } = "";
    public string ThemeLight { get; init; } = "";
    public string ThemeDark { get; init; } = "";
    public string StatusAvailable { get; init; } = "";
    public string StatusUnavailable { get; init; } = "";
    /// <summary>Gets the safe display title of an unresolved stored playlist entry.</summary>
    public string PlaylistTrackUnavailable { get; init; } = "";
    public string StatusEnabled { get; init; } = "";
    public string StatusDisabled { get; init; } = "";
    public string StatusReady { get; init; } = "";
    public string StatusChecking { get; init; } = "";
    public string LanguageGerman { get; init; } = "";
    public string LanguageEnglish { get; init; } = "";
    public string LanguageFrench { get; init; } = "";
    public string LanguageSpanish { get; init; } = "";
    public string LanguageRussian { get; init; } = "";
    public string LanguageChineseSimplified { get; init; } = "";

    /// <summary>Gets the localized name of the Hindi interface language.</summary>
    public string LanguageHindi { get; init; } = "";
    public string PcmIntegerFormat { get; init; } = "";
    public string PcmContainerFormat { get; init; } = "";
    public string PcmFloatFormat { get; init; } = "";
    public string NativeDsdLsbFormat { get; init; } = "";
    public string NativeDsdMsbFormat { get; init; } = "";
    public string NativeDsdWordFormat { get; init; } = "";
    public string CountEntrySingular { get; init; } = "";
    public string CountTrackSingular { get; init; } = "";
    public string Streaming { get; init; } = "";
    public string StreamingServices { get; init; } = "";
    public string Qobuz { get; init; } = "";
    public string QobuzApplicationId { get; init; } = "";
    public string QobuzIntegrationHint { get; init; } = "";
    public string QobuzCredentialsHint { get; init; } = "";
    public string SearchArtistImage { get; init; } = "";
    public string UploadArtistImage { get; init; } = "";
    public string DeleteArtistImage { get; init; } = "";
    public string UploadCover { get; init; } = "";
    public string ImageFileType { get; init; } = "";
    public string ArtistImageSearchTitle { get; init; } = "";
    public string ArtistImageSearchRunning { get; init; } = "";
    public string ArtistImageSearchNoResults { get; init; } = "";
    public string ArtistImageSearchQuery { get; init; } = "";
    public string ArtistImageSearchFailed { get; init; } = "";
    public string UseSelectedArtistImage { get; init; } = "";
    public string ArtistImageDownloadFailed { get; init; } = "";
    /// <summary>Recoverable cover search or original download failure.</summary>
    public string CoverSearchFailed { get; init; } = "";
    /// <summary>Status while downloading the explicitly selected original cover.</summary>
    public string CoverOriginalLoading { get; init; } = "";
    public string ArtistProfileSearchTitle { get; init; } = "";
    public string ArtistProfileSearchHint { get; init; } = "";
    public string ArtistProfileSearchQuery { get; init; } = "";
    public string ArtistProfileSearchLoad { get; init; } = "";
    /// <summary>Gets the message shown when an artist profile provider is temporarily unavailable.</summary>
    public string ArtistInfoUnavailable { get; init; } = "";
    public string EditArtistName { get; init; } = "";
    public string ArtistName { get; init; } = "";
    public string RenameArtist { get; init; } = "";
    public string MergeArtistsTitle { get; init; } = "";
    public string ArtistNameExistsMessage { get; init; } = "";
    public string KeepArtistProfile { get; init; } = "";
    public string ArtistRenameFailed { get; init; } = "";
    public string Shuffle { get; init; } = "";
    public string SearchLyrics { get; init; } = "";
    public string LyricsSearchTitle { get; init; } = "";
    public string LyricsSearchRunning { get; init; } = "";
    public string LyricsSearchNoResults { get; init; } = "";
    public string LyricsSearchFailed { get; init; } = "";
    public string UseSelectedLyrics { get; init; } = "";
    public string SelectLyricsResult { get; init; } = "";
    public string SynchronizedLyrics { get; init; } = "";
    public string InternetRadio { get; init; } = "";
    public string OwnRadios { get; init; } = "";
    public string RadioDirectory { get; init; } = "";
    public string RadioDirectoryHint { get; init; } = "";
    public string RadioSearch { get; init; } = "";
    public string RadioStation { get; init; } = "";
    public string Country { get; init; } = "";
    public string PlayRadio { get; init; } = "";
    public string AddToOwnRadios { get; init; } = "";
    public string DeleteRadio { get; init; } = "";
    public string RadioLoading { get; init; } = "";
    public string RadioNoResults { get; init; } = "";
    /// <summary>Gets the empty-state text shown before an internet-radio search is run.</summary>
    public string RadioEmptyState { get; init; } = "";
    /// <summary>Gets the sidebar hint shown when no personal radio station is saved.</summary>
    public string OwnRadiosEmptyHint { get; init; } = "";
    public string RadioAdded { get; init; } = "";
    public string RadioDeleted { get; init; } = "";
    public string RadioSearchFailed { get; init; } = "";
    public string RadioNowPlaying { get; init; } = "";
    public string RadioMetadataUnavailable { get; init; } = "";
    public string RadioGenres { get; init; } = "";
    public string ClearFilter { get; init; } = "";
    public string Podcasts { get; init; } = "";
    public string MyPodcasts { get; init; } = "";
    public string PodcastDirectory { get; init; } = "";
    public string PodcastDirectoryHint { get; init; } = "";
    public string PodcastSearch { get; init; } = "";
    public string Podcast { get; init; } = "";
    public string PodcastAuthor { get; init; } = "";
    public string PlayLatestEpisode { get; init; } = "";
    public string AddToMyPodcasts { get; init; } = "";
    public string DeletePodcast { get; init; } = "";
    public string PodcastLoading { get; init; } = "";
    public string PodcastNoResults { get; init; } = "";
    /// <summary>Gets the empty-state text shown before a podcast search is run.</summary>
    public string PodcastEmptyState { get; init; } = "";
    /// <summary>Gets the sidebar hint shown when no podcast is pinned.</summary>
    public string MyPodcastsEmptyHint { get; init; } = "";
    public string PodcastAdded { get; init; } = "";
    public string PodcastDeleted { get; init; } = "";
    public string PodcastSearchFailed { get; init; } = "";
    public string PodcastFeedFailed { get; init; } = "";
    public string ShowEpisodes { get; init; } = "";
    public string Published { get; init; } = "";
    public string Progress { get; init; } = "";
    public string PodcastStatus { get; init; } = "";
    public string PodcastUnplayed { get; init; } = "";
    public string PodcastInProgress { get; init; } = "";
    public string PodcastPlayed { get; init; } = "";
    public string PodcastEpisodesLoading { get; init; } = "";
    public string PodcastNoEpisodes { get; init; } = "";
    public string PodcastCategories { get; init; } = "";
    public string PodcastLanguages { get; init; } = "";
    public string PodcastLanguage { get; init; } = "";
    public string PodcastLanguagesLoading { get; init; } = "";
    public string PodcastOverview { get; init; } = "";
    public string PodcastEpisodeTotal { get; init; } = "";
    public string PodcastEpisodeUnheard { get; init; } = "";
    public string PodcastEpisodeStarted { get; init; } = "";
    public string PodcastLatestEpisode { get; init; } = "";
    public string DailyHistoryTitle { get; init; } = "";
    public string PlayedAt { get; init; } = "";
    public string ListenedDuration { get; init; } = "";
    public string MediaType { get; init; } = "";
    public string Close { get; init; } = "";
    public string DailyHistoryNoEntries { get; init; } = "";
    public string SidebarSections { get; init; } = "";
    public string SidebarSectionsHint { get; init; } = "";
    public string PodcastInfo { get; init; } = "";
    public string ShowPodcastInfo { get; init; } = "";
    public string ClosePodcastInfo { get; init; } = "";
    public string PodcastPublishedOn { get; init; } = "";
    public string PodcastEpisodeDuration { get; init; } = "";
    public string PodcastDescriptionUnavailable { get; init; } = "";
    public string PlexServers { get; init; } = "";
    public string PlexServersSettings { get; init; } = "";
    public string PlexServersHint { get; init; } = "";
    public string AddPlexServer { get; init; } = "";
    public string PlexServerDialogTitle { get; init; } = "";
    public string PlexServerName { get; init; } = "";
    public string PlexServerUrl { get; init; } = "";
    public string PlexToken { get; init; } = "";
    public string PlexTestConnection { get; init; } = "";
    public string PlexTestingConnection { get; init; } = "";
    public string PlexConnectionSuccessful { get; init; } = "";
    public string PlexConnectionFailed { get; init; } = "";
    public string PlexServerFieldsRequired { get; init; } = "";
    public string PlexServerUrlInvalid { get; init; } = "";
    public string PlexEditServer { get; init; } = "";
    public string PlexRemoveServer { get; init; } = "";
    public string PlexNoAudioLibraries { get; init; } = "";
    public string PlexLoading { get; init; } = "";
    /// <summary>Gets the Orynivo Server sidebar section header label.</summary>
    public string OrynivoServers { get; init; } = "";
    /// <summary>Gets the source column header used for local and Orynivo Server library rows.</summary>
    public string SourceColumn { get; init; } = "";
    /// <summary>Gets the display label for local library rows in source filters and tooltips.</summary>
    public string LocalSource { get; init; } = "";
    /// <summary>Gets the short badge text for local library rows in source columns.</summary>
    public string LocalSourceShort { get; init; } = "";
    /// <summary>Gets the Settings label for configured Orynivo Server connections.</summary>
    public string OrynivoServersSettings { get; init; } = "";
    /// <summary>Gets the hint text below the Orynivo Server section header in Settings.</summary>
    public string OrynivoServersHint { get; init; } = "";
    /// <summary>Gets the label for the Add Orynivo Server button.</summary>
    public string AddOrynivoServer { get; init; } = "";
    /// <summary>Gets the title for the Add/Edit Orynivo Server dialog.</summary>
    public string OrynivoServerDialogTitle { get; init; } = "";
    /// <summary>Gets the name field label in the Orynivo Server dialog.</summary>
    public string OrynivoServerName { get; init; } = "";
    /// <summary>Gets the URL field label in the Orynivo Server dialog.</summary>
    public string OrynivoServerUrl { get; init; } = "";
    /// <summary>Gets the API key field label in the Orynivo Server dialog.</summary>
    public string OrynivoServerApiKey { get; init; } = "";
    /// <summary>Gets the server profile selector label in the Orynivo Server dialog.</summary>
    public string OrynivoServerProfile { get; init; } = "";
    /// <summary>Gets the Test Connection button label in the Orynivo Server dialog.</summary>
    public string OrynivoTestConnection { get; init; } = "";
    /// <summary>Gets the testing-in-progress message in the Orynivo Server dialog.</summary>
    public string OrynivoTestingConnection { get; init; } = "";
    /// <summary>Gets the success message shown after a successful connection test.</summary>
    public string OrynivoConnectionSuccessful { get; init; } = "";
    /// <summary>Gets the failure message shown after a failed connection test.</summary>
    public string OrynivoConnectionFailed { get; init; } = "";
    /// <summary>Gets the validation message shown when required fields are empty.</summary>
    public string OrynivoServerFieldsRequired { get; init; } = "";
    /// <summary>Gets the Edit button label for Orynivo Server rows in Settings.</summary>
    public string OrynivoEditServer { get; init; } = "";
    /// <summary>Gets the Remove button label for Orynivo Server rows in Settings.</summary>
    public string OrynivoRemoveServer { get; init; } = "";
    /// <summary>Gets the loading status message while an Orynivo Server view loads.</summary>
    public string OrynivoLoading { get; init; } = "";
    /// <summary>Gets the heading for remote server library directories.</summary>
    public string OrynivoServerDirectories { get; init; } = "";
    /// <summary>Gets the command label for loading remote server library directories.</summary>
    public string OrynivoLoadServerDirectories { get; init; } = "";
    /// <summary>Gets the command label for adding a remote server library directory.</summary>
    public string OrynivoAddServerDirectory { get; init; } = "";
    /// <summary>Gets the message shown while remote server library directories are loading.</summary>
    public string OrynivoLoadingServerDirectories { get; init; } = "";
    /// <summary>Gets the message shown after remote server library directories loaded.</summary>
    public string OrynivoServerDirectoriesLoaded { get; init; } = "";
    /// <summary>Gets the message shown when remote server library directories cannot be loaded.</summary>
    public string OrynivoServerDirectoriesLoadFailed { get; init; } = "";
    /// <summary>Gets the message shown while remote server library directories are saving.</summary>
    public string OrynivoSavingServerDirectories { get; init; } = "";
    /// <summary>Gets the message shown when remote server library directories cannot be saved.</summary>
    public string OrynivoServerDirectoriesSaveFailed { get; init; } = "";
    /// <summary>Gets the server-side scan-time ReplayGain checkbox label.</summary>
    public string OrynivoCalculateReplayGainDuringScan { get; init; } = "";
    /// <summary>Gets the message shown while the server ReplayGain preference is being saved.</summary>
    public string OrynivoSavingReplayGainSettings { get; init; } = "";
    /// <summary>Gets the message shown when the server ReplayGain preference cannot be saved.</summary>
    public string OrynivoReplayGainSettingsSaveFailed { get; init; } = "";
    /// <summary>Gets the compatibility message shown when a server lacks ReplayGain settings support.</summary>
    public string OrynivoReplayGainSettingsUnsupported { get; init; } = "";
    /// <summary>Gets the empty-state text for remote server library directories.</summary>
    public string OrynivoNoServerDirectories { get; init; } = "";
    /// <summary>Gets the remote server directory browser window title.</summary>
    public string OrynivoServerDirectoryBrowserTitle { get; init; } = "";
    /// <summary>Gets the remote directory browser root-list label.</summary>
    public string OrynivoServerDirectoryRoots { get; init; } = "";
    /// <summary>Gets the remote directory browser parent-directory command label.</summary>
    public string OrynivoServerDirectoryUp { get; init; } = "";
    /// <summary>Gets the remote directory browser select command label.</summary>
    public string OrynivoSelectServerDirectory { get; init; } = "";
    /// <summary>Gets the message shown while a remote directory is loading.</summary>
    public string OrynivoServerDirectoryLoading { get; init; } = "";
    /// <summary>Gets the message shown when a remote directory cannot be loaded.</summary>
    public string OrynivoServerDirectoryLoadFailed { get; init; } = "";
    /// <summary>Gets the message shown when a remote directory has no subdirectories.</summary>
    public string OrynivoServerDirectoryEmpty { get; init; } = "";
    /// <summary>Gets the remote server scan section label.</summary>
    public string OrynivoServerScan { get; init; } = "";
    /// <summary>Gets the command label for starting a remote server scan.</summary>
    public string OrynivoStartServerScan { get; init; } = "";
    /// <summary>Gets the command label for calculating only missing ReplayGain values on one server.</summary>
    public string OrynivoCalculateServerReplayGain { get; init; } = "";
    /// <summary>Gets the message shown while a remote server scan is starting.</summary>
    public string OrynivoServerScanStarting { get; init; } = "";
    /// <summary>Gets the message shown when a remote server scan cannot be started.</summary>
    public string OrynivoServerScanStartFailed { get; init; } = "";
    /// <summary>Gets the idle remote server scan message.</summary>
    public string OrynivoServerScanIdle { get; init; } = "";
    /// <summary>Gets the remote server scan discovery message.</summary>
    public string OrynivoServerScanDiscovering { get; init; } = "";
    /// <summary>Gets the remote server scan progress format.</summary>
    public string OrynivoServerScanProgress { get; init; } = "";
    /// <summary>Gets the remote server scan completed format.</summary>
    public string OrynivoServerScanCompleted { get; init; } = "";
    /// <summary>Gets the remote server scan failure format.</summary>
    public string OrynivoServerScanFailed { get; init; } = "";
    public string OrynivoServerBackup { get; init; } = "";
    public string OrynivoDownloadBackup { get; init; } = "";
    public string OrynivoRestoreBackup { get; init; } = "";
    public string OrynivoBackupDownloading { get; init; } = "";
    public string OrynivoBackupDownloaded { get; init; } = "";
    public string OrynivoBackupRestoring { get; init; } = "";
    public string OrynivoBackupRestored { get; init; } = "";
    public string OrynivoBackupFailed { get; init; } = "";
    public string OrynivoRestoreBackupConfirm { get; init; } = "";
    public string LoadMore { get; init; } = "";
    public string FfmpegDownloading { get; init; } = "";
    public string FfmpegDownloadFailed { get; init; } = "";
    /// <summary>Gets the smart-playlist editor window title.</summary>
    public string SmartPlaylistDialogTitle { get; init; } = "";
    /// <summary>Gets the smart-playlist name label.</summary>
    public string SmartPlaylistName { get; init; } = "";
    /// <summary>Gets the basic smart-playlist filters section title.</summary>
    public string SmartPlaylistBasicFilters { get; init; } = "";
    /// <summary>Gets the comma-separated genre filter label.</summary>
    public string SmartPlaylistGenres { get; init; } = "";
    /// <summary>Gets the comma-separated format filter label.</summary>
    public string SmartPlaylistFormats { get; init; } = "";
    /// <summary>Gets the comma-separated bitrate filter label.</summary>
    public string SmartPlaylistBitrates { get; init; } = "";
    /// <summary>Gets the comma-separated source-key filter label.</summary>
    public string SmartPlaylistSources { get; init; } = "";
    /// <summary>Gets the metadata filter section title.</summary>
    public string SmartPlaylistMetadata { get; init; } = "";
    /// <summary>Gets the minimum release-year label.</summary>
    public string SmartPlaylistMinimumYear { get; init; } = "";
    /// <summary>Gets the maximum release-year label.</summary>
    public string SmartPlaylistMaximumYear { get; init; } = "";
    /// <summary>Gets the free-text search-filter label.</summary>
    public string SmartPlaylistSearchText { get; init; } = "";
    /// <summary>Gets the artist text-filter label.</summary>
    public string SmartPlaylistArtistContains { get; init; } = "";
    /// <summary>Gets the album text-filter label.</summary>
    public string SmartPlaylistAlbumContains { get; init; } = "";
    /// <summary>Gets the minimum duration label.</summary>
    public string SmartPlaylistMinimumDuration { get; init; } = "";
    /// <summary>Gets the maximum duration label.</summary>
    public string SmartPlaylistMaximumDuration { get; init; } = "";
    /// <summary>Gets the playback-history filter section title.</summary>
    public string SmartPlaylistHistory { get; init; } = "";
    /// <summary>Gets the recently-added day-count label.</summary>
    public string SmartPlaylistAddedWithinDays { get; init; } = "";
    /// <summary>Gets the recently-played day-count label.</summary>
    public string SmartPlaylistPlayedWithinDays { get; init; } = "";
    /// <summary>Gets the never-played filter label.</summary>
    public string SmartPlaylistNeverPlayed { get; init; } = "";
    /// <summary>Gets the minimum playback-count label.</summary>
    public string SmartPlaylistMinimumPlayCount { get; init; } = "";
    /// <summary>Gets the maximum playback-count label.</summary>
    public string SmartPlaylistMaximumPlayCount { get; init; } = "";
    /// <summary>Gets the smart-playlist result section title.</summary>
    public string SmartPlaylistResult { get; init; } = "";
    /// <summary>Gets the smart-playlist ordering label.</summary>
    public string SmartPlaylistSortOrder { get; init; } = "";
    /// <summary>Gets the alphabetical ordering label.</summary>
    public string SmartPlaylistSortTitle { get; init; } = "";
    /// <summary>Gets the random ordering label.</summary>
    public string SmartPlaylistSortRandom { get; init; } = "";
    /// <summary>Gets the most-recently-played ordering label.</summary>
    public string SmartPlaylistSortLastPlayed { get; init; } = "";
    /// <summary>Gets the least-recently-played ordering label.</summary>
    public string SmartPlaylistSortLeastRecentlyPlayed { get; init; } = "";
    /// <summary>Gets the smart-playlist result-limit label.</summary>
    public string SmartPlaylistResultLimit { get; init; } = "";
    /// <summary>Gets the smart-playlist creation button label.</summary>
    public string CreateSmartPlaylist { get; init; } = "";
    /// <summary>Gets the validation error shown for contradictory or malformed criteria.</summary>
    public string InvalidSmartPlaylistCriteria { get; init; } = "";
    /// <summary>Gets the sidebar action label for editing a smart playlist.</summary>
    public string EditSmartPlaylist { get; init; } = "";
    /// <summary>Gets the hint shown under the Library header when no local directories or Orynivo Servers are configured.</summary>
    public string LibraryEmptyHint { get; init; } = "";

    /// <summary>Gets the heading shown when Tracks needs its first music source.</summary>
    public string LibrarySetupTitle { get; init; } = "";

    /// <summary>Gets the label for opening music folder setup from Tracks.</summary>
    public string LibrarySetupAddFolders { get; init; } = "";

    /// <summary>Gets the label for opening Orynivo Server setup from Tracks.</summary>
    public string LibrarySetupConnectServer { get; init; } = "";

    /// <summary>Gets the initial-profile option for importing legacy favorites and ratings.</summary>
    public string UserProfileMigrateLegacyData { get; init; } = "";

    /// <summary>Gets the replay action name formatted with a history track title.</summary>
    public string PlayHistoryTrack { get; init; } = "";
    /// <summary>Gets local folder scan and first-playback guidance shown in Settings.</summary>
    public string LibraryScanHint { get; init; } = "";
    /// <summary>Gets guidance for a successful library view without displayed entries.</summary>
    public string LibraryViewEmptyHint { get; init; } = "";
    /// <summary>Gets the incomplete catalog notice with unavailable source display names.</summary>
    public string LibraryLoadPartial { get; init; } = "";
    /// <summary>Gets the failed catalog notice with unavailable source display names.</summary>
    public string LibraryLoadFailed { get; init; } = "";
    /// <summary>Gets the action label for retrying the current catalog.</summary>
    public string LibraryLoadRetry { get; init; } = "";
    /// <summary>Gets the busy label while retrying the current catalog.</summary>
    public string LibraryLoadRetrying { get; init; } = "";
    /// <summary>Gets the incomplete search notice with the unavailable sources’ display names.</summary>
    public string SearchLoadPartial { get; init; } = "";
    /// <summary>Gets the failed search notice with the unavailable sources’ display names.</summary>
    public string SearchLoadFailed { get; init; } = "";
    /// <summary>Gets the label for searches across the local library and configured Orynivo Servers.</summary>
    public string SearchScopeFullLibrary { get; init; } = "";
    /// <summary>Gets the label for a search limited to one Orynivo Server.</summary>
    public string SearchScopeServer { get; init; } = "";
    /// <summary>Gets the label for a search narrowed to selected library sources.</summary>
    public string SearchScopeSelectedSources { get; init; } = "";
    /// <summary>Gets the status message shown after a smart playlist was updated.</summary>
    public string SmartPlaylistUpdated { get; init; } = "";
    /// <summary>Gets the command label for importing an M3U8 playlist.</summary>
    public string ImportM3u8Playlist { get; init; } = "";
    /// <summary>Gets the command label for exporting an M3U8 playlist.</summary>
    public string ExportM3u8Playlist { get; init; } = "";
    /// <summary>Gets the album-detail action label for saving the visible tracks to a playlist.</summary>
    public string SaveAlbumAsPlaylist { get; init; } = "";
    /// <summary>Gets the label shown before a physical album directory.</summary>
    public string AlbumPath { get; init; } = "";
    /// <summary>Gets the title of the editable playback queue view.</summary>
    public string UpNext { get; init; } = "";
    /// <summary>Gets the title of the interactive genre explorer.</summary>
    public string GenreExplorer { get; init; } = "";
    /// <summary>Gets the explanatory text shown above the genre cloud.</summary>
    public string GenreCloudHint { get; init; } = "";
    /// <summary>Gets the foreground genre-view assembly message.</summary>
    public string GenreCloudLoading { get; init; } = "";
    /// <summary>Gets the formatted percentage of completed cloud assembly steps.</summary>
    public string GenreCloudLoadingProgress { get; init; } = "";
    /// <summary>Gets the root breadcrumb label of the genre cloud.</summary>
    public string AllGenres { get; init; } = "";
    /// <summary>Gets the heading for genre-based track recommendations.</summary>
    public string GenreRecommendations { get; init; } = "";
    /// <summary>Gets the empty-state text for a genre cloud without tagged tracks.</summary>
    public string GenreCloudEmpty { get; init; } = "";
    /// <summary>Gets the label for dynamically preserved tags not yet mapped by the curated taxonomy.</summary>
    public string MoreGenres { get; init; } = "";
    /// <summary>Gets the action label for inserting tracks after the current queue item.</summary>
    public string PlayNext { get; init; } = "";
    /// <summary>Gets the action label for appending tracks to the playback queue.</summary>
    public string AppendToQueue { get; init; } = "";
    /// <summary>Gets the action label for removing an item from the playback queue.</summary>
    public string RemoveFromQueue { get; init; } = "";
    /// <summary>Gets the action label for moving a queue item upwards.</summary>
    public string MoveUp { get; init; } = "";
    /// <summary>Gets the action label for moving a queue item downwards.</summary>
    public string MoveDown { get; init; } = "";
    /// <summary>Gets the action label for saving the playback queue as a playlist.</summary>
    public string SaveQueueAsPlaylist { get; init; } = "";
    /// <summary>Gets the status message shown after tracks were inserted into the queue.</summary>
    public string TracksQueuedNext { get; init; } = "";
    /// <summary>Gets the status message shown after tracks were appended to the queue.</summary>
    public string TracksAppendedToQueue { get; init; } = "";
    /// <summary>Gets the successful M3U8 import status message.</summary>
    public string M3u8ImportCompleted { get; init; } = "";
    /// <summary>Gets the empty M3U8 import status message.</summary>
    public string M3u8ImportNoEntries { get; init; } = "";
    /// <summary>Gets the failed M3U8 import status message.</summary>
    public string M3u8ImportFailed { get; init; } = "";
    /// <summary>Gets the successful M3U8 export status message.</summary>
    public string M3u8ExportCompleted { get; init; } = "";
    /// <summary>Gets the failed M3U8 export status message.</summary>
    public string M3u8ExportFailed { get; init; } = "";
    /// <summary>Gets the Settings navigation label for the MCP server section.</summary>
    public string McpServer { get; init; } = "";
    /// <summary>Gets the message explaining how to retry a failed MCP server start.</summary>
    public string McpServerStartFailed { get; init; } = "";
    /// <summary>Gets the label for an MCP server that is currently stopped.</summary>
    public string McpServerStopped { get; init; } = "";
    /// <summary>Gets the accessible label for the now-playing artwork menu.</summary>
    public string NowPlayingCoverActions { get; init; } = "";
    /// <summary>Gets the hint text explaining what the MCP server does.</summary>
    public string McpServerHint { get; init; } = "";
    /// <summary>Gets the label for the MCP server enable checkbox.</summary>
    public string McpServerEnabled { get; init; } = "";
    /// <summary>Gets the label for the MCP server port input.</summary>
    public string McpServerPort { get; init; } = "";
    /// <summary>Gets the label for enabling MCP access from the local network.</summary>
    public string McpNetworkAccess { get; init; } = "";
    /// <summary>Gets the MCP network-access security hint.</summary>
    public string McpNetworkAccessHint { get; init; } = "";
    /// <summary>Gets the label for the MCP bearer token.</summary>
    public string McpAccessToken { get; init; } = "";
    /// <summary>Gets the watermark for the MCP bearer-token input.</summary>
    public string McpAccessTokenWatermark { get; init; } = "";
    /// <summary>Gets the label for generating a new MCP bearer token.</summary>
    public string McpGenerateToken { get; init; } = "";
    /// <summary>Gets the mobile web remote section title.</summary>
    public string MobileRemote { get; init; } = "";
    /// <summary>Gets the mobile web remote security and usage hint.</summary>
    public string MobileRemoteHint { get; init; } = "";
    /// <summary>Gets the transient browser audio output display name.</summary>
    public string BrowserAudioOutput { get; init; } = "";
    /// <summary>Gets the label for enabling the mobile web remote.</summary>
    public string MobileRemoteEnabled { get; init; } = "";
    /// <summary>Gets the mobile web remote port label.</summary>
    public string MobileRemotePort { get; init; } = "";
    /// <summary>Gets the mobile web remote token label.</summary>
    public string MobileRemoteToken { get; init; } = "";
    /// <summary>Gets the LAN address selector label.</summary>
    public string MobileRemoteNetworkAddress { get; init; } = "";
    /// <summary>Gets the QR credential and settings-save warning.</summary>
    public string MobileRemoteQrHint { get; init; } = "";
    /// <summary>Gets the integration settings section group header.</summary>
    public string Integration { get; init; } = "";
    /// <summary>Gets the sub-section header for the individual MCP tool toggles.</summary>
    public string McpToolsHeader { get; init; } = "";
    /// <summary>Gets the hint text for the MCP tool enable/disable list.</summary>
    public string McpToolsHint { get; init; } = "";
    /// <summary>Gets the web-browsing settings sub-section title.</summary>
    public string WebBrowsing { get; init; } = "";
    /// <summary>Gets the hint text explaining the web-browsing tools and safety limits.</summary>
    public string WebBrowsingHint { get; init; } = "";
    /// <summary>Gets the label for the web-browsing enable toggle.</summary>
    public string WebBrowsingEnabled { get; init; } = "";
    /// <summary>Gets the label for the SearXNG base-URL input.</summary>
    public string SearxngUrl { get; init; } = "";
    /// <summary>Gets the label for the block-private-networks toggle.</summary>
    public string WebBlockPrivate { get; init; } = "";
    /// <summary>Gets the label for the maximum search-results input.</summary>
    public string WebMaxResults { get; init; } = "";
    /// <summary>Gets the label for the request-timeout input.</summary>
    public string WebTimeoutSeconds { get; init; } = "";
    /// <summary>Gets the label for the maximum response-size input.</summary>
    public string WebMaxResponseKb { get; init; } = "";
    /// <summary>Gets the sidebar navigation label for the AI chat view.</summary>
    public string AiChat { get; init; } = "";
    /// <summary>Gets the AI chat settings section title.</summary>
    public string AiChatSettings { get; init; } = "";
    /// <summary>Gets the introductory hint shown in the AI chat settings section.</summary>
    public string AiChatHint { get; init; } = "";
    /// <summary>Gets the enable/disable checkbox label for the AI chat.</summary>
    public string AiChatEnabled { get; init; } = "";
    /// <summary>Gets the label for the OpenAI-compatible endpoint URL field.</summary>
    public string AiChatEndpointUrl { get; init; } = "";
    /// <summary>Gets the label for the API key field.</summary>
    public string AiChatApiKey { get; init; } = "";
    /// <summary>Gets the note explaining that local models do not require an API key.</summary>
    public string AiChatLocalNote { get; init; } = "";
    /// <summary>Gets the label for the model-name field.</summary>
    public string AiChatModel { get; init; } = "";
    /// <summary>Gets the label for loading models from the configured AI endpoint.</summary>
    public string AiChatLoadModels { get; init; } = "";
    /// <summary>Gets the placeholder for the list of models advertised by the endpoint.</summary>
    public string AiChatAvailableModels { get; init; } = "";
    /// <summary>Gets the label for testing the configured AI endpoint.</summary>
    public string AiChatTestConnection { get; init; } = "";
    /// <summary>Gets the status shown while the AI endpoint is being tested.</summary>
    public string AiChatConnectionTesting { get; init; } = "";
    /// <summary>Gets the status shown after models were loaded.</summary>
    public string AiChatModelsLoaded { get; init; } = "";
    /// <summary>Gets the status shown after a successful AI endpoint test.</summary>
    public string AiChatConnectionSucceeded { get; init; } = "";
    /// <summary>Gets the status shown when the AI endpoint returned no models.</summary>
    public string AiChatNoModels { get; init; } = "";
    /// <summary>Gets the status shown when the AI endpoint request failed.</summary>
    public string AiChatConnectionFailed { get; init; } = "";
    /// <summary>Gets the label for the max-tokens field.</summary>
    public string AiChatMaxTokens { get; init; } = "";
    /// <summary>Gets the watermark text shown inside the chat input box.</summary>
    public string AiChatInputPlaceholder { get; init; } = "";
    /// <summary>Gets the send button label.</summary>
    public string AiChatSend { get; init; } = "";
    /// <summary>Gets the clear-conversation button label.</summary>
    public string AiChatClear { get; init; } = "";
    /// <summary>Gets the copy-message button tooltip.</summary>
    public string AiChatCopy { get; init; } = "";
    /// <summary>Gets the message shown when AI chat is not enabled in settings.</summary>
    public string AiChatNotEnabled { get; init; } = "";
    /// <summary>Gets the message shown when the model returns no answer text.</summary>
    public string AiChatEmptyResponse { get; init; } = "";
    /// <summary>Gets the prefix shown before a tool result when the model returns no final answer.</summary>
    public string AiChatToolResultFallback { get; init; } = "";
    /// <summary>Gets the option for automatically accepting Fanart.tv artist-image results.</summary>
    public string AutoAcceptFanartTvImages { get; init; } = "";
    /// <summary>Gets the action that downloads a podcast episode for offline playback.</summary>
    public string PodcastDownload { get; init; } = "";
    /// <summary>Gets the action that removes a downloaded podcast episode.</summary>
    public string PodcastDeleteDownload { get; init; } = "";
    /// <summary>Gets the label marking a downloaded episode.</summary>
    public string PodcastDownloaded { get; init; } = "";
    /// <summary>Gets the message shown after removing a download.</summary>
    public string PodcastDownloadRemoved { get; init; } = "";
    /// <summary>Gets the message shown while an episode downloads.</summary>
    public string PodcastDownloading { get; init; } = "";
    /// <summary>Gets the message shown when a download fails.</summary>
    public string PodcastDownloadFailed { get; init; } = "";
    /// <summary>Gets the label of the podcast download cache size limit.</summary>
    public string PodcastDownloadLimit { get; init; } = "";
    /// <summary>Gets the explanation of the podcast download cache size limit.</summary>
    public string PodcastDownloadLimitHint { get; init; } = "";
    /// <summary>Gets the bulk genre input watermark.</summary>
    public string BulkGenre { get; init; } = "";
    /// <summary>Gets the bulk genre input tooltip.</summary>
    public string BulkGenreTooltip { get; init; } = "";
    /// <summary>Gets the bulk genre apply action.</summary>
    public string BulkGenreApply { get; init; } = "";
    /// <summary>Gets the bulk genre confirmation format string.</summary>
    public string BulkGenreUpdated { get; init; } = "";
    /// <summary>Gets the bulk genre partial-failure format string.</summary>
    public string BulkGenrePartiallyFailed { get; init; } = "";
    /// <summary>Gets the action that exports the current view as a PDF document.</summary>
    public string SaveAsPdf { get; init; } = "";
    /// <summary>Gets the confirmation format string after exporting the PDF.</summary>
    public string YearInReviewPdfSaved { get; init; } = "";
    /// <summary>Gets the message shown when exporting the PDF fails.</summary>
    public string YearInReviewPdfFailed { get; init; } = "";
    /// <summary>Gets the label of the Infinite Mix preset row.</summary>
    public string InfiniteMixPresets { get; init; } = "";
    /// <summary>Gets the focus preset label.</summary>
    public string InfiniteMixPresetFocus { get; init; } = "";
    /// <summary>Gets the workout preset label.</summary>
    public string InfiniteMixPresetWorkout { get; init; } = "";
    /// <summary>Gets the wind-down preset label.</summary>
    public string InfiniteMixPresetWindDown { get; init; } = "";
    /// <summary>Gets the explanation of what the presets change.</summary>
    public string InfiniteMixPresetsHint { get; init; } = "";
    /// <summary>Gets the smart-playlist editor action that opens the reference-track picker.</summary>
    public string ChooseReferenceTrack { get; init; } = "";
    /// <summary>Gets the reference-track picker search label.</summary>
    public string ReferenceTrackSearchLabel { get; init; } = "";
    /// <summary>Gets the reference-track picker search watermark.</summary>
    public string ReferenceTrackSearchWatermark { get; init; } = "";
    /// <summary>Gets the reference-track picker minimum-query hint.</summary>
    public string ReferenceTrackSearchHint { get; init; } = "";
    /// <summary>Gets the reference-track picker search-in-progress message.</summary>
    public string ReferenceTrackSearching { get; init; } = "";
    /// <summary>Gets the reference-track picker empty-result message.</summary>
    public string ReferenceTrackNotFound { get; init; } = "";
    /// <summary>Gets the reference-track picker confirmation action.</summary>
    public string UseReferenceTrack { get; init; } = "";
    /// <summary>Gets the scheduled-backup settings section label.</summary>
    public string ScheduledBackup { get; init; } = "";
    /// <summary>Gets the explanation of the scheduled-backup feature.</summary>
    public string ScheduledBackupHint { get; init; } = "";
    /// <summary>Gets the scheduled-backup enable option.</summary>
    public string ScheduledBackupEnabled { get; init; } = "";
    /// <summary>Gets the label for the backup interval in days.</summary>
    public string ScheduledBackupInterval { get; init; } = "";
    /// <summary>Gets the label for the number of retained backups.</summary>
    public string ScheduledBackupRetention { get; init; } = "";
    /// <summary>Gets the label for the backup folder.</summary>
    public string ScheduledBackupFolder { get; init; } = "";
    /// <summary>Gets the folder-picker action label.</summary>
    public string ChooseFolder { get; init; } = "";
    /// <summary>Gets the immediate-backup action label.</summary>
    public string RunBackupNow { get; init; } = "";
    /// <summary>Gets the last-backup format string.</summary>
    public string ScheduledBackupLastRun { get; init; } = "";
    /// <summary>Gets the value shown when no backup ran yet.</summary>
    public string ScheduledBackupNever { get; init; } = "";
    /// <summary>Gets the message shown while a backup is running.</summary>
    public string ScheduledBackupRunning { get; init; } = "";
    /// <summary>Gets the message shown after a backup finished.</summary>
    public string ScheduledBackupFinished { get; init; } = "";
    /// <summary>Gets the message shown when a backup fails.</summary>
    public string ScheduledBackupFailed { get; init; } = "";
    /// <summary>Gets the status-bar format string after an automatic backup.</summary>
    public string ScheduledBackupDone { get; init; } = "";
    public string VisualizerPresetFolder { get; init; } = "";
    public string VisualizerPresetFolderHint { get; init; } = "";
    public string VisualizerPresetRejected { get; init; } = "";
    public string Visualizer { get; init; } = "";
    public string VisualizerHint { get; init; } = "";
    public string VisualizerPresetLabel { get; init; } = "";
    public string VisualizerOverlayAlways { get; init; } = "";
    public string VisualizerOverlayAlwaysHint { get; init; } = "";
    public string VisualizerResolution { get; init; } = "";
    public string VisualizerResolutionHint { get; init; } = "";
    public string VisualizerFrameRate { get; init; } = "";
    public string VisualizerFrameRateHint { get; init; } = "";
    public string VisualizerAutoAdvance { get; init; } = "";
    public string VisualizerAutoAdvanceHint { get; init; } = "";
    public string VisualizerAutoAdvanceSeconds { get; init; } = "";
    /// <summary>Gets the label for the seconds a preset switch cross-fades over.</summary>
    public string VisualizerPresetBlendSeconds { get; init; } = "";
    /// <summary>Gets the explanatory text below the preset blend duration field.</summary>
    public string VisualizerPresetBlendSecondsHint { get; init; } = "";
    /// <summary>Gets the action label that opens the preset selection dialog.</summary>
    public string VisualizerSelectPresets { get; init; } = "";
    /// <summary>Gets the explanatory text below the preset selection action.</summary>
    public string VisualizerSelectPresetsHint { get; init; } = "";
    /// <summary>Gets the hint that explains where MilkDrop 2 preset collections can be obtained.</summary>
    public string VisualizerPresetDownloadHint { get; init; } = "";
    /// <summary>Gets the action label that opens the preset collection download page.</summary>
    public string VisualizerDownloadPresets { get; init; } = "";
    /// <summary>Gets the title of the preset selection dialog.</summary>
    public string VisualizerPresetSelectionTitle { get; init; } = "";
    /// <summary>Gets the hint of the preset selection dialog.</summary>
    public string VisualizerPresetSelectionHint { get; init; } = "";
    /// <summary>Gets the action that activates every preset.</summary>
    public string VisualizerPresetSelectionAll { get; init; } = "";
    /// <summary>Gets the action that deactivates every preset.</summary>
    public string VisualizerPresetSelectionNone { get; init; } = "";
    /// <summary>Gets the message shown while the preset list is being loaded.</summary>
    public string VisualizerPresetSelectionLoading { get; init; } = "";
    /// <summary>Gets the message shown when no preset was found.</summary>
    public string VisualizerPresetSelectionEmpty { get; init; } = "";
    /// <summary>Gets the format string for the active preset count.</summary>
    public string VisualizerPresetSelectionActiveCount { get; init; } = "";
    public string MaxOutputSampleRate { get; init; } = "";
    public string MaxOutputSampleRateHint { get; init; } = "";
    public string MaxOutputSampleRateAutomatic { get; init; } = "";
    public string ResumeOnThisDevice { get; init; } = "";
    public string ResumeOnThisDeviceTooltip { get; init; } = "";
    public string ResumeOnThisDeviceHint { get; init; } = "";

    /// <summary>Shown when a saved-position seek fails while playback remains active.</summary>
    public string ResumeOnThisDeviceFailed { get; init; } = "";
    /// <summary>Gets the prompt shown when no now-playing item is displayed.</summary>
    public string TransportIdleHint { get; init; } = "";
    public string TransportPrevious { get; init; } = "";
    public string TransportPlayPause { get; init; } = "";
    public string TransportNext { get; init; } = "";
    public string TransportVolume { get; init; } = "";
    public string ReduceMotion { get; init; } = "";
    public string ReduceMotionHint { get; init; } = "";
    public string ReduceMotionEnabled { get; init; } = "";
    public string BackupTarget { get; init; } = "";
    public string BackupTargetHint { get; init; } = "";
    public string BackupTargetEnabled { get; init; } = "";
    public string BackupTargetUrl { get; init; } = "";
    public string BackupTargetDirectory { get; init; } = "";
    public string BackupTargetUserName { get; init; } = "";
    public string BackupTargetPassword { get; init; } = "";
    public string BackupUploadDone { get; init; } = "";
    public string BackupUploadFailed { get; init; } = "";
    /// <summary>Gets the fullscreen karaoke feature label.</summary>
    public string Karaoke { get; init; } = "";
    /// <summary>Gets the karaoke action tooltip.</summary>
    public string KaraokeTooltip { get; init; } = "";
    /// <summary>Gets the karaoke exit hint.</summary>
    public string KaraokeExitHint { get; init; } = "";
    /// <summary>Gets the message shown when karaoke has no synchronized lyrics.</summary>
    public string KaraokeRequiresSyncedLyrics { get; init; } = "";
    /// <summary>Gets the year-in-review feature and window label.</summary>
    public string YearInReview { get; init; } = "";
    /// <summary>Gets the year-in-review headline.</summary>
    public string YearInReviewHeading { get; init; } = "";
    /// <summary>Gets the label for the total listened hours.</summary>
    public string YearInReviewHours { get; init; } = "";
    /// <summary>Gets the label for the number of days with listening.</summary>
    public string YearInReviewActiveDays { get; init; } = "";
    /// <summary>Gets the label for the monthly listening breakdown.</summary>
    public string YearInReviewMonthly { get; init; } = "";
    /// <summary>Gets the label for the leading genres.</summary>
    public string YearInReviewTopGenres { get; init; } = "";
    /// <summary>Gets the label for the leading albums.</summary>
    public string YearInReviewTopAlbums { get; init; } = "";
    /// <summary>Gets the label for the leading artists.</summary>
    public string YearInReviewTopArtists { get; init; } = "";
    /// <summary>Gets the message shown when a year has no listening history.</summary>
    public string YearInReviewEmpty { get; init; } = "";
    /// <summary>Gets the action that exports the current view as an image.</summary>
    public string SaveAsImage { get; init; } = "";
    /// <summary>Gets the confirmation format string after exporting the image.</summary>
    public string YearInReviewImageSaved { get; init; } = "";
    /// <summary>Gets the message shown when exporting the image fails.</summary>
    public string YearInReviewImageFailed { get; init; } = "";
    /// <summary>Gets the explanation of what the audio-feature analysis does and what it is used for.</summary>
    public string AnalyzeAudioFeaturesHint { get; init; } = "";
    /// <summary>Gets the action that analyzes acoustic descriptors and musical keys for the complete library.</summary>
    public string AnalyzeAudioFeatures { get; init; } = "";
    /// <summary>Gets the audio-feature analysis progress format string.</summary>
    public string AudioFeatureAnalyzing { get; init; } = "";
    /// <summary>Gets the audio-feature analysis completion format string.</summary>
    public string AudioFeatureAnalysisDone { get; init; } = "";
    /// <summary>Gets the audio-feature analysis failure format string.</summary>
    public string AudioFeatureAnalysisFailed { get; init; } = "";
    /// <summary>Gets the message naming servers without audio-feature analysis.</summary>
    public string AudioFeatureAnalysisUnsupported { get; init; } = "";
    /// <summary>Gets the label for the estimated musical key on the Camelot wheel.</summary>
    public string MusicalKey { get; init; } = "";
    /// <summary>Gets the smart-playlist editor label for the similarity reference track.</summary>
    public string SmartPlaylistSimilarityReference { get; init; } = "";
    /// <summary>Gets the smart-playlist editor action that removes the similarity reference.</summary>
    public string SmartPlaylistSimilarityClear { get; init; } = "";
    /// <summary>Gets the smart-playlist editor label for the minimum similarity score.</summary>
    public string SmartPlaylistSimilarityMinimumScore { get; init; } = "";
    /// <summary>Gets the track action that starts a curated mood/activity preset mix.</summary>
    public string PlayActivityMix { get; init; } = "";
    /// <summary>Gets the focus activity preset label.</summary>
    public string ActivityMixFocus { get; init; } = "";
    /// <summary>Gets the workout activity preset label.</summary>
    public string ActivityMixWorkout { get; init; } = "";
    /// <summary>Gets the wind-down activity preset label.</summary>
    public string ActivityMixWindDown { get; init; } = "";
    /// <summary>Gets the track action that saves a similarity smart playlist.</summary>
    public string CreateSimilarSmartPlaylist { get; init; } = "";
    /// <summary>Gets the bulk selection summary format string.</summary>
    public string BulkSelectedCount { get; init; } = "";
    /// <summary>Gets the bulk action that marks the selected tracks as favorites.</summary>
    public string BulkFavorite { get; init; } = "";
    /// <summary>Gets the bulk action that clears the favorite state of the selected tracks.</summary>
    public string BulkUnfavorite { get; init; } = "";
    /// <summary>Gets the label of the bulk personal-rating selector.</summary>
    public string BulkRating { get; init; } = "";
    /// <summary>Gets the bulk rating entry that clears the personal rating.</summary>
    public string BulkRatingNone { get; init; } = "";
    /// <summary>Gets the bulk favorite confirmation format string.</summary>
    public string BulkFavoriteUpdated { get; init; } = "";
    /// <summary>Gets the bulk rating confirmation format string.</summary>
    public string BulkRatingUpdated { get; init; } = "";
    /// <summary>Gets the bulk rating failure format string.</summary>
    public string BulkRatingPartiallyFailed { get; init; } = "";
    /// <summary>Gets the Last.fm scrobbling settings label.</summary>
    public string LastFmScrobbling { get; init; } = "";
    /// <summary>Gets the label for enabling Last.fm scrobbling.</summary>
    public string LastFmScrobblingEnabled { get; init; } = "";
    /// <summary>Gets the Last.fm API secret field label.</summary>
    public string LastFmApiSecret { get; init; } = "";
    /// <summary>Gets the Last.fm connect action label.</summary>
    public string LastFmConnect { get; init; } = "";
    /// <summary>Gets the Last.fm disconnect action label.</summary>
    public string LastFmDisconnect { get; init; } = "";
    /// <summary>Gets the connected Last.fm username status format.</summary>
    public string LastFmScrobblingConnected { get; init; } = "";
    /// <summary>Gets the not-connected Last.fm status text.</summary>
    public string LastFmScrobblingNotConnected { get; init; } = "";
    /// <summary>Gets the hint shown after opening the Last.fm authorization page.</summary>
    public string LastFmScrobblingAuthorizeHint { get; init; } = "";
    /// <summary>Gets the Last.fm connection failure message.</summary>
    public string LastFmScrobblingConnectFailed { get; init; } = "";
    /// <summary>Gets the per-server streaming-quality field label.</summary>
    public string StreamingQuality { get; init; } = "";
    /// <summary>Gets the streaming-quality option for the original stream.</summary>
    public string StreamingQualityOriginal { get; init; } = "";
    /// <summary>Gets the streaming-quality option for Opus 128 kbps.</summary>
    public string StreamingQualityOpus { get; init; } = "";
    /// <summary>Gets the streaming-quality option for AAC 192 kbps.</summary>
    public string StreamingQualityAac { get; init; } = "";
    /// <summary>Gets the streaming-loudness section label.</summary>
    public string StreamingLoudnessNormalization { get; init; } = "";
    /// <summary>Gets the label for enabling streaming loudness normalization.</summary>
    public string StreamingLoudnessNormalizationEnabled { get; init; } = "";
    /// <summary>Gets the headphone crossfeed section label.</summary>
    public string Crossfeed { get; init; } = "";
    /// <summary>Gets the label for enabling headphone crossfeed.</summary>
    public string CrossfeedEnabled { get; init; } = "";
    /// <summary>Gets the crossfeed strength field label.</summary>
    public string CrossfeedStrength { get; init; } = "";
    /// <summary>Gets the light crossfeed strength name.</summary>
    public string CrossfeedLight { get; init; } = "";
    /// <summary>Gets the medium crossfeed strength name.</summary>
    public string CrossfeedMedium { get; init; } = "";
    /// <summary>Gets the strong crossfeed strength name.</summary>
    public string CrossfeedStrong { get; init; } = "";
    /// <summary>Gets the duplicate-resolution dialog title and action label.</summary>
    public string DuplicateResolutionTitle { get; init; } = "";
    /// <summary>Gets the duplicate-resolution explanatory text.</summary>
    public string DuplicateResolutionHint { get; init; } = "";
    /// <summary>Gets the duplicate group header format (kind and file count).</summary>
    public string DuplicateResolutionGroupHeader { get; init; } = "";
    /// <summary>Gets the byte-identical duplicate group label.</summary>
    public string DuplicateResolutionExact { get; init; } = "";
    /// <summary>Gets the likely-duplicate group label.</summary>
    public string DuplicateResolutionLikely { get; init; } = "";
    /// <summary>Gets the selected-for-removal count format.</summary>
    public string DuplicateResolutionSelected { get; init; } = "";
    /// <summary>Gets the remove-from-library action label.</summary>
    public string DuplicateResolutionRemove { get; init; } = "";
    /// <summary>Gets the also-delete-files option label.</summary>
    public string DuplicateResolutionDeleteFiles { get; init; } = "";
    /// <summary>Gets the library-only removal confirmation format.</summary>
    public string DuplicateResolutionConfirmRemove { get; init; } = "";
    /// <summary>Gets the delete-files removal confirmation format.</summary>
    public string DuplicateResolutionConfirmDeleteFiles { get; init; } = "";
    /// <summary>Gets the message shown when no duplicates were found.</summary>
    public string DuplicateResolutionNoneFound { get; init; } = "";
    /// <summary>Gets the removal result format.</summary>
    public string DuplicateResolutionRemoved { get; init; } = "";
    /// <summary>Gets the localized browser music More label.</summary>
    public string BrowserMusicMore { get; init; } = "";
    /// <summary>Gets the localized browser music Format label.</summary>
    public string BrowserMusicFormat { get; init; } = "";
    /// <summary>Gets the localized browser music Original label.</summary>
    public string BrowserMusicOriginal { get; init; } = "";
    /// <summary>Gets the localized browser music DsdPcm label.</summary>
    public string BrowserMusicDsdPcm { get; init; } = "";
    /// <summary>Gets the localized browser music FormatHint label.</summary>
    public string BrowserMusicFormatHint { get; init; } = "";
}
