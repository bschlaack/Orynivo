using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Reactive;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Avalonia.Controls.Primitives;
using Avalonia.Styling;
using AvaloniaEllipse = Avalonia.Controls.Shapes.Ellipse;
using AvaloniaPath = Avalonia.Controls.Shapes.Path;
using Orynivo.Audio;
using Orynivo.Controls;
using Orynivo.Library;
using Orynivo.Localization;
using Orynivo.Streaming;
using Windows.Media;

namespace Orynivo;

/// <summary>
/// Dashboard recently added and recently played strips, media cards, calendar, and podcast info.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Builds the compact direct replay surface for the newest playable history entry.</summary>
    /// <param name="entry">Newest playable history entry, or <see langword="null"/> when none exists.</param>
    private void DashboardBuildDirectReplay(DailyHistoryEntry? entry)
    {
        if (entry is null || !IsPlayableHistoryEntry(entry))
            return;

        var row = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        var text = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Spacing = 2,
            Margin = new Thickness(12, 8, 12, 8)
        };
        text.Children.Add(new TextBlock
        {
            Text = entry.Title,
            FontSize = ResolveFontSize("FontSizeBodyStrong"),
            FontWeight = FontWeight.SemiBold,
            Foreground = FindResource<IBrush>("AppPrimaryTextBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1
        });
        if (!string.IsNullOrWhiteSpace(entry.Artist))
            text.Children.Add(new TextBlock
            {
                Text = entry.Artist,
                FontSize = ResolveFontSize("FontSizeMeta"),
                Foreground = FindResource<IBrush>("AppSecondaryTextBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxLines = 1
            });
        row.Children.Add(text);

        var replayLabel = LocalizationManager.Current.DashboardReplay;
        var play = DashboardHeroButton(replayLabel, primary: true);
        play.VerticalAlignment = VerticalAlignment.Center;
        play.Margin = new Thickness(8, 6, 10, 6);
        AutomationProperties.SetName(play, $"{replayLabel}. {entry.Title}");
        play.Click += async (_, e) =>
        {
            e.Handled = true;
            await PlayHistoryEntryInPlaceAsync(entry);
        };
        Grid.SetColumn(play, 1);
        row.Children.Add(play);

        var surface = new Border
        {
            Background = FindResource<IBrush>("AppSurfaceBrush"),
            CornerRadius = new CornerRadius(10),
            Child = row
        };
        surface.Classes.Add("motionCard");
        DashboardPanel.Children.Add(surface);
    }

    private void DashboardBuildRecentAlbums(List<DashboardAlbum> albums)
        => DashboardPanel.Children.Add(DashboardCreateRecentAlbumsStrip(albums));

    private ScrollViewer DashboardCreateRecentAlbumsStrip(List<DashboardAlbum> albums)
    {
        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility   = ScrollBarVisibility.Disabled,
            AllowAutoHide = false,
            Margin = new Thickness(0, 0, 0, 4)
        };

        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        var template = FindResource<IDataTemplate>("AlbumArtworkCardTemplate");
        if (template is not null)
            foreach (var album in albums)
                panel.Children.Add(BuildRecentAlbumCard(album, template));

        scroll.Content = panel;
        return scroll;
    }

    /// <summary>Builds stable album content with an independently refreshed history host.</summary>
    /// <param name="recentlyPlayed">Recent distinct playback entries.</param>
    /// <param name="recentThumbs">Local history thumbnail paths.</param>
    /// <param name="recentFavorites">Favorite local history track identities.</param>
    /// <param name="recentAlbums">Recent albums retained during history refreshes.</param>
    private void DashboardBuildMediaOverview(
        List<DailyHistoryEntry> recentlyPlayed,
        Dictionary<long, string> recentThumbs,
        HashSet<long> recentFavorites,
        List<DashboardAlbum> recentAlbums)
    {
        var albumDensityUpdates = new List<Action>();
        var historyDensityUpdates = new List<Action>();
        void RegisterCards(Control strip, List<Action> updates)
        {
            if (strip is ScrollViewer { Content: StackPanel cards })
                foreach (var card in cards.Children)
                    updates.Add(DashboardCreateMediaCardDensityUpdate(card));
        }
        _dashboardMediaDensityUpdate = () =>
        {
            foreach (var update in albumDensityUpdates) update();
            foreach (var update in historyDensityUpdates) update();
        };
        var albumsContent = recentAlbums.Count == 0
            ? DashboardNoDataText()
            : DashboardCreateRecentAlbumsStrip(recentAlbums);
        RegisterCards(albumsContent, albumDensityUpdates);
        var albumsCard = DashboardBuildMediaSectionCard(
            LocalizationManager.Current.RecentAlbums,
            () => _ = ShowAllRecentAlbumsAsync(),
            albumsContent,
            albumsContent as ScrollViewer, densityUpdates: albumDensityUpdates);

        var grid = new Grid();
        var historyHost = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch
        };
        grid.Children.Add(historyHost);
        grid.Children.Add(albumsCard);
        DashboardPanel.Children.Add(grid);

        var historyRefreshPending = false;
        string? historyFingerprint = null;
        ScrollViewer? historyCarousel = null;
        historyHost.LostFocus += (_, _) =>
        {
            if (!historyRefreshPending) return;
            historyRefreshPending = false;
            Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = RefreshOpenDashboardHistoryAsync());
        };

        void UpdateHistory(List<DailyHistoryEntry> entries,
            Dictionary<long, string> thumbs, HashSet<long> favorites)
        {
            var fingerprint = ViewPreviewStore.Fingerprint(new { entries, thumbs, favorites });
            if (historyFingerprint == fingerprint) return;
            if (TopLevel.GetTopLevel(historyHost)?.FocusManager?.GetFocusedElement() is Control focused &&
                (ReferenceEquals(focused, historyHost) || historyHost.IsVisualAncestorOf(focused)))
            {
                // Leave the active replay control alive until keyboard focus moves away.
                historyRefreshPending = true;
                return;
            }
            historyFingerprint = fingerprint;
            var offset = DashboardScrollViewer.Offset;
            var carouselOffset = historyCarousel?.Offset ?? default;
            var hasHistory = entries.Count > 0;
            grid.ColumnDefinitions.Clear();
            grid.RowDefinitions.Clear();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (hasHistory)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            else
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            }
            Grid.SetColumn(albumsCard, hasHistory ? 2 : 0);
            Grid.SetRow(albumsCard, hasHistory ? 0 : 1);
            Control content = hasHistory
                ? DashboardCreateRecentlyPlayedStrip(entries, thumbs, favorites)
                : new TextBlock
                {
                    Text = LocalizationManager.Current.DashboardRecentlyPlayedEmpty,
                    FontSize = ResolveFontSize("FontSizeMeta"),
                    Foreground = FindResource<IBrush>("AppSecondaryTextBrush"),
                    TextWrapping = TextWrapping.Wrap
                };
            historyDensityUpdates.Clear();
            RegisterCards(content, historyDensityUpdates);
            _dashboardMediaDensityUpdate?.Invoke();
            historyCarousel = content as ScrollViewer;
            historyHost.Content = DashboardBuildMediaSectionCard(
                LocalizationManager.Current.RecentlyPlayed,
                hasHistory ? () => _ = ShowAllRecentlyPlayedAsync() : null,
                content, content as ScrollViewer, densityUpdates: historyDensityUpdates);
            var version = _dashboardBuildVersion;
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (version == _dashboardBuildVersion && historyFingerprint == fingerprint &&
                    _currentTopLevelTag == "Dashboard" && DashboardScrollViewer.IsVisible &&
                    ReferenceEquals(_dashboardUpdateHistory, (Action<List<DailyHistoryEntry>, Dictionary<long, string>, HashSet<long>>)UpdateHistory))
                {
                    DashboardScrollViewer.Offset = offset;
                    if (historyCarousel is not null) historyCarousel.Offset = carouselOffset;
                }
            }, Avalonia.Threading.DispatcherPriority.Loaded);
            // Retain current inputs for a later resize or language change.
            var inputs = new
            {
                history = (Entries: entries, Thumbs: thumbs, FavoriteTrackIds: favorites),
                Albums = DashboardAlbumDisplayInputs(recentAlbums)
            };
            _dashboardSectionInputs[DashboardMediaSection] = inputs;
            _dashboardSectionFingerprints[DashboardMediaSection] = DashboardSectionFingerprint(inputs);
            _dashboardSectionBuilders[DashboardMediaSection] = () =>
                DashboardBuildMediaOverview(entries, thumbs, favorites, recentAlbums);
        }
        UpdateHistory(recentlyPlayed, recentThumbs, recentFavorites);
        _dashboardUpdateHistory = UpdateHistory;
    }

    /// <summary>Retains the in-place density update for the visible Dashboard media strips.</summary>
    private Action? _dashboardMediaDensityUpdate;

    /// <summary>
    /// Adapts an existing media card without replacing its interactive controls,
    /// keeping album metadata and source actions beside the cover in short viewports.
    /// </summary>
    /// <param name="control">Realized album or playback-history card.</param>
    /// <returns>An action that restores the wide layout or applies the compact layout.</returns>
    private Action DashboardCreateMediaCardDensityUpdate(Control control)
    {
        if (control is not Border { Child: StackPanel stack } card ||
            stack.Children.FirstOrDefault() is not Border artwork)
            return () => { };
        // Album metadata shares one line in the short layout so its source and
        // favorite controls fit beside the cover above the transport.
        var albumTitle = stack.Children.ElementAtOrDefault(1) as Button;
        var albumArtist = stack.Children.ElementAtOrDefault(2) as Button;
        var albumYear = stack.Children.ElementAtOrDefault(3) as TextBlock;
        var albumMargins = stack.Children.Select(child => (Child: child, child.Margin)).ToArray();
        var albumDetails = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };
        var originalMinimumHeight = card.MinHeight;
        var originalMargin = card.Margin;
        var originalPadding = card.Padding;
        var coverActions = artwork.GetVisualDescendants().OfType<Button>()
            .Where(button => button.Width > 64)
            .Select(button => (Button: button, button.Width, button.Height, button.MinHeight, button.ContentTemplate))
            .ToArray();
        var originalArtworkWidth = artwork.Width;
        var originalArtworkHeight = artwork.Height;
        var imageSizes = artwork.GetVisualDescendants().OfType<Image>()
            .Select(image => (Image: image, image.Width, image.Height)).ToArray();
        var compactLayout = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("64,*"),
            ColumnSpacing = 8
        };
        var compact = false;
        void ApplyDensity()
        {
            var nextCompact = DashboardScrollViewer.Bounds.Height is > 0 and < 510;
            if (nextCompact == compact) return;
            compact = nextCompact;
            card.Child = null;
            if (compact)
            {
                stack.Children.Remove(artwork);
                if (albumTitle is not null && albumArtist is not null && albumYear is not null)
                {
                    albumTitle.Margin = default;
                    stack.Children.Remove(albumArtist);
                    stack.Children.Remove(albumYear);
                    albumArtist.Margin = default;
                    albumYear.Margin = new Thickness(4, 0, 0, 0);
                    Grid.SetColumn(albumYear, 1);
                    albumDetails.Children.Add(albumArtist);
                    albumDetails.Children.Add(albumYear);
                    stack.Children.Insert(1, albumDetails);
                }
                artwork.Width = artwork.Height = 64;
                artwork.VerticalAlignment = VerticalAlignment.Top;
                foreach (var image in imageSizes)
                    image.Image.Width = image.Image.Height = 64;
                Grid.SetColumn(stack, 1);
                compactLayout.Children.Add(artwork);
                compactLayout.Children.Add(stack);
                card.MinHeight = 0;
                card.Margin = new Thickness(2);
                card.Padding = new Thickness(6);
                foreach (var action in coverActions)
                {
                    action.Button.Width = 64;
                    action.Button.Height = double.NaN;
                    action.Button.MinHeight = 28;
                    action.Button.ContentTemplate = new FuncDataTemplate<object>((value, _) => new TextBlock
                    {
                        Text = value?.ToString(),
                        TextWrapping = TextWrapping.Wrap,
                        TextAlignment = TextAlignment.Center,
                        MaxWidth = 60
                    });
                }
                card.Child = compactLayout;
            }
            else
            {
                compactLayout.Children.Clear();
                if (albumDetails.Children.Count > 0)
                {
                    stack.Children.Remove(albumDetails);
                    albumDetails.Children.Clear();
                    stack.Children.Insert(1, albumArtist!);
                    stack.Children.Insert(2, albumYear!);
                    foreach (var original in albumMargins)
                        original.Child.Margin = original.Margin;
                }
                artwork.Width = originalArtworkWidth;
                artwork.Height = originalArtworkHeight;
                artwork.VerticalAlignment = VerticalAlignment.Stretch;
                foreach (var image in imageSizes)
                {
                    image.Image.Width = image.Width;
                    image.Image.Height = image.Height;
                }
                stack.Children.Insert(0, artwork);
                card.MinHeight = originalMinimumHeight;
                card.Margin = originalMargin;
                card.Padding = originalPadding;
                foreach (var action in coverActions)
                {
                    action.Button.Width = action.Width;
                    action.Button.Height = action.Height;
                    action.Button.MinHeight = action.MinHeight;
                    action.Button.ContentTemplate = action.ContentTemplate;
                }
                card.Child = stack;
            }
        }
        ApplyDensity();
        return ApplyDensity;
    }

    /// <summary>Builds a titled media surface whose actions move below headings when space is limited.</summary>
    /// <param name="title">Localized section heading.</param>
    /// <param name="showAllAction">Optional action opening the complete section.</param>
    /// <param name="content">Section content retained below its heading.</param>
    /// <param name="carousel">Optional horizontally scrolling media strip.</param>
    /// <param name="headerContent">Optional replacement for the Show all action.</param>
    /// <param name="densityUpdates">Optional owner of responsive header callbacks.</param>
    /// <returns>The media surface with its retained controls.</returns>
    private Border DashboardBuildMediaSectionCard(
        string title,
        Action? showAllAction,
        Control content,
        ScrollViewer? carousel = null,
        Control? headerContent = null,
        List<Action>? densityUpdates = null)
    {
        Action? refreshCarouselButtons = null;
        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var header = new Grid { Margin = new Thickness(2, 0, 2, 10) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        header.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var heading = new TextBlock
        {
            Text = title,
            FontSize = ResolveFontSize("FontSizeBodyStrong"),
            FontWeight = FontWeight.SemiBold,
            Foreground = FindResource<IBrush>("AppPrimaryTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        header.Children.Add(heading);
        if (carousel is not null)
        {
            var previous = DashboardCreateCarouselButton(forward: false, title);
            var next = DashboardCreateCarouselButton(forward: true, title);
            var isAnimating = false;
            previous.IsEnabled = false;
            next.IsEnabled = false;

            void UpdateButtons()
            {
                if (isAnimating) return;
                var compactHeader = densityUpdates is not null &&
                    DashboardScrollViewer.Bounds.Height is > 0 and < 510;
                previous.IsVisible = next.IsVisible = !compactHeader ||
                    carousel.Extent.Width > carousel.Viewport.Width + 1;
                var canGoBack = carousel.Offset.X > 1;
                var canGoForward = carousel.Offset.X + carousel.Viewport.Width < carousel.Extent.Width - 1;
                if (previous.IsFocused && !canGoBack && canGoForward)
                {
                    next.IsEnabled = true;
                    next.Focus(NavigationMethod.Directional);
                }
                else if (next.IsFocused && !canGoForward && canGoBack)
                {
                    previous.IsEnabled = true;
                    previous.Focus(NavigationMethod.Directional);
                }
                previous.IsEnabled = canGoBack;
                next.IsEnabled = canGoForward;
                previous.Opacity = previous.IsEnabled ? 0.92 : 0.35;
                next.Opacity = next.IsEnabled ? 0.92 : 0.35;
            }

            async Task MoveAsync(double direction, RoutedEventArgs e)
            {
                e.Handled = true;
                if (isAnimating) return;
                isAnimating = true;
                try { await DashboardScrollCarouselAsync(carousel, direction); }
                finally
                {
                    isAnimating = false;
                    UpdateButtons();
                }
            }
            previous.Click += async (_, e) => await MoveAsync(-1, e);
            next.Click += async (_, e) => await MoveAsync(1, e);
            refreshCarouselButtons = UpdateButtons;
            carousel.ScrollChanged += (_, _) => UpdateButtons();
            carousel.SizeChanged += (_, _) => UpdateButtons();
            Grid.SetColumn(previous, 1);
            Grid.SetColumn(next, 2);
            header.Children.Add(previous);
            header.Children.Add(next);
        }

        if (headerContent is not null)
        {
            Grid.SetColumn(headerContent, 3);
            header.Children.Add(headerContent);
        }
        else if (showAllAction is not null)
        {
            var showAll = new Button
            {
                Content = LocalizationManager.Current.ShowAll,
                FontSize = ResolveFontSize("FontSizeCaption"),
                FontWeight = FontWeight.SemiBold,
                Foreground = FindResource<IBrush>("AppAccentBrush"),
                Theme = FindResource<ControlTheme>("EntityLinkButtonTheme"),
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(10, 0, 0, 0),
                RenderTransform = new TranslateTransform(0, 2)
            };
            showAll.Click += (_, e) => { e.Handled = true; showAllAction(); };
            Grid.SetColumn(showAll, 3);
            header.Children.Add(showAll);
        }
        layout.Children.Add(header);
        Grid.SetRow(content, 1);
        layout.Children.Add(content);
        var section = new Border
        {
            Padding = new Thickness(12, 12, 12, 10),
            Background = FindResource<IBrush>("AppSurfaceBrush"),
            BorderBrush = FindResource<IBrush>("AppGridLineBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Child = layout
        };
        void UpdateHeaderLayout()
        {
            if (header.Bounds.Width <= 0) return;
            var titleMeasure = new TextBlock
            {
                Text = title,
                FontFamily = heading.FontFamily,
                FontSize = heading.FontSize,
                FontWeight = heading.FontWeight
            };
            titleMeasure.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var actionWidth = header.Children
                .Where(child => !ReferenceEquals(child, heading) && child.IsVisible)
                .Sum(child => child is WrapPanel wrap
                    ? wrap.Children.Sum(item => item.DesiredSize.Width) +
                      Math.Max(0, wrap.Children.Count - 1) * wrap.ItemSpacing
                    : child.DesiredSize.Width);
            var separateHeading = titleMeasure.DesiredSize.Width + actionWidth + 12 > header.Bounds.Width;
            Grid.SetColumnSpan(heading, separateHeading ? 4 : 1);
            foreach (var action in header.Children.Where(child => !ReferenceEquals(child, heading)))
                Grid.SetRow(action, separateHeading ? 1 : 0);
            if (headerContent is WrapPanel)
            {
                Grid.SetColumn(headerContent, separateHeading ? 0 : 3);
                Grid.SetColumnSpan(headerContent, separateHeading ? 4 : 1);
            }
        }
        header.SizeChanged += (_, _) => UpdateHeaderLayout();
        void UpdateHeaderDensity()
        {
            var compactHeader = DashboardScrollViewer.Bounds.Height is > 0 and < 510;
            header.Margin = new Thickness(2, 0, 2, compactHeader ? 4 : 10);
            section.Padding = compactHeader
                ? new Thickness(8, 6, 8, 6) : new Thickness(12, 12, 12, 10);
            refreshCarouselButtons?.Invoke();
            UpdateHeaderLayout();
        }
        if (densityUpdates is not null)
        {
            densityUpdates.Add(UpdateHeaderDensity);
            UpdateHeaderDensity();
        }
        return section;
    }

    /// <summary>
    /// Builds one recently added album card from the shared album artwork template,
    /// so it looks and behaves exactly like the normal Albums artwork view
    /// (cover change, favorite toggle, and in-library navigation).
    /// </summary>
    /// <param name="album">The recently added album to render.</param>
    /// <param name="template">The shared album artwork card template.</param>
    /// <returns>The realised card control bound to a backing <see cref="ContentRow"/>.</returns>
    private Control BuildRecentAlbumCard(DashboardAlbum album, IDataTemplate template)
    {
        var row = BuildRecentAlbumRow(album);
        var control = template.Build(row) ?? new Border();
        control.DataContext = row;
        control.DoubleTapped += RecentAlbumCard_OnDoubleTapped;
        QueueArtworkHydration(row);
        return control;
    }

    /// <summary>Maps a dashboard album to a <see cref="ContentRow"/> for the shared artwork card.</summary>
    /// <param name="album">The dashboard album.</param>
    /// <returns>A content row ready for background artwork hydration.</returns>
    private ContentRow BuildRecentAlbumRow(DashboardAlbum album)
    {
        var isRemote = album.Server is not null;
        var parts = album.LogicalAlbumParts;
        var isUnified = parts?
            .Select(part => part.Server?.Id ?? LocalSourceKey)
            .Distinct(StringComparer.Ordinal)
            .Skip(1)
            .Any() == true;
        return new ContentRow
        {
            Id = album.Id,
            AlbumId = album.Id,
            LogicalAlbumIds = album.LogicalAlbumIds,
            LogicalAlbumParts = parts,
            ArtistId = album.ArtistId,
            Title = string.IsNullOrWhiteSpace(album.Title) ? LocalizationManager.Current.Unknown : album.Title,
            Artist = string.IsNullOrWhiteSpace(album.Artist) ? null : album.Artist,
            ArtworkPath = album.ArtworkPath,
            IsFavorite = album.IsFavorite,
            EntityType = isUnified ? "UnifiedAlbum" : isRemote ? "OrynivoAlbum" : "Album",
            ExternalId = isRemote ? album.Id.ToString(CultureInfo.InvariantCulture) : null,
            OrynivoServer = album.Server,
            FilePath = ""
        };
    }

    /// <summary>Opens a recently added album card on double-click, staying in its own library.</summary>
    /// <param name="sender">The tapped card control.</param>
    /// <param name="e">The tap event data.</param>
    private async void RecentAlbumCard_OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        // Buttons inside the card (title/artist links, favorite, cover) handle
        // their own clicks; ignore double-taps that land on them.
        if (FindAncestor<Button>(e.Source as Visual) is not null)
            return;
        if (sender is not Control { DataContext: ContentRow { Id: long albumId } row })
            return;

        if (row.EntityType == "UnifiedAlbum")
        {
            await OpenLogicalAlbumTracksAsync(row);
        }
        else if (row.EntityType == "OrynivoAlbum")
        {
            _activeArtistFilterId = null;
            _activeArtistFilterName = null;
            _activeOrynivoServer = row.OrynivoServer;
            await OpenOrynivoAlbumTracksAsync(row);
        }
        else
        {
            await ShowAlbumTracksAsync(
                albumId,
                row.Title ?? LocalizationManager.Current.Unknown,
                logicalAlbumIds: row.LogicalAlbumIds);
        }
    }

    /// <summary>Builds the horizontal "recently played" strip of compact history cards.</summary>
    /// <param name="entries">Recent, de-duplicated playback-history entries.</param>
    /// <param name="thumbs">Local album thumbnail paths keyed by album identifier.</param>
    private void DashboardBuildRecentlyPlayed(
        List<DailyHistoryEntry> entries,
        Dictionary<long, string> thumbs,
        HashSet<long> favoriteTrackIds)
        => DashboardPanel.Children.Add(DashboardCreateRecentlyPlayedStrip(entries, thumbs, favoriteTrackIds));

    private ScrollViewer DashboardCreateRecentlyPlayedStrip(
        List<DailyHistoryEntry> entries,
        Dictionary<long, string> thumbs,
        HashSet<long> favoriteTrackIds)
    {
        var scroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility   = ScrollBarVisibility.Disabled,
            AllowAutoHide = false,
            Margin = new Thickness(0, 0, 0, 4)
        };
        var panel = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var entry in entries)
            panel.Children.Add(BuildRecentlyPlayedCard(entry, thumbs, favoriteTrackIds));
        scroll.Content = panel;
        return scroll;
    }

    private async Task DashboardScrollCarouselAsync(ScrollViewer scroll, double direction)
    {
        var start = scroll.Offset.X;
        var step = Math.Max(180, scroll.Viewport.Width * 0.8);
        var maximum = Math.Max(0, scroll.Extent.Width - scroll.Viewport.Width);
        var target = Math.Clamp(start + direction * step, 0, maximum);
        var frameCount = MotionPreferences.ResolveStepCount(_settings.ReduceMotion, 12);
        if (frameCount <= 1)
        {
            scroll.Offset = new Vector(target, scroll.Offset.Y);
            return;
        }
        for (var frame = 1; frame <= frameCount; frame++)
        {
            var progress = frame / (double)frameCount;
            var eased = 1 - Math.Pow(1 - progress, 3);
            scroll.Offset = new Vector(start + (target - start) * eased, scroll.Offset.Y);
            await Task.Delay(16);
        }
    }

    /// <summary>
    /// Resolves aggregate counts from every reachable Orynivo Server. New servers provide
    /// track and album totals through a compact summary endpoint; older servers fall back to
    /// their lightweight facet and album lists. Only profile favorite IDs are resolved.
    /// Artist names are retained to unify local and remote identities using the same
    /// comparison key as the Artists view.
    /// </summary>
    /// <returns>Combined remote counts and normalized artist identity keys.</returns>
    private async Task<(int AlbumCount, int TrackCount, int FavoriteCount, HashSet<string> ArtistKeys)>
        ResolveDashboardRemoteLibrarySummaryAsync(DashboardBuildMetrics? metrics = null)
    {
        var tasks = (_settings.OrynivoServers ?? [])
            .Select(async server =>
            {
                var serverTimer = Stopwatch.StartNew();
                try
                {
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                    var summaryTask = _orynivoClient.GetLibrarySummaryAsync(server, timeout.Token);
                    var artistsTask = _orynivoClient.GetArtistsAsync(server, timeout.Token);
                    var favoriteIds = GetOrynivoFavoriteTrackIds(server).Distinct().ToArray();
                    var favoritesTask = _orynivoClient.GetTracksByIdsAsync(server, favoriteIds, timeout.Token);

                    await Task.WhenAll(summaryTask, artistsTask, favoritesTask);
                    var summary = await summaryTask;
                    var albumCount = summary?.AlbumCount;
                    var trackCount = summary?.TrackCount;
                    if (summary is null)
                    {
                        var albumsTask = _orynivoClient.GetAlbumsAsync(server, timeout.Token);
                        var facetsTask = _orynivoClient.GetTrackFacetsAsync(server, timeout.Token);
                        await Task.WhenAll(albumsTask, facetsTask);
                        albumCount = (await albumsTask).Count;
                        trackCount = (await facetsTask).Count;
                    }

                    var artists = await artistsTask;
                    var favorites = await favoritesTask;
                    var result = (
                        AlbumCount: albumCount.GetValueOrDefault(),
                        TrackCount: trackCount.GetValueOrDefault(),
                        FavoriteCount: favorites.Select(track => track.Id).Distinct().Count(),
                        ArtistKeys: artists
                            .Select(artist => ArtistNameNormalizer.CreateComparisonKey(artist.Name))
                            .ToHashSet(StringComparer.Ordinal));
                    metrics?.Record("library-remote-server", serverTimer.ElapsedMilliseconds);
                    return result;
                }
                catch
                {
                    // Unified library views also omit a server that cannot resolve its rows.
                    metrics?.Record("library-remote-server", serverTimer.ElapsedMilliseconds);
                    return (
                        AlbumCount: 0,
                        TrackCount: 0,
                        FavoriteCount: 0,
                        ArtistKeys: new HashSet<string>(StringComparer.Ordinal));
                }
            });
        var summaries = await Task.WhenAll(tasks);
        var artistKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var summary in summaries)
            artistKeys.UnionWith(summary.ArtistKeys);
        return (
            summaries.Sum(summary => summary.AlbumCount),
            summaries.Sum(summary => summary.TrackCount),
            summaries.Sum(summary => summary.FavoriteCount),
            artistKeys);
    }

    private Button DashboardCreateCarouselButton(bool forward, string sectionTitle)
    {
        var button = CreateCalNavButton(string.Empty);
        var label = string.Format(
            forward ? LocalizationManager.Current.DashboardCarouselNext : LocalizationManager.Current.DashboardCarouselPrevious,
            sectionTitle);
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
        button.Width = 26;
        button.Height = 26;
        button.Margin = new Thickness(2, 0);
        button.VerticalAlignment = VerticalAlignment.Center;
        button.Opacity = 0.92;
        button.Content = new AvaloniaPath
        {
            Width = 7,
            Height = 12,
            Stretch = Stretch.Fill,
            Data = Geometry.Parse(forward ? "M 0 0 L 7 6 L 0 12" : "M 7 0 L 0 6 L 7 12"),
            Stroke = FindResource<IBrush>("AppPrimaryTextBrush"),
            StrokeThickness = 1.8,
            StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round
        };
        return button;
    }

    /// <summary>Builds a compact recently played card for the dashboard strip or full-page history grid.</summary>
    /// <param name="entry">Playback-history entry to render.</param>
    /// <param name="thumbs">Local album thumbnail paths keyed by album identifier.</param>
    /// <param name="favoriteTrackIds">Local favorite track identifiers.</param>
    /// <param name="expandedSpacing">Whether to use the roomier spacing needed by the full-page grid.</param>
    /// <returns>The card control.</returns>
    private Control BuildRecentlyPlayedCard(
        DailyHistoryEntry entry,
        Dictionary<long, string> thumbs,
        HashSet<long> favoriteTrackIds,
        bool expandedSpacing = false)
    {
        const double artSize = 160;
        var playable = IsPlayableHistoryEntry(entry);
        var isRemote = TryGetOrynivoHistoryTarget(entry, out var favoriteServer, out var favoriteRemoteTrackId);
        var isPlex = entry.ExternalId?.StartsWith("plex:", StringComparison.OrdinalIgnoreCase) == true;
        var sourceBadge = isRemote ? "OS" : isPlex ? "P" : "L";
        var initiallyFavorite = isRemote
            ? IsOrynivoFavorite(favoriteServer, "Track", favoriteRemoteTrackId)
            : entry.TrackId is long localTrackId && favoriteTrackIds.Contains(localTrackId);
        var card = new Border
        {
            Width           = 180,
            MinHeight       = 296,
            Margin          = expandedSpacing
                ? new Thickness(8, 0, 12, 20)
                : new Thickness(8),
            Padding         = new Thickness(10),
            Background      = FindResource<IBrush>("AppSurfaceBrush"),
            CornerRadius    = new CornerRadius(12),
            Cursor          = new Cursor(playable ? StandardCursorType.Hand : StandardCursorType.Arrow)
        };
        card.Classes.Add("motionCard");

        var stack = new StackPanel { Spacing = 4 };

        var artHost = new Border
        {
            Width        = artSize,
            Height       = artSize,
            Background   = FindResource<IBrush>("AppArtworkPlaceholderBrush"),
            CornerRadius = new CornerRadius(9),
            ClipToBounds = true
        };
        var artContent = new Grid();
        Button? playButton = null;

        // Initials placeholder as the base layer; a thumbnail (decoded off the UI
        // thread) is layered on top when available so 200 cards build without a hitch.
        var initialsAvatar = new Orynivo.Controls.InitialsAvatar
        {
            DisplayName = string.IsNullOrWhiteSpace(entry.Title) ? entry.Artist : entry.Title,
            FontSize    = 30,
            IsHitTestVisible = false
        };
        artContent.Children.Add(initialsAvatar);

        string? thumbPath = entry.AlbumId is long albumId && thumbs.TryGetValue(albumId, out var path) ? path : null;
        if (!string.IsNullOrEmpty(thumbPath))
        {
            var thumbImage = new Image
            {
                Width   = artSize,
                Height  = artSize,
                Stretch = Stretch.UniformToFill,
                IsHitTestVisible = false
            };
            artContent.Children.Add(thumbImage);
            _ = LoadDashboardLocalArtworkAsync(thumbImage, thumbPath);
        }
        else if (TryGetOrynivoHistoryTarget(entry, out var server, out var trackId))
        {
            var thumbImage = new Image
            {
                Width   = artSize,
                Height  = artSize,
                Stretch = Stretch.UniformToFill,
                IsHitTestVisible = false
            };
            artContent.Children.Add(thumbImage);
            _ = LoadDashboardRemoteArtworkAsync(
                thumbImage,
                OrynivoServerClient.GetTrackArtworkUrl(server, trackId, 320));
        }

        // Keep one persistent, keyboard-accessible play action over the artwork.
        // Its fixed hit target works with both cover art and the initials placeholder.
        var playFocusFrame = new Border
        {
            Width              = 44,
            Height             = 44,
            ZIndex             = 10,
            Margin             = new Thickness(0, 0, 8, 8),
            Padding            = new Thickness(2),
            BorderThickness    = new Thickness(1),
            BorderBrush        = Brushes.Transparent,
            Background         = FindResource<IBrush>("AppSurfaceBrush"),
            CornerRadius       = new CornerRadius(24),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsVisible = playable
        };
        if (playable)
        {
            playButton = new Button
            {
                Content = "▶",
                Width = 38,
                Height = 38,
                MinWidth = 0,
                MinHeight = 0,
                Padding = new Thickness(0),
                Theme = FindResource<ControlTheme>("TransportBtnTheme"),
                Cursor = new Cursor(StandardCursorType.Hand)
            };
            AutomationProperties.SetName(playButton, FormatRecentlyPlayedPlayName(entry.Title));
            playButton.Click += async (_, e) =>
            {
                e.Handled = true;
                await PlayHistoryEntryInPlaceAsync(entry);
            };
            playButton.GotFocus += (_, _) =>
            {
                playFocusFrame.BorderBrush = FindResource<IBrush>("AppAccentBrush");
                playFocusFrame.Background = FindResource<IBrush>("AppAccentSoftBrush");
            };
            playButton.LostFocus += (_, _) =>
            {
                playFocusFrame.BorderBrush = Brushes.Transparent;
                playFocusFrame.Background = FindResource<IBrush>("AppSurfaceBrush");
            };
            playFocusFrame.Child = playButton;
            artContent.Children.Add(playFocusFrame);
        }

        artHost.Child = artContent;
        stack.Children.Add(artHost);

        var titleBlock = new TextBlock
        {
            Text              = entry.Title,
            FontSize          = ResolveFontSize("FontSizeCaption"),
            FontWeight        = FontWeight.SemiBold,
            Foreground        = FindResource<IBrush>("AppPrimaryTextBrush"),
            TextTrimming      = TextTrimming.CharacterEllipsis,
            MaxLines          = 1,
            Margin            = new Thickness(2, 2, 2, 0)
        };
        stack.Children.Add(titleBlock);

        var artistButton = new Button
        {
            Content = entry.Artist,
            FontSize = ResolveFontSize("FontSizeMeta"),
            Foreground = FindResource<IBrush>("AppSecondaryTextBrush"),
            Theme = FindResource<ControlTheme>("EntityLinkButtonTheme"),
            HorizontalAlignment = HorizontalAlignment.Left,
            MaxWidth = artSize,
            Margin = new Thickness(2, 0, 2, 0),
            IsVisible = CanOpenHistoryArtist(entry)
        };
        artistButton.Click += async (_, e) =>
        {
            e.Handled = true;
            await OpenHistoryArtistAsync(entry);
        };
        var artistBlock = new TextBlock
        {
            Text         = entry.Artist,
            FontSize     = ResolveFontSize("FontSizeMeta"),
            Foreground   = FindResource<IBrush>("AppSecondaryTextBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines     = 1,
            Margin       = new Thickness(2, 0, 2, 0),
            IsVisible    = !string.IsNullOrWhiteSpace(entry.Artist) && !artistButton.IsVisible
        };
        stack.Children.Add(artistButton);
        stack.Children.Add(artistBlock);

        var albumButton = new Button
        {
            Content = entry.Album,
            FontSize = ResolveFontSize("FontSizeMeta"),
            Foreground = FindResource<IBrush>("AppSecondaryTextBrush"),
            Theme = FindResource<ControlTheme>("EntityLinkButtonTheme"),
            HorizontalAlignment = HorizontalAlignment.Left,
            MaxWidth = artSize,
            Margin = new Thickness(2, 0, 2, 0),
            IsVisible = CanOpenHistoryAlbum(entry)
        };
        ToolTip.SetTip(albumButton, entry.Album);
        albumButton.Click += async (_, e) =>
        {
            e.Handled = true;
            await OpenHistoryAlbumAsync(entry);
        };
        var albumBlock = new TextBlock
        {
            Text = entry.Album,
            FontSize = ResolveFontSize("FontSizeMeta"),
            Foreground = FindResource<IBrush>("AppSecondaryTextBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1,
            Margin = new Thickness(2, 0, 2, 0),
            IsVisible = !string.IsNullOrWhiteSpace(entry.Album) && !albumButton.IsVisible
        };
        ToolTip.SetTip(albumBlock, entry.Album);
        stack.Children.Add(albumButton);
        stack.Children.Add(albumBlock);

        var footer = new Grid { Margin = new Thickness(0, 3, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var favoriteButton = new ToggleButton
        {
            IsChecked = initiallyFavorite,
            Width = 28,
            Height = 24,
            HorizontalAlignment = HorizontalAlignment.Left,
            Theme = FindResource<ControlTheme>("DashboardFavoriteButtonTheme"),
            Cursor = new Cursor(StandardCursorType.Hand),
            IsEnabled = !isPlex && (isRemote || entry.TrackId.HasValue)
        };
        favoriteButton.Classes.Add("trackFavoriteAction");
        void UpdateFavoriteName()
        {
            var action = favoriteButton.IsChecked == true
                ? LocalizationManager.Current.BulkUnfavorite
                : LocalizationManager.Current.BulkFavorite;
            var title = titleBlock.Text;
            AutomationProperties.SetName(favoriteButton,
                string.IsNullOrWhiteSpace(title) ? action : $"{action}. {title}");
        }

        favoriteButton.GetObservable(ToolTip.TipProperty).Subscribe(_ => UpdateFavoriteName());
        titleBlock.GetObservable(TextBlock.TextProperty).Subscribe(_ => UpdateFavoriteName());
        favoriteButton.IsCheckedChanged += (_, e) =>
        {
            e.Handled = true;
            var isFavorite = favoriteButton.IsChecked == true;
            UpdateFavoriteName();
            if (isRemote)
            {
                var key = GetOrynivoFavoriteKey(favoriteServer.Id, "Track", favoriteRemoteTrackId);
                if (isFavorite)
                    ActiveUserProfile.OrynivoServerFavorites.Add(key);
                else
                    ActiveUserProfile.OrynivoServerFavorites.Remove(key);
                _settingsStore.Save(_settings);
                RefreshOrynivoFavoriteRows(favoriteServer, favoriteRemoteTrackId, isFavorite);
            }
            else if (entry.TrackId is long id)
            {
                using var db = AudioDatabase.OpenDefault();
                db.SetTrackFavorite(id, isFavorite);
            }
        };
        footer.Children.Add(favoriteButton);
        var badge = new Border
        {
            Height = 20,
            MinWidth = 27,
            Padding = new Thickness(6, 0),
            CornerRadius = new CornerRadius(10),
            Background = FindResource<IBrush>("AppAccentSoftBrush"),
            BorderBrush = FindResource<IBrush>("AppAccentBrush"),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = sourceBadge,
                FontSize = 10,
                FontWeight = FontWeight.SemiBold,
                Foreground = FindResource<IBrush>("AppAccentBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        ToolTip.SetTip(badge, sourceBadge switch
        {
            "OS" => "Orynivo Server",
            "P" => "Plex",
            _ => LocalizationManager.Current.LocalLibrary
        });
        Grid.SetColumn(badge, 1);
        footer.Children.Add(badge);
        stack.Children.Add(footer);

        card.Child = stack;

        if (TryGetOrynivoHistoryTarget(entry, out _, out _))
            _ = HydrateRecentlyPlayedRemoteCardAsync(
                entry,
                titleBlock,
                playButton,
                artistButton,
                artistBlock,
                albumButton,
                albumBlock,
                initialsAvatar);

        if (playable)
        {
            card.PointerReleased += async (_, e) =>
            {
                if (FindAncestor<Button>(e.Source as Visual) is not null)
                    return;
                e.Handled = true;
                await PlayHistoryEntryInPlaceAsync(entry);
            };
        }

        return card;
    }

    /// <summary>Refreshes a remote recently played card with authoritative server metadata.</summary>
    /// <param name="entry">Playback-history entry to resolve.</param>
    /// <param name="titleBlock">Title text block to update.</param>
    /// <param name="playButton">Optional keyboard-accessible replay button.</param>
    /// <param name="artistButton">Artist link button to update.</param>
    /// <param name="artistBlock">Artist text block to update.</param>
    /// <param name="albumButton">Album link button to update.</param>
    /// <param name="albumBlock">Album text block to update.</param>
    /// <param name="initialsAvatar">Artwork placeholder to retitle.</param>
    /// <returns>A task representing the asynchronous metadata refresh.</returns>
    private async Task HydrateRecentlyPlayedRemoteCardAsync(
        DailyHistoryEntry entry,
        TextBlock titleBlock,
        Button? playButton,
        Button artistButton,
        TextBlock artistBlock,
        Button albumButton,
        TextBlock albumBlock,
        Orynivo.Controls.InitialsAvatar initialsAvatar)
    {
        try
        {
            var row = await ResolveOrynivoHistoryTrackRowAsync(entry);
            if (row is null)
                return;

            if (!string.IsNullOrWhiteSpace(row.Title))
            {
                titleBlock.Text = row.Title;
                if (playButton is not null)
                    AutomationProperties.SetName(playButton, FormatRecentlyPlayedPlayName(row.Title));
            }
            var canOpenArtist = row.ArtistId.HasValue && !string.IsNullOrWhiteSpace(row.Artist);
            artistButton.Content = row.Artist;
            artistButton.IsVisible = canOpenArtist;
            artistBlock.Text = row.Artist;
            artistBlock.IsVisible = !canOpenArtist && !string.IsNullOrWhiteSpace(row.Artist);
            var canOpenAlbum = row.AlbumId.HasValue && !string.IsNullOrWhiteSpace(row.Album);
            albumButton.Content = row.Album;
            albumButton.IsVisible = canOpenAlbum;
            ToolTip.SetTip(albumButton, row.Album);
            albumBlock.Text = row.Album;
            albumBlock.IsVisible = !canOpenAlbum && !string.IsNullOrWhiteSpace(row.Album);
            ToolTip.SetTip(albumBlock, row.Album);
            initialsAvatar.DisplayName = string.IsNullOrWhiteSpace(row.Title) ? row.Artist : row.Title;
        }
        catch
        {
            // Stale or unreachable servers leave the persisted history text visible.
        }
    }

    /// <summary>Formats the localized accessible name for a recently played replay action.</summary>
    /// <param name="title">The track title to include in the action name.</param>
    /// <returns>The localized action name with the track title.</returns>
    private static string FormatRecentlyPlayedPlayName(string? title)
        => string.Format(
            CultureInfo.CurrentCulture,
            LocalizationManager.Current.PlayHistoryTrack,
            title ?? string.Empty);

    /// <summary>
    /// Determines whether a recently played entry can be replayed in place: only
    /// music tracks (not radio/podcast, which have their own views) that are either
    /// a locally available file or a playable stream URL (remote server / Plex).
    /// </summary>
    /// <param name="entry">The history entry to test.</param>
    /// <returns><see langword="true"/> when the entry can be played from its card.</returns>
    /// <summary>Determines whether a playback-history artist can be opened from local or remote metadata.</summary>
    /// <param name="entry">The history entry to test.</param>
    /// <returns><see langword="true"/> when the artist has a local ID or a resolvable Orynivo Server track target.</returns>
    /// <summary>Opens the artist album list for a local or Orynivo Server playback-history entry.</summary>
    /// <param name="entry">The history entry whose artist should be opened.</param>
    /// <returns>A task representing the asynchronous navigation.</returns>
    /// <summary>
    /// Plays a recently played entry without leaving the current view: it replaces
    /// the queue with just this track and starts playback, so the dashboard or the
    /// full "recently played" view stays open.
    /// </summary>
    /// <param name="entry">The history entry to play.</param>
    /// <returns>A task representing the asynchronous playback start.</returns>
    /// <summary>Loads and registers a full remote track row for a history entry before replay.</summary>
    /// <param name="entry">The playback-history entry.</param>
    /// <returns>The hydrated remote row, or <see langword="null"/> when the entry is not resolvable.</returns>
    /// <summary>Fills a card image with a local thumbnail, decoding off the UI thread.</summary>
    /// <param name="image">The card image control to populate.</param>
    /// <param name="thumbnailPath">The local thumbnail file path.</param>
    /// <returns>A task representing the asynchronous load.</returns>
    private static async Task LoadDashboardLocalArtworkAsync(Image image, string thumbnailPath)
    {
        try
        {
            var bitmap = await Task.Run(() =>
            {
                if (!File.Exists(thumbnailPath))
                    return null;
                using var stream = File.OpenRead(thumbnailPath);
                return new Bitmap(stream);
            });
            if (bitmap is not null)
                image.Source = bitmap;
        }
        catch { /* a missing or invalid thumbnail leaves the placeholder visible */ }
    }

    /// <summary>Fills a dashboard album card's image with remote server artwork (cached locally).</summary>
    /// <param name="image">The card image control to populate.</param>
    /// <param name="artUrl">The authenticated remote artwork URL.</param>
    /// <returns>A task representing the asynchronous load.</returns>
    private async Task LoadDashboardRemoteArtworkAsync(Image image, string artUrl)
    {
        try
        {
            var bitmap = await LoadRemoteArtworkImageAsync(artUrl, 320);
            if (bitmap is not null)
                image.Source = bitmap;
        }
        catch { }
    }

    /// <summary>Builds the calendar card control for the dashboard stats section.</summary>
    /// <param name="data">Per-day playback aggregates for the current month.</param>
    /// <returns>The bordered calendar card.</returns>
    private Control DashboardBuildCalendarCard(List<CalendarDayData> data)
    {
        var dayMap = data.ToDictionary(d => d.Day);
        int daysInMonth = DateTime.DaysInMonth(_dashboardYear, _dashboardMonth);
        var firstDay = new DateTime(_dashboardYear, _dashboardMonth, 1);
        int startDow = ((int)firstDay.DayOfWeek + 6) % 7; // Monday=0

        var outer = new Border
        {
            Background      = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding         = new Thickness(0),
            Margin          = new Thickness(0)
        };

        var inner = new StackPanel();
        _calendarInner = inner;

        var headerRow = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        for (int i = 0; i < 7; i++)
            headerRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        string[] dayNames = ["Mo", "Di", "Mi", "Do", "Fr", "Sa", "So"];
        for (int i = 0; i < 7; i++)
        {
            var tb = new TextBlock
            {
                Text      = dayNames[i],
                FontSize  = 10,
                FontWeight = FontWeight.SemiBold,
                Foreground = FindResource<IBrush>("AppSecondaryTextBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin    = new Thickness(0, 0, 0, 4)
            };
            Grid.SetColumn(tb, i);
            headerRow.Children.Add(tb);
        }
        inner.Children.Add(headerRow);

        DashboardRefreshCalendarContent(inner, dayMap, daysInMonth, startDow);

        outer.Child = inner;
        return outer;
    }

    private void DashboardRefreshCalendarContent(StackPanel inner, Dictionary<int, CalendarDayData> dayMap,
        int daysInMonth, int startDow)
    {
        // Remove all rows except the header (index 0)
        while (inner.Children.Count > 1)
            inner.Children.RemoveAt(1);

        int col = startDow;
        Grid? rowGrid = null;

        for (int day = 1; day <= daysInMonth; day++)
        {
            if (col == 0 || rowGrid is null)
            {
                rowGrid = new Grid { Margin = new Thickness(0, 2, 0, 2) };
                for (int i = 0; i < 7; i++)
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                inner.Children.Add(rowGrid);
            }

            dayMap.TryGetValue(day, out var dayData);
            var cell = BuildCalDayCell(day, dayData);
            Grid.SetColumn(cell, col);
            rowGrid.Children.Add(cell);

            col = (col + 1) % 7;
        }
    }

    private Control BuildCalDayCell(int day, CalendarDayData? data)
    {
        bool isToday = _dashboardYear == DateTime.Now.Year
                    && _dashboardMonth == DateTime.Now.Month
                    && day == DateTime.Now.Day;

        var border = new Border
        {
            Margin          = new Thickness(2),
            MinHeight       = 31,
            Background      = isToday
                ? FindResource<IBrush>("AppAccentSoftBrush")
                : Brushes.Transparent,
            BorderBrush     = FindResource<IBrush>("AppGridLineBrush"),
            BorderThickness = new Thickness(0),
            CornerRadius    = new CornerRadius(16),
            Padding         = new Thickness(3),
            Cursor          = data is not null && data.TotalSeconds > 0
                ? new Cursor(StandardCursorType.Hand)
                : new Cursor(StandardCursorType.Arrow)
        };
        if (data is not null && data.TotalSeconds > 0)
            ToolTip.SetTip(border, string.Format(
                LocalizationManager.Current.DailyHistoryTitle,
                new DateTime(_dashboardYear, _dashboardMonth, day)
                    .ToString("D", CultureInfo.CurrentCulture)));

        var stack = new StackPanel();

        stack.Children.Add(new TextBlock
        {
            Text       = day.ToString(),
            FontSize   = 11,
            FontWeight = isToday ? FontWeight.Bold : FontWeight.Normal,
            Foreground = FindResource<IBrush>("AppPrimaryTextBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        });

        if (data is not null && data.TotalSeconds > 0)
        {
            stack.Children.Add(new Border
            {
                Width = 4,
                Height = 4,
                CornerRadius = new CornerRadius(2),
                Background = FindResource<IBrush>("AppAccentBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 1, 0, 0)
            });
        }

        if (data is not null && data.TotalSeconds > 0)
        {
            var date = new DateTime(_dashboardYear, _dashboardMonth, day);
            border.PointerReleased += async (_, e) =>
            {
                e.Handled = true;
                await ShowDailyHistoryAsync(date);
            };
        }

        border.Child = stack;
        return border;
    }

    private void ShowPodcastInfo(PodcastPlayback playback)
    {
        var episode = playback.Episode;
        PodcastInfoImage.Source = null;
        PodcastInfoImagePlaceholder.IsVisible = true;
        PodcastInfoPodcastName.Text = playback.Podcast.Name;
        PodcastInfoEpisodeTitle.Text = episode.Title;

        var metadata = new List<string>();
        if (episode.PublishedAt is { } publishedAt)
            metadata.Add(string.Format(
                LocalizationManager.Current.PodcastPublishedOn,
                publishedAt.ToLocalTime().ToString("d")));
        if (episode.FeedDuration is { } duration && duration > TimeSpan.Zero)
            metadata.Add(string.Format(
                LocalizationManager.Current.PodcastEpisodeDuration,
                FormatTime(duration)));
        if (!string.IsNullOrWhiteSpace(playback.Podcast.Author))
            metadata.Add(playback.Podcast.Author);
        if (!string.IsNullOrWhiteSpace(playback.Podcast.Genre))
            metadata.Add(playback.Podcast.Genre);
        PodcastInfoMetadata.Text = string.Join("  ·  ", metadata);

        var description = NormalizePodcastDescription(episode.Description);
        PodcastInfoDescription.Text = string.IsNullOrWhiteSpace(description)
            ? LocalizationManager.Current.PodcastDescriptionUnavailable
            : description;

        _ = LoadPodcastInfoArtworkAsync(
            playback.Podcast.ArtworkUrl,
            _playbackSession.Token);
    }

    private async Task LoadPodcastInfoArtworkAsync(
        string? artworkUrl,
        CancellationToken cancellationToken)
    {
        var image = await DownloadPodcastImageAsync(artworkUrl, 600, cancellationToken);
        if (image is null || cancellationToken.IsCancellationRequested)
            return;

        PodcastInfoImage.Source = image;
        PodcastInfoImagePlaceholder.IsVisible = false;
    }
}
