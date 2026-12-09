using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace Orynivo.Controls;

/// <summary>
/// Projects a bounded set of live album cards onto a continuous, circular 3D stage.
/// </summary>
internal sealed class AlbumCoverFlowPanel : Panel
{
    private const double CardWidth = 180;
    private const double EdgePadding = 12;
    private static readonly TimeSpan MoveDuration = TimeSpan.FromMilliseconds(360);
    private static readonly Cursor ActiveCursor = new(StandardCursorType.Arrow);
    private static readonly Cursor PreviewCursor = new(StandardCursorType.Hand);
    private readonly int _itemCount;
    private readonly Func<int, Control> _cardFactory;
    private readonly Action<int> _selectedIndexChanged;
    private readonly Func<bool> _shouldAnimate;
    private readonly TimeProvider _timeProvider;
    private readonly DispatcherTimer _timer;
    private readonly Dictionary<int, CardEntry> _cards = [];
    private Size _cardSize = new(CardWidth, 276);
    private Size _arrangedSize;
    private double _layoutWidth = 340;
    private double _zoom = 1;
    private double _top;
    private double _stageHeight;
    private double _displayPosition;
    private double _startPosition;
    private double _targetPosition;
    private long _startedAt;
    private int _radius;

    /// <summary>Initializes a stage whose original card controls remain live during movement.</summary>
    /// <param name="itemCount">Number of distinct logical albums.</param>
    /// <param name="cardFactory">Creates a shared-template card for a logical album index.</param>
    /// <param name="selectedIndexChanged">Receives the admitted selection immediately.</param>
    /// <param name="shouldAnimate">Resolves the current application motion preference.</param>
    /// <param name="timeProvider">Clock used to measure movement, or the system clock.</param>
    internal AlbumCoverFlowPanel(
        int itemCount,
        Func<int, Control> cardFactory,
        Action<int> selectedIndexChanged,
        Func<bool> shouldAnimate,
        TimeProvider? timeProvider = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(itemCount);
        ArgumentNullException.ThrowIfNull(cardFactory);
        ArgumentNullException.ThrowIfNull(selectedIndexChanged);
        ArgumentNullException.ThrowIfNull(shouldAnimate);
        _itemCount = itemCount;
        _cardFactory = cardFactory;
        _selectedIndexChanged = selectedIndexChanged;
        _shouldAnimate = shouldAnimate;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16)
        };
        _timer.Tick += (_, _) => AdvanceAnimation();
        Background = Brushes.Transparent;
        Focusable = true;
        _radius = (AlbumCoverFlowGeometry.GetVisibleCount(_layoutWidth) - 1) / 2;
        AnimationProgress = 1;
    }

    /// <summary>Gets the admitted logical album index, independently of an in-flight pose.</summary>
    internal int SelectedIndex { get; private set; }

    /// <summary>Gets whether a timed movement is currently running.</summary>
    internal bool IsMoving { get; private set; }

    /// <summary>Gets elapsed movement progress from zero to one.</summary>
    internal double AnimationProgress { get; private set; }

    /// <summary>Gets the continuous, unwrapped album position currently projected on screen.</summary>
    internal double VisualPosition => _displayPosition;

    /// <summary>Moves the admitted selection by a circular logical offset.</summary>
    /// <param name="delta">Signed number of albums to move.</param>
    internal void MoveBy(int delta)
    {
        if (_itemCount < 2 || delta == 0)
            return;
        var steps = delta % _itemCount;
        if (steps == 0)
            return;
        AdvanceAnimation();
        var position = _targetPosition + steps;
        // Drop redundant queued revolutions while retaining arrow direction and
        // the admitted album. Realized controls remain bounded independently.
        var lead = position - _displayPosition;
        if (Math.Abs(lead) > _itemCount)
            position -= Math.Truncate(lead / _itemCount) * _itemCount;
        SelectPosition(Wrap((long)SelectedIndex + steps), position);
    }

    /// <summary>Selects an album by the shortest circular path from the current projected pose.</summary>
    /// <param name="index">Logical album index, wrapped into the available collection.</param>
    internal void SelectIndex(int index)
    {
        if (_itemCount == 0)
            return;
        var target = Wrap(index);
        if (target == SelectedIndex)
        {
            if (!_shouldAnimate())
                Settle();
            return;
        }

        AdvanceAnimation();
        var nearest = target + Math.Floor((_displayPosition - target) / _itemCount + 0.5) * _itemCount;
        SelectPosition(target, nearest);
    }

    private void SelectPosition(int target, double position)
    {
        // Retarget from the pose actually on screen, never a previous animation's
        // destination. The same timer and card identities own every interruption.
        SelectedIndex = target;
        _startPosition = _displayPosition;
        _targetPosition = position;
        _startedAt = _timeProvider.GetTimestamp();
        var animate = _shouldAnimate() && TopLevel.GetTopLevel(this) is not null &&
                      IsEffectivelyVisible && Bounds.Width > 0 &&
                      Math.Abs(_targetPosition - _displayPosition) > 0.0001;
        IsMoving = animate;
        AnimationProgress = animate ? 0 : 1;
        if (IsKeyboardFocusWithin && _cards.Values.Any(entry => entry.Card.IsKeyboardFocusWithin))
            Focus();
        if (animate)
        {
            ApplyFrame();
            _timer.Start();
        }
        else
        {
            Settle();
        }
        _selectedIndexChanged(target);
    }

    /// <summary>Advances the active movement using elapsed time from the supplied clock.</summary>
    internal void AdvanceAnimation()
    {
        if (!IsMoving)
            return;
        if (!_shouldAnimate() || TopLevel.GetTopLevel(this) is null || !IsEffectivelyVisible)
        {
            Settle();
            return;
        }
        AnimationProgress = Math.Clamp(
            _timeProvider.GetElapsedTime(_startedAt).TotalMilliseconds / MoveDuration.TotalMilliseconds, 0, 1);
        if (AnimationProgress >= 1)
        {
            Settle();
            return;
        }
        var eased = 1 - Math.Pow(1 - AnimationProgress, 3);
        _displayPosition = _startPosition + (_targetPosition - _startPosition) * eased;
        ApplyFrame();
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsFinite(availableSize.Width) ? Math.Max(1, availableSize.Width) : 340;
        if (Math.Abs(width - _layoutWidth) > 0.5)
            StopAtTarget();
        _layoutWidth = width;
        _radius = (AlbumCoverFlowGeometry.GetVisibleCount(width) - 1) / 2;
        EnsureCards();
        var height = 276d;
        foreach (var entry in _cards.Values)
        {
            entry.Host.Measure(new Size(CardWidth, double.PositiveInfinity));
            height = Math.Max(height, entry.Host.DesiredSize.Height);
        }
        _cardSize = new Size(CardWidth, height);

        // Sample the continuous interval, including entrance/exit neighbors.
        // Its full projected contour sets the stage's footprint, including lift.
        var halfWidth = 0d;
        _top = double.PositiveInfinity;
        var bottom = double.NegativeInfinity;
        for (var step = 0; step <= (_radius + 1) * 20; step++)
        {
            var bounds = AlbumCoverFlowGeometry.ProjectBounds(
                CreateProjection(step / 20d, default, 1), _cardSize);
            if (step <= _radius * 20)
                halfWidth = Math.Max(halfWidth, Math.Max(Math.Abs(bounds.Left), Math.Abs(bounds.Right)));
            _top = Math.Min(_top, bounds.Top);
            bottom = Math.Max(bottom, bounds.Bottom);
        }
        var preferredZoom = width >= 1000 ? 1.5 : 1.35;
        _zoom = Math.Min(preferredZoom, Math.Max(0.01, width - EdgePadding * 2) / (halfWidth * 2));
        _top *= _zoom;
        _stageHeight = (bottom * _zoom - _top) + EdgePadding * 2;
        return new Size(width, _itemCount == 0 ? 0 : _stageHeight);
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        if (_arrangedSize.Width > 0 &&
            (Math.Abs(finalSize.Width - _arrangedSize.Width) > 0.5 ||
             Math.Abs(finalSize.Height - _arrangedSize.Height) > 0.5))
            StopAtTarget();
        _arrangedSize = finalSize;
        EnsureCards();
        foreach (var entry in _cards.Values)
            entry.Host.Arrange(new Rect(_cardSize));
        ApplyFrame();
        return finalSize;
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StopAtTarget();
        base.OnDetachedFromVisualTree(e);
        ApplyFrame();
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.KeyModifiers != KeyModifiers.None)
            return;
        if (e.Key is Key.Left or Key.Right)
        {
            MoveBy(e.Key == Key.Left ? -1 : 1);
            e.Handled = true;
        }
    }

    /// <inheritdoc/>
    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var horizontal = e.Delta.X;
        if (Math.Abs(horizontal) < 0.1 && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
            horizontal = e.Delta.Y;
        if (e.Handled || Math.Abs(horizontal) < 0.1 || _itemCount < 2)
            return;
        MoveBy(horizontal > 0 ? -1 : 1);
        e.Handled = true;
    }

    private int Wrap(long index) => _itemCount == 0 ? 0 : (int)((index % _itemCount + _itemCount) % _itemCount);

    private void StopAtTarget()
    {
        _timer.Stop();
        IsMoving = false;
        AnimationProgress = 1;
        _displayPosition = _targetPosition;
    }

    private void Settle()
    {
        StopAtTarget();
        ApplyFrame();
    }

    private void EnsureCards()
    {
        if (_itemCount == 0)
            return;
        var center = (long)Math.Round(_displayPosition, MidpointRounding.AwayFromZero);
        var slots = new Dictionary<int, long>();
        for (var distance = 0; distance <= _radius + 1; distance++)
        {
            foreach (var slot in distance == 0 ? new[] { center } : new[] { center - distance, center + distance })
                slots.TryAdd(Wrap(slot), slot);
        }
        foreach (var index in _cards.Keys.Where(index => !slots.ContainsKey(index)).ToArray())
        {
            Children.Remove(_cards[index].Host);
            _cards.Remove(index);
        }
        foreach (var index in slots.Keys)
        {
            if (!_cards.TryGetValue(index, out var entry))
            {
                var card = _cardFactory(index);
                card.Margin = default;
                var host = new Border
                {
                    Child = card,
                    DataContext = card.DataContext,
                    Background = Brushes.Transparent,
                    RenderTransform = new MatrixTransform(),
                    RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute)
                };
                entry = new CardEntry(card, host);
                var captured = entry;
                host.AddHandler(PointerPressedEvent, (_, e) =>
                {
                    if (captured.Interactive ||
                        e.GetCurrentPoint(host).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
                        return;
                    e.Handled = true;
                    SelectIndex(index);
                }, RoutingStrategies.Tunnel);
                _cards.Add(index, entry);
                Children.Add(host);
                host.Measure(new Size(CardWidth, double.PositiveInfinity));
                host.Arrange(new Rect(_cardSize));
            }
            // Choose the closest continuous occurrence rather than the first
            // integer slot enumerated around a rounded center. A small source's
            // wrap seam then occurs exactly at its fully transparent boundary.
            var nearest = index + Math.Round((_displayPosition - index) / _itemCount) * _itemCount;
            entry.Slot = (long)nearest;
        }
    }

    private void ApplyFrame()
    {
        EnsureCards();
        var center = new Point(
            _arrangedSize.Width > 0 ? _arrangedSize.Width / 2 : _layoutWidth / 2,
            EdgePadding - _top + Math.Max(0, (_arrangedSize.Height - _stageHeight) / 2));
        foreach (var (index, entry) in _cards)
        {
            var offset = entry.Slot - _displayPosition;
            var distance = Math.Abs(offset);
            var boundary = _itemCount <= 2 ? 1.5 : Math.Min(_radius + 1d, _itemCount / 2d);
            var fade = _itemCount == 2 ? 1 : Math.Clamp((boundary - distance) / 0.5, 0, 1);
            if (_itemCount == 2)
            {
                var phase = offset * Math.PI;
                var focus = (1 + Math.Cos(phase)) / 2;
                var rear = Math.Max(0, -Math.Sin(phase));
                entry.Host.Opacity = (0.84 + focus * 0.16 - rear * 0.12) *
                    (_radius == 0 ? Math.Clamp(focus * 2 - 1, 0, 1) : 1);
                entry.Host.ZIndex = 1000 - (int)Math.Round((1 - focus) * 200 + rear * 300);
            }
            else
            {
                entry.Host.Opacity = (1 - 0.105 * Math.Min(distance, 4)) * fade;
                entry.Host.ZIndex = 1000 - (int)Math.Round(distance * 100);
            }
            ((MatrixTransform)entry.Host.RenderTransform!).Matrix =
                CreateProjection(offset, center, _zoom);
            entry.Interactive = !IsMoving && index == SelectedIndex;
            entry.Card.IsHitTestVisible = entry.Interactive;
            entry.Card.IsEnabled = entry.Interactive;
            KeyboardNavigation.SetTabNavigation(entry.Host,
                entry.Interactive ? KeyboardNavigationMode.Continue : KeyboardNavigationMode.None);
            KeyboardNavigation.SetTabNavigation(entry.Card,
                entry.Interactive ? KeyboardNavigationMode.Continue : KeyboardNavigationMode.None);
            entry.Host.IsHitTestVisible = entry.Host.Opacity > 0.02;
            entry.Host.Cursor = entry.Interactive ? ActiveCursor : PreviewCursor;
        }
    }

    private Matrix CreateProjection(double offset, Point center, double zoom) => _itemCount == 2
        ? AlbumCoverFlowGeometry.CreatePairProjection(offset, _cardSize, center, zoom)
        : AlbumCoverFlowGeometry.CreateProjection(offset, _cardSize, center, zoom);

    /// <summary>Retains the original card, projected shell and current circular occurrence.</summary>
    private sealed class CardEntry(Control card, Border host)
    {
        /// <summary>Gets the original shared-template album card.</summary>
        internal Control Card { get; } = card;
        /// <summary>Gets the stable shell receiving the projective transform.</summary>
        internal Border Host { get; } = host;
        /// <summary>Gets or sets the unwrapped circular occurrence represented by this card.</summary>
        internal long Slot { get; set; }
        /// <summary>Gets or sets whether album actions may receive ordinary input.</summary>
        internal bool Interactive { get; set; }
    }
}

