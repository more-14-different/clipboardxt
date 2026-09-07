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
/// 统一管理外层边框投影、行项渲染、基于分组的智能分割线计算，以及与 FloatingActionMenuController 的自动同步。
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

    internal FloatingActionMenuController? Controller { get; private set; }

    private List<(Border Row, Action Action)> _currentNavItems = new();
    private List<FloatingActionItem> _currentItems = new();

    public IReadOnlyList<FloatingActionItem> CurrentItems => _currentItems;

    public FloatingActionMenuView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// 绑定宿主 Popup，并初始化键盘/左右穿梭控制器。
    /// </summary>
    public void BindPopup(Popup popup)
    {
        if (popup == null) throw new ArgumentNullException(nameof(popup));
        Controller = new FloatingActionMenuController(popup);
        if (_currentNavItems.Count > 0)
        {
            Controller.Rebuild(_currentNavItems);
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
            Controller?.Rebuild([]);
            return;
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

                var action = item.Action;
                if (action != null)
                {
                    _currentNavItems.Add((row, () =>
                    {
                        if (item.IsEnabled)
                        {
                            action();
                        }
                    }));
                }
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

        row.Child = grid;

        row.MouseLeftButtonUp += (s, e) =>
        {
            e.Handled = true;
            if (item.IsEnabled && item.Action != null)
            {
                item.Action();
            }
        };

        return row;
    }
}
