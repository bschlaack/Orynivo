using System.Collections.Specialized;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Orynivo.Controls;

/// <summary>Wraps fixed-size items and recycles containers outside the viewport.</summary>
public sealed class VirtualizingWrapPanel : VirtualizingPanel
{
    /// <summary>Defines the width of a cell, including the item's margins.</summary>
    public static readonly StyledProperty<double> ItemWidthProperty =
        AvaloniaProperty.Register<VirtualizingWrapPanel, double>(
            nameof(ItemWidth), 200d, validate: IsValidCellSize);

    /// <summary>Defines the height of a cell, including the item's margins.</summary>
    public static readonly StyledProperty<double> ItemHeightProperty =
        AvaloniaProperty.Register<VirtualizingWrapPanel, double>(
            nameof(ItemHeight), 255d, validate: IsValidCellSize);

    private readonly Dictionary<int, (Control Container, object? RecycleKey, bool Generated)> _realized = [];
    private readonly Dictionary<object, Stack<Control>> _recyclePools = [];
    private Rect _viewport;
    private int _columns = 1;

    static VirtualizingWrapPanel() =>
        AffectsMeasure<VirtualizingWrapPanel>(ItemWidthProperty, ItemHeightProperty);

    /// <summary>Initializes a wrap panel that tracks its effective viewport.</summary>
    public VirtualizingWrapPanel()
    {
        EffectiveViewportChanged += OnEffectiveViewportChanged;
        AddHandler(LostFocusEvent, (_, _) => InvalidateMeasure(), handledEventsToo: true);
    }

    /// <summary>Gets or sets the width of a cell, including the item's margins.</summary>
    public double ItemWidth
    {
        get => GetValue(ItemWidthProperty);
        set => SetValue(ItemWidthProperty, value);
    }

    /// <summary>Gets or sets the height of a cell, including the item's margins.</summary>
    public double ItemHeight
    {
        get => GetValue(ItemHeightProperty);
        set => SetValue(ItemHeightProperty, value);
    }

    /// <summary>Gets the index of the first item in the top visible row.</summary>
    internal int FirstVisibleIndex => _viewport.Height > 0 && Items.Count > 0
        ? Math.Min(GetRowAt(_viewport.Top) * _columns, Items.Count - 1)
        : -1;

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        var items = Items;
        if (ItemContainerGenerator is null)
            return default;

        var width = double.IsFinite(availableSize.Width) ? availableSize.Width : ItemWidth;
        _columns = Math.Max(1, (int)Math.Floor(width / ItemWidth));
        var rowCount = (int)Math.Ceiling(items.Count / (double)_columns);
        var first = 0;
        var end = 0;
        if (_viewport.Height > 0 && _viewport.Bottom > 0)
        {
            // One row on either side keeps short scrolls from exposing empty cells.
            first = Math.Max(0, GetRowAt(_viewport.Top) - 1) * _columns;
            var endRow = Math.Min(rowCount, Math.Ceiling(_viewport.Bottom / ItemHeight) + 1);
            end = (int)Math.Min(items.Count, endRow * _columns);
        }

        foreach (var (index, item) in _realized.ToArray())
        {
            if ((index < first || index >= end) && !item.Container.IsKeyboardFocusWithin)
                Recycle(index);
        }

        var cell = new Size(ItemWidth, ItemHeight);
        for (var index = first; index < end; index++)
            GetOrCreateContainer(index).Measure(cell);