/// <summary>Projects yawed, depth-separated album planes through a pinhole camera.</summary>
internal static class AlbumCoverFlowGeometry
{
    /// <summary>Returns the odd number of substantial cards suited to the viewport.</summary>
    /// <param name="width">Available logical viewport width.</param>
    /// <returns>One, three, five, seven or nine visible card slots.</returns>
    internal static int GetVisibleCount(double width) => width switch
    {
        < 560 => 1,
        < 850 => 3,
        < 1160 => 5,
        < 1500 => 7,
        _ => 9
    };

    /// <summary>Creates a normalized homography for a live card's 3D stage pose.</summary>
    /// <param name="offset">Continuous album distance from the active center.</param>
    /// <param name="cardSize">Untransformed shared-template card dimensions.</param>
    /// <param name="viewportCenter">Projected origin of the stage in panel coordinates.</param>
    /// <param name="zoom">Uniform stage magnification after perspective division.</param>
    /// <returns>A matrix with genuine perspective terms for yawed side cards.</returns>
    internal static Matrix CreateProjection(double offset, Size cardSize, Point viewportCenter, double zoom)
    {
        var distance = Math.Abs(offset);
        var shoulder = Math.Min(1, distance);
        var focus = 1 - shoulder * shoulder * (3 - 2 * shoulder);
        var yawDegrees = shoulder * 35 + Math.Min(20, Math.Max(0, distance - 1) * 7);
        var yaw = Math.Sign(offset) * yawDegrees * Math.PI / 180;
        var sine = Math.Sin(yaw);
        var cosine = Math.Cos(yaw);
        var worldX = Math.Sign(offset) * cardSize.Width *
                     (0.92 * shoulder + 0.61 * Math.Max(0, distance - 1));
        var worldY = 12 - 24 * focus;
        var depth = -80 * focus + (120 + 18 * distance) * (1 - focus);
        return ProjectPlane(cardSize, viewportCenter, zoom, sine, cosine, worldX, worldY, depth);
    }

