using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Application = System.Windows.Application;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;

namespace ClipboardManager;

/// <summary>
/// 统一管理所有浮动面板（剪贴板历史、目录跳转、复制/移动到、Quick Find）的
/// 右键浮层菜单（Action Popup）的键盘导航、高亮状态以及与主面板的左右方向键双向流转。
/// 支持低级键盘钩子后台线程安全调用。
/// </summary>
internal sealed class FloatingActionMenuController
{
    private readonly Popup _menuPopup;
    private readonly CyclicMenuNavigator<(Border Row, Action Action)> _navigator = new();
    private volatile bool _isNavigationActive;
    private volatile bool _isOpen;
    private volatile int _itemCount;
    private volatile FloatingItemPopupPlacementCalculator.PopupSide _currentSide =
        FloatingItemPopupPlacementCalculator.PopupSide.Right;

    public Popup MenuPopup => _menuPopup;
    public bool IsNavigationActive => _isNavigationActive;
    public int Count => _itemCount;
    public FloatingItemPopupPlacementCalculator.PopupSide CurrentSide => _currentSide;

    public event Action<bool>? NavigationActiveChanged;
    public event Action? Activated;
    public event Action? Deactivated;

    public FloatingActionMenuController(Popup menuPopup)
    {
        _menuPopup = menuPopup ?? throw new ArgumentNullException(nameof(menuPopup));
        _isOpen = menuPopup.IsOpen;
        _currentSide = FloatingItemPopupPositioner.GetPopupSide(menuPopup);
        menuPopup.SetValue(FloatingItemPopupPositioner.ActionMenuControllerProperty, this);
        _menuPopup.Opened += (_, _) => _isOpen = true;
        _menuPopup.Closed += (_, _) =>
        {
            _isOpen = false;
            DeactivateNavigation();
        };
    }

