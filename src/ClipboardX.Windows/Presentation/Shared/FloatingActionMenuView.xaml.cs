using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using UserControl = System.Windows.Controls.UserControl;
using Image = System.Windows.Controls.Image;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace ClipboardManager;

/// <summary>
/// 通用浮动菜单视图控件。
/// 统一管理外层边框投影、行项渲染、基于分组的智能分割线计算、多级二级菜单生命周期，
/// 以及与 FloatingActionMenuController 的自动同步。
/// </summary>
public partial class FloatingActionMenuView : UserControl
{
    public static readonly DependencyProperty IsActiveSelectionProperty = DependencyProperty.RegisterAttached(
        "IsActiveSelection",
        typeof(bool),
        typeof(FloatingActionMenuView),
        new FrameworkPropertyMetadata(false));

    public static readonly DependencyProperty IsSelectionPreviewProperty = DependencyProperty.RegisterAttached(
        "IsSelectionPreview",
        typeof(bool),
        typeof(FloatingActionMenuView),
        new FrameworkPropertyMetadata(false));

    public static bool GetIsActiveSelection(DependencyObject element) =>
        (bool)element.GetValue(IsActiveSelectionProperty);

    public static void SetIsActiveSelection(DependencyObject element, bool value) =>
        element.SetValue(IsActiveSelectionProperty, value);

    public static bool GetIsSelectionPreview(DependencyObject element) =>
        (bool)element.GetValue(IsSelectionPreviewProperty);

    public static void SetIsSelectionPreview(DependencyObject element, bool value) =>
        element.SetValue(IsSelectionPreviewProperty, value);

    public static readonly DependencyProperty MinMenuWidthProperty = DependencyProperty.Register(
        nameof(MinMenuWidth),
        typeof(double),
        typeof(FloatingActionMenuView),
        new PropertyMetadata(280.0));

    public double MinMenuWidth
    {
        get => (double)GetValue(MinMenuWidthProperty);
        set => SetValue(MinMenuWidthProperty, value);
    }

    public bool IsSubMenu { get; set; }

    internal FloatingActionMenuController? Controller { get; private set; }

    private FloatingActionMenuView? _parentView;
    private Popup? _subMenuPopup;
    private FloatingActionMenuView? _subMenuView;
    private FloatingActionMenuView? _subMenuMeasurementView;
    private FrameworkElement? _auxiliaryHost;
    private Popup? _auxiliaryDetailsPopup;
    private FloatingPopupNativeBoundary? _nativeBoundary;

    private List<FloatingActionMenuController.ActionRowItem> _currentNavItems = new();
    private List<FloatingActionItem> _currentItems = new();
    private readonly Dictionary<string, CachedActionRow> _rowCache = new(StringComparer.Ordinal);
    private const int StableSubMenuWidthCacheLimit = 128;
    private static readonly object StableSubMenuWidthCacheGate = new();
    private static readonly Dictionary<string, double> StableSubMenuWidthCache = new(StringComparer.Ordinal);

    public IReadOnlyList<FloatingActionItem> CurrentItems => _currentItems;

    private sealed class ActionRowBinding
    {
        internal FloatingActionItem Item { get; set; } = new();
    }

    private sealed record CachedActionRow(
        Border Row,
        ActionRowBinding Binding,
        string Shape);

    internal double StableSubMenuWidth => _subMenuView?.Width ?? double.NaN;
    internal int StableSubMenuItemCount => _subMenuView?.CurrentItems.Count ?? 0;

    public FloatingActionMenuView()
    {
        InitializeComponent();
    }

    public void SetAuxiliaryContext(FrameworkElement? host, Popup? detailsPopup)
    {
        _auxiliaryHost = host;
        _auxiliaryDetailsPopup = detailsPopup;
    }

    /// <summary>
    /// 绑定宿主 Popup，并初始化键盘/左右穿梭控制器。
    /// </summary>
    public void BindPopup(Popup popup) => BindPopup(popup, null);

