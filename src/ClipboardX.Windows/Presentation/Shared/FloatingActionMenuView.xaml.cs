using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using UserControl = System.Windows.Controls.UserControl;
using Image = System.Windows.Controls.Image;

namespace ClipboardManager;

/// <summary>
/// 通用浮动菜单视图控件。
/// 统一管理外层边框投影、行项渲染、基于分组的智能分割线计算、多级二级菜单生命周期，
/// 以及与 FloatingActionMenuController 的自动同步。
/// </summary>
public partial class FloatingActionMenuView : UserControl
{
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
    private FrameworkElement? _auxiliaryHost;
    private Popup? _auxiliaryDetailsPopup;

    private List<FloatingActionMenuController.ActionRowItem> _currentNavItems = new();
    private List<FloatingActionItem> _currentItems = new();

    public IReadOnlyList<FloatingActionItem> CurrentItems => _currentItems;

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
    public void BindPopup(Popup popup)
    {
        if (popup == null) throw new ArgumentNullException(nameof(popup));
        Controller = new FloatingActionMenuController(popup);
        popup.Closed += (_, _) => CloseSubMenu();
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
        _subMenuView.BindPopup(_subMenuPopup);

        if (Controller != null && _subMenuView.Controller != null)
        {
            Controller.ConnectChildController(
                _subMenuView.Controller,
                showSubMenu: (row, subItems) => ShowSubMenu(row, subItems),
                closeSubMenu: () => CloseSubMenu(),
                isSubMenuOpen: () => _subMenuPopup?.IsOpen == true);
        }
    }

    private void ShowSubMenu(Border row, IReadOnlyList<FloatingActionItem> subItems)
    {
        if (IsSubMenu || _subMenuPopup == null || _subMenuView == null) return;

        _subMenuView.SetItems(subItems);

        var preferredSide = Controller?.CurrentSide ?? FloatingItemPopupPlacementCalculator.PopupSide.Right;

        var placement = FloatingSubMenuPositioner.Position(
            row,
            this,
            _subMenuPopup,
            preferredSide,
            _auxiliaryHost,
            _auxiliaryDetailsPopup);

        Controller?.UpdateSubMenuSide(placement.Side);
        _subMenuView.Controller?.UpdateSide(placement.Side);

        if (!_subMenuPopup.IsOpen)
            _subMenuPopup.IsOpen = true;

        FloatingSubMenuPositioner.Position(
            row,
            this,
            _subMenuPopup,
            preferredSide,
            _auxiliaryHost,
            _auxiliaryDetailsPopup);

        // Requirement Content c: 二级菜单在 floating 显示 其子条目们 的同时，也高亮其中的 默认条目。
        _subMenuView.Controller?.SelectIndex(0);
        _subMenuView.Controller?.ApplyHighlight();
    }

    private void CloseSubMenu()
    {
        if (_subMenuPopup != null && _subMenuPopup.IsOpen)
        {
            _subMenuPopup.IsOpen = false;
        }
    }

    internal void CloseSubMenuAndParent()
    {
        CloseSubMenu();
        if (_parentView != null)
        {
            _parentView.CloseSubMenuAndParent();
        }
        else if (Controller?.MenuPopup != null)
        {
            Controller.MenuPopup.IsOpen = false;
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

        if (!IsSubMenu && visibleItems.Any(i => i.HasSubItems))
        {
            EnsureSubMenu();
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
                var row = CreateRowElement(item);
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
                                CloseSubMenuAndParent();
                            }
                        }
                    },
                    visibleSubItems));
            }
        }

        Controller?.Rebuild(_currentNavItems);
    }

    private Border CreateRowElement(FloatingActionItem item)
    {
        var row = new Border();
        row.SetResourceReference(StyleProperty, "FloatingActionRowStyle");
        row.IsEnabled = item.IsEnabled;

        var grid = new Grid { MinWidth = MinMenuWidth };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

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
                Text = item.Gesture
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

        row.Child = grid;

        row.MouseEnter += (s, e) =>
        {
            if (IsSubMenu && _parentView?.Controller != null && Controller != null)
            {
                int idx = _currentNavItems.FindIndex(n => n.Row == row);
                if (idx >= 0)
                {
                    _parentView.Controller.ActivateChildFromMouse(Controller, idx);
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
            if (item.IsEnabled)
            {
                var act = item.Action ?? (item.HasSubItems && item.SubItems is { Count: > 0 } subs ? subs[0].Action : null);
                act?.Invoke();
                if (IsSubMenu)
                {
                    CloseSubMenuAndParent();
                }
            }
        };

        return row;
    }
}