        return new Size(Math.Min(width, _columns * ItemWidth), rowCount * ItemHeight);
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var (index, item) in _realized)
            item.Container.Arrange(GetCell(index));

        return finalSize;
    }

    /// <inheritdoc/>
    protected override IEnumerable<Control> GetRealizedContainers() =>
        _realized.OrderBy(pair => pair.Key).Select(pair => pair.Value.Container);

    /// <inheritdoc/>
    protected override Control? ContainerFromIndex(int index) =>
        _realized.TryGetValue(index, out var item) ? item.Container : null;

    /// <inheritdoc/>
    protected override int IndexFromContainer(Control container)
    {
        foreach (var (index, item) in _realized)
        {
            if (ReferenceEquals(item.Container, container))
                return index;
        }

        return -1;
    }

    /// <inheritdoc/>
    protected override void OnItemsChanged(IReadOnlyList<object?> items, NotifyCollectionChangedEventArgs e)
    {
        // The artwork views publish whole snapshots. Resetting also handles index
        // changes if a caller supplies a collection that raises change events.
        RecycleAll();
        InvalidateMeasure();
    }

    /// <inheritdoc/>
    protected override void OnItemsControlChanged(ItemsControl? oldValue)
    {
        base.OnItemsControlChanged(oldValue);
        _realized.Clear();
        _recyclePools.Clear();
        InvalidateMeasure();
    }

    /// <inheritdoc/>
    protected override Control? ScrollIntoView(int index) => ScrollRowIntoView(index, alignTop: false);

    /// <summary>Reveals a cell by its index and optionally aligns its row to the top.</summary>
    /// <param name="index">Index of the item in the logical collection.</param>
    /// <param name="alignTop">Whether to align the item's row to the top of the viewport.</param>
    /// <returns>The realized container, when the item can be revealed.</returns>
    internal Control? ScrollRowIntoView(int index, bool alignTop)
    {
        if (index < 0 || index >= Items.Count || !IsEffectivelyVisible ||
            this.FindAncestorOfType<ScrollContentPresenter>() is not { } presenter)
            return null;

        UpdateLayout();
        var origin = this.TranslatePoint(default, presenter);
        if (origin is null || presenter.Viewport.Height <= 0)
            return null;

        // Compute the target from its fixed cell, so a distant jump does not
        // create the intervening containers or depend on an already realized item.
        var cell = GetCell(index);
        var top = origin.Value.Y + cell.Top;
        var bottom = origin.Value.Y + cell.Bottom;
        var delta = alignTop || top < 0 ? top : Math.Max(0, bottom - presenter.Viewport.Height);
        if (delta != 0)
        {
            var offset = presenter.Offset;
            // Set the owning ScrollViewer offset so its scrollbar and scroll
            // events track the same position as keyboard navigation.
            if (presenter.FindAncestorOfType<ScrollViewer>() is { } viewer)
                viewer.Offset = offset.WithY(offset.Y + delta);
            UpdateLayout();
        }

        return ContainerFromIndex(index);
    }

    /// <inheritdoc/>
    protected override IInputElement? GetControl(NavigationDirection direction, IInputElement? from, bool wrap)
    {
        var count = Items.Count;
        if (count == 0)
            return null;
        var index = from is Control control ? IndexFromContainer(control) : -1;
        var page = Math.Max(1, (int)Math.Floor(_viewport.Height / ItemHeight)) * _columns;
        var target = direction switch
        {
            NavigationDirection.First => 0,
            NavigationDirection.Last => count - 1,
            NavigationDirection.Left or NavigationDirection.Previous when index >= 0 => index - 1,
            NavigationDirection.Right or NavigationDirection.Next when index >= 0 => index + 1,
            NavigationDirection.Up when index >= 0 => index - _columns,
            NavigationDirection.Down when index >= 0 => index + _columns,
            NavigationDirection.PageUp when index >= 0 => Math.Max(0, index - page),
            NavigationDirection.PageDown when index >= 0 => Math.Min(count - 1, index + page),
            _ => -1
        };
        if (wrap && index >= 0)
            target = target < 0 ? count - 1 : target >= count ? 0 : target;
        return ScrollIntoView(target);
    }

    private static bool IsValidCellSize(double value) => double.IsFinite(value) && value > 0;

    private int GetRowAt(double y) =>
        (int)Math.Clamp(Math.Floor(y / ItemHeight), 0, (Items.Count - 1) / _columns);

    private Rect GetCell(int index) =>
        new(index % _columns * ItemWidth, index / _columns * ItemHeight, ItemWidth, ItemHeight);

    private void OnEffectiveViewportChanged(object? sender, EffectiveViewportChangedEventArgs e)
    {
        if (_viewport == e.EffectiveViewport)
            return;

        _viewport = e.EffectiveViewport;
        InvalidateMeasure();
    }

    private Control GetOrCreateContainer(int index)
    {
        if (_realized.TryGetValue(index, out var existing))
            return existing.Container;

        var generator = ItemContainerGenerator!;
        var item = Items[index];
        var generated = generator.NeedsContainer(item, index, out var recycleKey);
        Control container;
        if (!generated)
            container = (Control)item!;
        else if (recycleKey is not null && _recyclePools.TryGetValue(recycleKey, out var pool) &&
                 pool.TryPop(out var recycled))
            container = recycled;
        else
            container = generator.CreateContainer(item, index, recycleKey);

        _realized.Add(index, (container, recycleKey, generated));
        generator.PrepareItemContainer(container, item, index);
        AddInternalChild(container);
        generator.ItemContainerPrepared(container, item, index);
        return container;
    }

    private void RecycleAll()
    {
        foreach (var index in _realized.Keys.ToArray())
            Recycle(index);
    }

    private void Recycle(int index)
    {
        var (container, recycleKey, generated) = _realized[index];
        if (generated)
            ItemContainerGenerator!.ClearItemContainer(container);

        _realized.Remove(index);
        RemoveInternalChild(container);
        if (generated && recycleKey is not null)
        {
            if (!_recyclePools.TryGetValue(recycleKey, out var pool))
                _recyclePools.Add(recycleKey, pool = new Stack<Control>());
            pool.Push(container);
        }
    }
}