    /// <summary>Projects two unique albums on a periodic rail without duplicating either card.</summary>
    /// <param name="offset">Continuous album distance, with a circular period of two.</param>
    /// <param name="cardSize">Untransformed shared-template card dimensions.</param>
    /// <param name="viewportCenter">Projected origin of the stage in panel coordinates.</param>
    /// <param name="zoom">Uniform stage magnification after perspective division.</param>
    /// <returns>A continuous projective pose that returns the outgoing card through the rear.</returns>
    internal static Matrix CreatePairProjection(double offset, Size cardSize, Point viewportCenter, double zoom)
    {
        var phase = offset * Math.PI;
        var sine = Math.Sin(phase);
        var cosine = Math.Cos(phase);
        var focus = (1 + cosine) / 2;
        var rear = Math.Max(0, -sine);
        var worldX = cardSize.Width * 0.92 * (sine + (1 - cosine) / 2);
        var worldY = 12 - 24 * focus + rear * 18;
        var depth = -80 * focus + 138 * (1 - focus) + rear * cardSize.Width * 1.5;
        var yaw = (35 * (1 - focus) + 15 * sine) * Math.PI / 180;
        return ProjectPlane(cardSize, viewportCenter, zoom,
            Math.Sin(yaw), Math.Cos(yaw), worldX, worldY, depth);
    }