    internal void BindPopup(Popup popup, FloatingPopupNativeBoundary? nativeBoundary)
    {
        if (popup == null) throw new ArgumentNullException(nameof(popup));
        _nativeBoundary = nativeBoundary;
        Controller = new FloatingActionMenuController(popup, this);
        popup.Closed += (_, _) => CloseSubMenu();
        if (nativeBoundary != null)
        {
            popup.Opened += (_, _) => nativeBoundary.Register(popup);
            popup.Closed += (_, _) => nativeBoundary.Unregister(popup);
        }
        if (_subMenuView?.Controller != null)
        {
            Controller.ConnectChildController(
                _subMenuView.Controller,
                showSubMenu: (row, subItems) => ShowSubMenu(row, subItems),
                closeSubMenu: () => CloseSubMenu());
        }
        if (_currentNavItems.Count > 0)
        {
            Controller.Rebuild(_currentNavItems);
        }
    }

    private void EnsureSubMenu()
    {
        if (IsSubMenu || _subMenuPopup != null) return;

        _subMenuPopup = new Popup
        {
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            StaysOpen = true,
            Placement = PlacementMode.Custom
        };

        _subMenuView = new FloatingActionMenuView
        {
            IsSubMenu = true,
            _parentView = this,
            MinMenuWidth = Math.Max(200, MinMenuWidth - 30)
        };

        _subMenuPopup.Child = _subMenuView;
        _subMenuView.BindPopup(_subMenuPopup, _nativeBoundary);

        if (Controller != null && _subMenuView.Controller != null)
        {
            Controller.ConnectChildController(
                _subMenuView.Controller,
                showSubMenu: (row, subItems) => ShowSubMenu(row, subItems),
                closeSubMenu: () => CloseSubMenu());
        }
    }

    public static bool MatchesGesture(string? gesture, uint vkCode, bool ctrl, bool alt, bool shift)
    {
        if (string.IsNullOrWhiteSpace(gesture)) return false;

        var parts = gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;

        bool reqCtrl = false;
        bool reqAlt = false;
        bool reqShift = false;
        string? keyToken = null;

        foreach (var part in parts)
        {
            if (string.Equals(part, "Ctrl", StringComparison.OrdinalIgnoreCase)
                || string.Equals(part, "Control", StringComparison.OrdinalIgnoreCase))
                reqCtrl = true;
            else if (string.Equals(part, "Alt", StringComparison.OrdinalIgnoreCase))
                reqAlt = true;
            else if (string.Equals(part, "Shift", StringComparison.OrdinalIgnoreCase))
                reqShift = true;
            else
                keyToken = part;
        }

        if (ctrl != reqCtrl || alt != reqAlt || shift != reqShift)
            return false;

        if (string.IsNullOrEmpty(keyToken))
            return false;

        if (keyToken.Length == 1)
        {
            char ch = char.ToUpperInvariant(keyToken[0]);
            if (ch is >= 'A' and <= 'Z' or >= '0' and <= '9')
                return vkCode == (uint)ch;
        }

        if (string.Equals(keyToken, "Enter", StringComparison.OrdinalIgnoreCase)
            || string.Equals(keyToken, "Return", StringComparison.OrdinalIgnoreCase))
            return vkCode == Win32.VK_RETURN;

        if (string.Equals(keyToken, "Delete", StringComparison.OrdinalIgnoreCase)
            || string.Equals(keyToken, "Del", StringComparison.OrdinalIgnoreCase))
            return vkCode == Win32.VK_DELETE;

        if (string.Equals(keyToken, "F1", StringComparison.OrdinalIgnoreCase))
            return vkCode == Win32.VK_F1;

        return false;
    }

    /// <summary>
    /// 无论条目位于一级菜单还是二级子菜单，只要配置了快捷键且按键匹配，均可直接触发执行。
    /// </summary>
    public bool TryExecuteGesture(uint vkCode, bool ctrl, bool alt, bool shift)
    {
        foreach (var item in _currentItems)
        {
            if (!item.IsVisible || !item.IsEnabled) continue;

            if (MatchesGesture(item.Gesture, vkCode, ctrl, alt, shift))
            {
                var action = item.Action ?? (item.HasSubItems && item.SubItems is { Count: > 0 } subs ? subs[0].Action : null);
                if (action != null)
                {
                    RunOnDispatcher(() =>
                    {
                        action();
                        DismissMenuTree();
                    });
                    return true;
                }
            }

            if (item.SubItems != null)
            {
                foreach (var sub in item.SubItems)
                {
                    if (sub.IsVisible && sub.IsEnabled && MatchesGesture(sub.Gesture, vkCode, ctrl, alt, shift))
                    {
                        if (sub.Action != null)
                        {
                            RunOnDispatcher(() =>
                            {
                                sub.Action();
                                DismissMenuTree();
                            });
                            return true;
                        }
                    }
                }
            }
        }

        return false;
    }