    public void UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide side)
    {
        _currentSide = side;
    }

    public void Rebuild(IEnumerable<(Border Row, Action Action)> items)
    {
        RunOnDispatcher(() =>
        {
            _navigator.Clear();
            foreach (var (row, action) in items)
            {
                if (row.Visibility == Visibility.Visible && row.IsEnabled)
                {
                    _navigator.Add((row, action));
                    row.MouseEnter -= OnRowMouseEnter;
                    row.MouseEnter += OnRowMouseEnter;
                }
            }

            _itemCount = _navigator.Count;
            if (_isNavigationActive)
            {
                if (_navigator.Count > 0)
                    ApplyHighlight();
                else
                    DeactivateNavigation();
            }
            else
            {
                ClearHighlight();
            }
        });
    }

    private void OnRowMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (!_isNavigationActive || sender is not Border hoveredRow) return;

        for (int i = 0; i < _navigator.Count; i++)
        {
            if (_navigator.Items[i].Row == hoveredRow)
            {
                while (_navigator.SelectedIndex != i)
                    _navigator.Move(1);
                ApplyHighlight();
                break;
            }
        }
    }

    public void ApplyHighlight()
    {
        RunOnDispatcher(() =>
        {
            var hi = _menuPopup.TryFindResource("SelectedBrush") as Brush
                     ?? Application.Current?.TryFindResource("SelectedBrush") as Brush
                     ?? Brushes.LightGray;

            for (int i = 0; i < _navigator.Count; i++)
            {
                var row = _navigator.Items[i].Row;
                if (_navigator.IsSelected(i))
                    row.Background = hi;
                else
                    row.ClearValue(Border.BackgroundProperty);
            }
        });
    }

    public void ClearHighlight()
    {
        RunOnDispatcher(() =>
        {
            for (int i = 0; i < _navigator.Count; i++)
            {
                _navigator.Items[i].Row.ClearValue(Border.BackgroundProperty);
            }
        });
    }

    public bool ActivateNavigation(int initialIndex = 0)
    {
        if (_itemCount == 0 || !_isOpen)
            return false;

        _isNavigationActive = true;
        RunOnDispatcher(() =>
        {
            if (initialIndex >= 0 && initialIndex < _navigator.Count)
            {
                while (_navigator.SelectedIndex != initialIndex)
                    _navigator.Move(1);
            }

            ApplyHighlight();
            NavigationActiveChanged?.Invoke(true);
            Activated?.Invoke();
        });
        return true;
    }

    public void DeactivateNavigation()
    {
        if (!_isNavigationActive) return;
        _isNavigationActive = false;
        RunOnDispatcher(() =>
        {
            ClearHighlight();
            NavigationActiveChanged?.Invoke(false);
            Deactivated?.Invoke();
        });
    }

    public void MoveHighlight(int delta)
    {
        if (!_isNavigationActive)
        {
            ActivateNavigation();
            return;
        }

        RunOnDispatcher(() =>
        {
            if (!_navigator.Move(delta)) return;
            ApplyHighlight();
        });
    }

    public bool ExecuteSelected()
    {
        if (!_isNavigationActive)
            return false;

        RunOnDispatcher(() =>
        {
            if (_navigator.TryGetSelected(out var selected))
            {
                selected.Action();
            }
        });
        return true;
    }

    /// <summary>按键方向是否指向浮层菜单（右侧浮层按右键，左侧浮层按左键）。</summary>
    public bool IsKeyMovingTowardMenu(uint vkCode) =>
        _currentSide == FloatingItemPopupPlacementCalculator.PopupSide.Right
            ? vkCode == Win32.VK_RIGHT
            : vkCode == Win32.VK_LEFT;

    /// <summary>按键方向是否指向主面板（右侧浮层按左键，左侧浮层按右键）。</summary>
    public bool IsKeyMovingTowardMain(uint vkCode) =>
        _currentSide == FloatingItemPopupPlacementCalculator.PopupSide.Right
            ? vkCode == Win32.VK_LEFT
            : vkCode == Win32.VK_RIGHT;

    /// <summary>
    /// 判断主面板按下方向键时，是否满足进入浮层菜单的流转条件。
    /// 当有搜索框且正在输入时，优先保证文字光标移动；只有在到达对应边界或无搜索词时才流转。
    /// </summary>
    public bool CanActivateFromMain(uint vkCode, SearchEditorState? searchEditor)
    {
        if (!_isOpen || _itemCount == 0)
            return false;

        if (!IsKeyMovingTowardMenu(vkCode))
            return false;

        if (searchEditor != null && searchEditor.HasText)
        {
            // 如果存在未确认的选区，方向键应该用于折叠选区，不跳出
            if (searchEditor.SelectionAnchor >= 0 && searchEditor.SelectionAnchor != searchEditor.CaretIndex)
                return false;

            // 向右流转：文本光标必须已在文本末尾
            if (vkCode == Win32.VK_RIGHT && searchEditor.CaretIndex < searchEditor.Text.Length)
                return false;

            // 向左流转：文本光标必须已在文本开头
            if (vkCode == Win32.VK_LEFT && searchEditor.CaretIndex > 0)
                return false;
        }

        return true;
    }

    /// <summary>
    /// 处理菜单激活状态下的键盘输入（上下导航、回车激活、Esc退出、反向方向键退回主面板）。
    /// </summary>
    public bool TryHandleMenuKey(uint vkCode, out IntPtr result)
    {
        result = IntPtr.Zero;
        if (!_isNavigationActive)
            return false;

        // 反向键：退出菜单，光标流转回主面板
        if (IsKeyMovingTowardMain(vkCode))
        {
            DeactivateNavigation();
            result = (IntPtr)1;
            return true;
        }

        switch (vkCode)
        {
            case Win32.VK_UP:
                MoveHighlight(-1);
                result = (IntPtr)1;
                return true;
            case Win32.VK_DOWN:
                MoveHighlight(1);
                result = (IntPtr)1;
                return true;
            case Win32.VK_RETURN:
                ExecuteSelected();
                result = (IntPtr)1;
                return true;
            case Win32.VK_ESCAPE:
                DeactivateNavigation();
                result = (IntPtr)1;
                return true;
            default:
                // 导航激活时吞掉其他常规键，防止干扰主面板
                result = (IntPtr)1;
                return true;
        }
    }

    private void RunOnDispatcher(Action action)
    {
        if (_menuPopup.Dispatcher.CheckAccess())
            action();
        else
            _menuPopup.Dispatcher.BeginInvoke(action);
    }
}