    private static Matrix ProjectPlane(Size cardSize, Point viewportCenter, double zoom,
        double sine, double cosine, double worldX, double worldY, double depth)
    {
        var focal = cardSize.Width * 4.8;
        var denominator = focal + depth + sine * cardSize.Width / 2;
        var perspectiveX = -sine / denominator;
        var x = viewportCenter.X;
        var y = viewportCenter.Y;
        return new Matrix(
            x * perspectiveX + zoom * focal * cosine / denominator,
            y * perspectiveX,
            perspectiveX,
            0,
            zoom * focal / denominator,
            0,
            x + zoom * focal * (worldX - cosine * cardSize.Width / 2) / denominator,
            y + zoom * focal * (worldY - cardSize.Height / 2) / denominator,
            1);
    }

    /// <summary>Measures the complete projected contour, including all four card corners.</summary>
    /// <param name="projection">Homography used by the live card renderer.</param>
    /// <param name="cardSize">Untransformed card dimensions.</param>
    /// <returns>The axis-aligned bounds containing the projected plane.</returns>
    internal static Rect ProjectBounds(Matrix projection, Size cardSize)
    {
        var corners = new[]
        {
            projection.Transform(default),
            projection.Transform(new Point(cardSize.Width, 0)),
            projection.Transform(new Point(0, cardSize.Height)),
            projection.Transform(new Point(cardSize.Width, cardSize.Height))
        };
        var left = corners.Min(point => point.X);
        var top = corners.Min(point => point.Y);
        return new Rect(left, top, corners.Max(point => point.X) - left, corners.Max(point => point.Y) - top);
    }
}