    private void RunOnDispatcher(Action action)
    {
        if (Dispatcher.CheckAccess())
            action();
        else
            Dispatcher.BeginInvoke(action);
    }

    private void ShowSubMenu(Border row, IReadOnlyList<FloatingActionItem> subItems)
    {
        if (IsSubMenu || _subMenuPopup == null || _subMenuView == null) return;

        var visibleOpacity = _subMenuView.Opacity;
        _subMenuView.Opacity = 0;
        _subMenuView.SetItems(subItems);
        _subMenuView.InvalidateMeasure();
        _subMenuView.Measure(new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));
        _subMenuView.UpdateLayout();

        var preferredSide = Controller?.CurrentSide ?? FloatingItemPopupPlacementCalculator.PopupSide.Right;

        var placement = FloatingSubMenuPositioner.Position(
            row,
            this,
            _subMenuPopup,
            preferredSide,
            _auxiliaryHost,
            _auxiliaryDetailsPopup);

        Controller?.UpdateSubMenuSide(placement.Side);

        try
        {
            if (!_subMenuPopup.IsOpen)
                _subMenuPopup.IsOpen = true;

            if (_subMenuView.Controller != null)
            {
                _subMenuView.Controller.NotifyPopupOpened();
            }

            _subMenuView.UpdateLayout();
            FloatingSubMenuPositioner.Position(
                row,
                this,
                _subMenuPopup,
                preferredSide,
                _auxiliaryHost,
                _auxiliaryDetailsPopup);
        }
        finally
        {
            _subMenuView.Opacity = visibleOpacity;
        }

        // Requirement Content c: 二级菜单在 floating 显示 其子条目们 的同时，也高亮其中的 默认条目。
        if (_subMenuView.Controller != null && !_subMenuView.Controller.IsNavigationActive)
        {
            _subMenuView.Controller.SelectIndex(0);
            _subMenuView.Controller.ApplyHighlight();
        }
    }

    private void CloseSubMenu()
    {
        if (_subMenuPopup == null) return;

        if (_subMenuPopup.IsOpen)
            _subMenuPopup.IsOpen = false;
        _nativeBoundary?.Unregister(_subMenuPopup);
    }

    private void UpdateStableSubMenuWidth(IReadOnlyList<FloatingActionItem> visibleItems)
    {
        if (_subMenuView == null) return;

        var allVisibleSubItems = visibleItems
            .Where(item => item.SubItems != null)
            .SelectMany(item => item.SubItems!)
            .Where(item => item.IsVisible)
            .ToList();
        if (allVisibleSubItems.Count == 0) return;

        var cacheKey = BuildStableSubMenuWidthCacheKey(
            _subMenuView.MinMenuWidth,
            allVisibleSubItems);
        lock (StableSubMenuWidthCacheGate)
        {
            if (StableSubMenuWidthCache.TryGetValue(cacheKey, out var cachedWidth))
            {
                _subMenuView.Width = cachedWidth;
                return;
            }
        }

        // Reuse one detached view per menu. Writing the complete candidate set
        // into the real submenu makes Popup retain the aggregate height, while
        // constructing a fresh measuring control on every selection is costly.
        _subMenuMeasurementView ??= new FloatingActionMenuView
        {
            IsSubMenu = true,
            MinMenuWidth = _subMenuView.MinMenuWidth
        };
        _subMenuMeasurementView.MinMenuWidth = _subMenuView.MinMenuWidth;
        _subMenuMeasurementView.SetItems(allVisibleSubItems);
        _subMenuMeasurementView.InvalidateMeasure();
        _subMenuMeasurementView.Measure(
            new System.Windows.Size(double.PositiveInfinity, double.PositiveInfinity));

        var measuredWidth = Math.Max(1, _subMenuMeasurementView.DesiredSize.Width);
        _subMenuView.Width = measuredWidth;
        lock (StableSubMenuWidthCacheGate)
        {
            if (StableSubMenuWidthCache.Count >= StableSubMenuWidthCacheLimit)
                StableSubMenuWidthCache.Clear();
            StableSubMenuWidthCache[cacheKey] = measuredWidth;
        }
    }

    private static string BuildStableSubMenuWidthCacheKey(
        double minMenuWidth,
        IReadOnlyList<FloatingActionItem> items)
    {
        var key = new StringBuilder(128)
            .Append(minMenuWidth.ToString("R", CultureInfo.InvariantCulture));
        foreach (var item in items)
        {
            key.Append('\u001e')
                .Append(item.Id).Append('\u001f')
                .Append(item.Text).Append('\u001f')
                .Append(item.Gesture).Append('\u001f')
                .Append((int?)item.IconKind).Append('\u001f')
                .Append(item.IsBatch ? '1' : '0').Append('\u001f')
                .Append(item.IsDestructive ? '1' : '0').Append('\u001f')
                .Append(item.HasSubItems ? '1' : '0').Append('\u001f')
                .Append(item.Group);
        }
        return key.ToString();
    }

    internal void DismissMenuTree()
    {
        if (_parentView != null)
        {
            _parentView.DismissMenuTree();
        }
        else
        {
            CloseSubMenu();
            Controller?.DeactivateNavigation();
            if (Controller?.MenuPopup != null)
            {
                Controller.MenuPopup.IsOpen = false;
                _nativeBoundary?.Unregister(Controller.MenuPopup);
            }
        }
    }

    /// <summary>
    /// 数据驱动渲染菜单项，并自动进行分组智能划线与控制器导航同步。
    /// </summary>
    public void SetItems(IEnumerable<FloatingActionItem> items)
    {
        ItemsHost.Children.Clear();
        _currentNavItems.Clear();
        _currentItems = items?.ToList() ?? new List<FloatingActionItem>();

        var visibleItems = _currentItems.Where(i => i.IsVisible).ToList();
        if (visibleItems.Count == 0)
        {
            Controller?.Rebuild(Array.Empty<FloatingActionMenuController.ActionRowItem>());
            return;
        }

        bool hasAnySubItems = visibleItems.Any(i => i.HasSubItems);

        if (!IsSubMenu && hasAnySubItems)
        {
            EnsureSubMenu();
            UpdateStableSubMenuWidth(visibleItems);
        }

        var groups = visibleItems
            .GroupBy(i => i.Group)
            .OrderBy(g => g.Key)
            .ToList();

        bool isFirstGroup = true;

        foreach (var group in groups)
        {
            var groupItems = group.ToList();
            if (groupItems.Count == 0) continue;

            // 相邻有效分组之间插入智能分割线
            if (!isFirstGroup)
            {
                var separator = new Border();
                separator.SetResourceReference(StyleProperty, "FloatingActionSeparatorStyle");
                ItemsHost.Children.Add(separator);
            }
            isFirstGroup = false;

            foreach (var item in groupItems)
            {
                var row = GetOrCreateRowElement(item, hasAnySubItems);
                ItemsHost.Children.Add(row);

                var action = item.Action ?? (item.HasSubItems && item.SubItems is { Count: > 0 } subs ? subs[0].Action : null);
                var visibleSubItems = item.SubItems?.Where(s => s.IsVisible).ToList();

                _currentNavItems.Add(new FloatingActionMenuController.ActionRowItem(
                    row,
                    () =>
                    {
                        if (item.IsEnabled)
                        {
                            action?.Invoke();
                            if (IsSubMenu)
                            {
                                DismissMenuTree();
                            }
                        }
                    },
                    visibleSubItems));
            }
        }

        Controller?.Rebuild(_currentNavItems);
    }

    private Border GetOrCreateRowElement(FloatingActionItem item, bool hasAnySubItems)
    {
        var shape = string.Join(
            '|',
            item.IconKind?.ToString() ?? "none",
            item.IsBatch,
            !string.IsNullOrWhiteSpace(item.Gesture),
            item.HasSubItems,
            hasAnySubItems,
            item.IsDestructive);

        if (!string.IsNullOrEmpty(item.Id)
            && _rowCache.TryGetValue(item.Id, out var cached)
            && string.Equals(cached.Shape, shape, StringComparison.Ordinal))
        {
            cached.Binding.Item = item;
            cached.Row.IsEnabled = item.IsEnabled;
            if (cached.Row.Child is Grid cachedGrid)
            {
                foreach (var text in cachedGrid.Children.OfType<TextBlock>())
                {
                    var column = Grid.GetColumn(text);
                    if (column == 1)
                    {
                        text.Text = item.Text;
                        text.SetResourceReference(
                            TextBlock.StyleProperty,
                            item.IsDestructive
                                ? "FloatingActionSecondaryLabelStyle"
                                : "FloatingActionLabelStyle");
                    }
                    else if (column == 2)
                    {
                        text.Text = item.Gesture ?? "";
                    }
                }
            }
            return cached.Row;
        }

        var binding = new ActionRowBinding { Item = item };
        var row = CreateRowElement(item, hasAnySubItems, binding);
        if (!string.IsNullOrEmpty(item.Id))
            _rowCache[item.Id] = new CachedActionRow(row, binding, shape);
        return row;
    }

    private Border CreateRowElement(
        FloatingActionItem item,
        bool hasAnySubItems,
        ActionRowBinding binding)
    {
        var row = new Border();
        row.SetResourceReference(StyleProperty, "FloatingActionRowStyle");
        row.IsEnabled = item.IsEnabled;

        var grid = new Grid { MinWidth = MinMenuWidth };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var colArrow = new ColumnDefinition { Width = GridLength.Auto };
        if (hasAnySubItems)
        {
            colArrow.SharedSizeGroup = "FloatingActionArrowColumn";
        }
        grid.ColumnDefinitions.Add(colArrow);

        if (item.IconKind.HasValue || item.IsBatch)
        {
            var iconPanel = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };

            if (item.IconKind.HasValue)
            {
                var img = new Image
                {
                    Width = 16,
                    Height = 16,
                    Source = CommandIconSvg.Get(item.IconKind.Value)
                };
                iconPanel.Children.Add(img);
            }

            if (item.IsBatch)
            {
                var batchImg = new Image
                {
                    Width = 14,
                    Height = 14,
                    Margin = item.IconKind.HasValue ? new Thickness(3, 0, 0, 0) : new Thickness(0),
                    Source = CommandIconSvg.Get(CommandIconKind.Batch)
                };
                iconPanel.Children.Add(batchImg);
            }

            Grid.SetColumn(iconPanel, 0);
            grid.Children.Add(iconPanel);
        }

        var label = new TextBlock
        {
            Text = item.Text
        };
        Grid.SetColumn(label, 1);
        label.SetResourceReference(
            TextBlock.StyleProperty,
            item.IsDestructive ? "FloatingActionSecondaryLabelStyle" : "FloatingActionLabelStyle");
        grid.Children.Add(label);

        if (!string.IsNullOrWhiteSpace(item.Gesture))
        {
            var gesture = new TextBlock
            {
                Text = item.Gesture,
                Margin = new Thickness(12, 0, 0, 0)
            };
            Grid.SetColumn(gesture, 2);
            gesture.SetResourceReference(TextBlock.StyleProperty, "FloatingActionGestureStyle");
            grid.Children.Add(gesture);
        }

        if (item.HasSubItems)
        {
            var arrow = new TextBlock
            {
                Text = "›",
                FontSize = 14,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(8, 0, 2, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(arrow, 3);
            arrow.SetResourceReference(TextBlock.StyleProperty, "FloatingActionGestureStyle");
            grid.Children.Add(arrow);
        }

        // Match the main list's dashed hover outline without changing the action
        // row content structure relied on by sizing and tests. The solid logical
        // selection outline is drawn by the row Border itself.
        var hoverOutline = new Rectangle
        {
            Margin = new Thickness(-10, -7, -10, -7)
        };
        Grid.SetColumnSpan(hoverOutline, 4);
        hoverOutline.SetResourceReference(StyleProperty, "FloatingActionHoverOutlineStyle");
        grid.Children.Add(hoverOutline);

        row.Child = grid;

        row.MouseEnter += (s, e) =>
        {
            if (IsSubMenu && _parentView?.Controller != null && Controller != null)
            {
                int idx = _currentNavItems.FindIndex(n => n.Row == row);
                if (idx >= 0)
                {
                    _parentView.Controller.HandleChildHover(Controller, idx);
                }
            }
            else if (!IsSubMenu)
            {
                Controller?.NotifyChildDeactivated();
            }
        };

        row.MouseLeftButtonUp += (s, e) =>
        {
            e.Handled = true;
            var currentItem = binding.Item;
            if (currentItem.IsEnabled)
            {
                var act = currentItem.Action
                    ?? (currentItem.HasSubItems && currentItem.SubItems is { Count: > 0 } subs
                        ? subs[0].Action
                        : null);
                act?.Invoke();
                if (IsSubMenu)
                {
                    DismissMenuTree();
                }
            }
        };

        return row;
    }
}
