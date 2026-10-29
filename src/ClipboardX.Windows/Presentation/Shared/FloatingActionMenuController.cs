using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace ClipboardManager;

/// <summary>
/// 统一管理所有浮动面板（剪贴板历史、目录跳转、复制/移动到、Quick Find）的
/// 右键浮层菜单（Action Popup）及二级子菜单（SubMenu）的键盘导航、高亮状态以及左右方向键跨级对称流转。
/// 支持低级键盘钩子后台线程安全调用。
/// </summary>
internal sealed class FloatingActionMenuController
{
    internal sealed record ActionRowItem(Border Row, Action Action, IReadOnlyList<FloatingActionItem>? SubItems = null);

    private readonly Popup _menuPopup;
    private readonly FloatingActionMenuView? _menuView;
    private readonly CyclicMenuNavigator<ActionRowItem> _navigator = new();
    private volatile bool _isNavigationActive;
    // Low-level keyboard hooks call the navigation predicates from the shared
    // hook thread. This snapshot is the only popup-open state those predicates
    // may read; Popup.IsOpen is a UI-thread-affine dependency property.
    private volatile bool _isOpen;
    private volatile bool _isSubMenuOpen;
    private volatile int _itemCount;
    private volatile FloatingItemPopupPlacementCalculator.PopupSide _currentSide =
        FloatingItemPopupPlacementCalculator.PopupSide.Right;

    // 二级菜单协同支持
    private FloatingActionMenuController? _parentController;
    private FloatingActionMenuController? _childController;
    private FloatingActionMenuController? _activeChildController;
    private Action<Border, IReadOnlyList<FloatingActionItem>>? _showSubMenu;
    private Action? _closeSubMenu;
    private volatile FloatingItemPopupPlacementCalculator.PopupSide _subMenuSide =
        FloatingItemPopupPlacementCalculator.PopupSide.Right;

    public Popup MenuPopup => _menuPopup;
    public bool IsNavigationActive => _isNavigationActive;
    public bool IsOpen => _isOpen;
    public bool IsSubMenuOpen => _isSubMenuOpen;
    public int Count => _itemCount;
    public FloatingItemPopupPlacementCalculator.PopupSide CurrentSide => _currentSide;
    public FloatingItemPopupPlacementCalculator.PopupSide SubMenuSide => _subMenuSide;
    public int SelectedIndex => _navigator.SelectedIndex;
    internal FloatingActionMenuController? ActiveChildController => _activeChildController;
    internal FloatingActionMenuController? ChildController => _childController;

    public event Action<bool>? NavigationActiveChanged;
    public event Action? Activated;
    public event Action? Deactivated;

    public FloatingActionMenuController(Popup menuPopup, FloatingActionMenuView? menuView = null)
    {
        _menuPopup = menuPopup ?? throw new ArgumentNullException(nameof(menuPopup));
        _menuView = menuView;
        _isOpen = menuPopup.IsOpen;
        _currentSide = FloatingItemPopupPositioner.GetPopupSide(menuPopup);
        menuPopup.SetValue(FloatingItemPopupPositioner.ActionMenuControllerProperty, this);
        _menuPopup.Opened += (_, _) => _isOpen = true;
        _menuPopup.Closed += (_, _) =>
        {
            _isOpen = false;
            _isSubMenuOpen = false;
            DeactivateNavigation();
        };
    }

    public void NotifyPopupOpened() => _isOpen = true;

    public void ConnectChildController(
        FloatingActionMenuController child,
        Action<Border, IReadOnlyList<FloatingActionItem>> showSubMenu,
        Action closeSubMenu)
    {
        _childController = child ?? throw new ArgumentNullException(nameof(child));
        child._parentController = this;
        child.UpdateSide(_subMenuSide);
        _showSubMenu = showSubMenu;
        _closeSubMenu = closeSubMenu;
    }

    public void UpdateSide(FloatingItemPopupPlacementCalculator.PopupSide side)
    {
        _currentSide = side;
        if (_parentController == null)
        {
            _subMenuSide = side;
            _childController?.UpdateSide(side);
        }
    }

    public void UpdateSubMenuSide(FloatingItemPopupPlacementCalculator.PopupSide side)
    {
        _subMenuSide = side;
        _childController?.UpdateSide(side);
    }

    public void Rebuild(IEnumerable<ActionRowItem> items) => Rebuild(items, null);

    internal void Rebuild(
        IEnumerable<ActionRowItem> items,
        Func<Border, bool>? isMouseOverOverride)
    {
        var itemList = items as IList<ActionRowItem> ?? items.ToList();
        _itemCount = itemList.Count(i => i.Row.Visibility == Visibility.Visible && i.Row.IsEnabled);

        RunOnDispatcher(() =>
        {
            _navigator.Clear();
            int hoveredIndex = -1;
            foreach (var item in itemList)
            {
                if (item.Row.Visibility == Visibility.Visible && item.Row.IsEnabled)
                {
                    _navigator.Add(item);
                    if (hoveredIndex < 0
                        && (isMouseOverOverride?.Invoke(item.Row) ?? item.Row.IsMouseOver))
                    {
                        hoveredIndex = _navigator.Count - 1;
                    }
                    item.Row.MouseEnter -= OnRowMouseEnter;
                    item.Row.MouseEnter += OnRowMouseEnter;
                }
            }

            _itemCount = _navigator.Count;
            if (hoveredIndex >= 0)
            {
                HandleItemHover(hoveredIndex);
            }
            else if (_isNavigationActive)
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

    public void Rebuild(IEnumerable<(Border Row, Action Action)> items)
    {
        var converted = new List<ActionRowItem>();
        foreach (var (row, action) in items)
        {
            converted.Add(new ActionRowItem(row, action, null));
        }
        Rebuild(converted);
    }

    private void OnRowMouseEnter(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (sender is not Border hoveredRow) return;

        for (int i = 0; i < _navigator.Count; i++)
        {
            if (_navigator.Items[i].Row == hoveredRow)
            {
                HandleItemHover(i);
                break;
            }
        }
    }

    public void HandleItemHover(int hoveredIndex)
    {
        _navigator.SelectIndex(hoveredIndex);

        // Pointer hover may preview a row (and open its submenu), but it must not
        // take keyboard ownership away from the main panel. If menu navigation
        // was entered explicitly, hovering continues to move that active cursor.
        if (_isNavigationActive && _parentController == null)
        {
            _activeChildController?.DeactivateNavigation();
            _activeChildController = null;
        }

        ApplyHighlight();
    }

    public void SelectIndex(int index)
    {
        _navigator.SelectIndex(index);
        RunOnDispatcher(ApplyHighlight);
    }

    public void ApplyHighlight()
    {
        RunOnDispatcher(() =>
        {
            ApplyRowHighlightState();

            if (_parentController == null && _navigator.TryGetSelected(out var selected))
            {
                if (selected.SubItems is { Count: > 0 } subItems)
                {
                    _isSubMenuOpen = true;
                    _showSubMenu?.Invoke(selected.Row, subItems);
                }
                else
                {
                    _isSubMenuOpen = false;
                    if (_activeChildController != null)
                    {
                        _activeChildController.DeactivateNavigation();
                        _activeChildController = null;
                    }
                    _closeSubMenu?.Invoke();
                }
            }
        });
    }

    public void ClearHighlight()
    {
        RunOnDispatcher(() =>
        {
            for (int i = 0; i < _navigator.Count; i++)
            {
                var row = _navigator.Items[i].Row;
                FloatingActionMenuView.SetIsActiveSelection(row, false);
                FloatingActionMenuView.SetIsSelectionPreview(row, false);
            }
            if (_parentController == null)
            {
                _isSubMenuOpen = false;
                if (_activeChildController != null)
                {
                    _activeChildController.DeactivateNavigation();
                    _activeChildController = null;
                }
                _closeSubMenu?.Invoke();
            }
        });
    }

    public bool ActivateNavigation(int initialIndex = 0)
    {
        if (_itemCount == 0 || !_isOpen)
            return false;

        _isNavigationActive = true;
        _navigator.SelectIndex(initialIndex);
        RunOnDispatcher(() =>
        {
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
        _isSubMenuOpen = false;
        if (_activeChildController != null)
        {
            _activeChildController.DeactivateNavigation();
            _activeChildController = null;
        }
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

        if (_parentController == null && _activeChildController != null)
        {
            _activeChildController.DeactivateNavigation();
            _activeChildController = null;
        }

        // 立即在调用线程更新选择索引，防止高频钩子与 UI 调度产生状态不同步
        _navigator.Move(delta);

        RunOnDispatcher(() =>
        {
            ApplyHighlight();
        });
    }

    public bool ExecuteSelected()
    {
        if (_activeChildController != null && _activeChildController.IsNavigationActive)
        {
            return _activeChildController.ExecuteSelected();
        }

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

    public void NotifyChildDeactivated()
    {
        var child = _activeChildController;
        if (child == null) return;
        child.DeactivateNavigation();
        _activeChildController = null;

        // Only restore the parent's visual selection. Calling ApplyHighlight here
        // rebuilds the open submenu via ShowSubMenu; if the pointer is still over
        // a submenu row, that replacement row raises MouseEnter and immediately
        // reactivates the child, making every back/escape key appear ineffective.
        RunOnDispatcher(ApplyRowHighlightState);
    }

    public void HandleChildHover(FloatingActionMenuController child, int hoveredIndex)
    {
        if (!_isNavigationActive)
        {
            // A submenu reached only by pointer hover is still a visual preview.
            // Keep the root controller inactive so the main panel retains Enter,
            // arrows and search input; clicking the row executes it directly.
            child.SelectIndex(hoveredIndex);
            return;
        }

        _activeChildController = child;
        child.ActivateNavigation(hoveredIndex);
        RunOnDispatcher(ApplyRowHighlightState);
    }

    private void ApplyRowHighlightState()
    {
        bool isCurrentLevel = _isNavigationActive
                              && (_activeChildController == null
                                  || !_activeChildController.IsNavigationActive);

        for (int i = 0; i < _navigator.Count; i++)
        {
            var row = _navigator.Items[i].Row;
            bool isSelected = _navigator.IsSelected(i);
            FloatingActionMenuView.SetIsActiveSelection(row, isSelected && isCurrentLevel);
            FloatingActionMenuView.SetIsSelectionPreview(row, isSelected && !isCurrentLevel);
        }
    }

    /// <summary>
    /// 解析跨面板移动方向（无修饰的左右方向键，或 Ctrl+U 向左、Ctrl+O 向右）。
    /// </summary>
    public static FloatingItemPopupPlacementCalculator.PopupSide? ResolveMovementSide(
        uint vkCode, bool ctrl, bool alt, bool shift)
    {
        if (alt || shift) return null;
        if (!ctrl)
        {
            if (vkCode == Win32.VK_LEFT) return FloatingItemPopupPlacementCalculator.PopupSide.Left;
            if (vkCode == Win32.VK_RIGHT) return FloatingItemPopupPlacementCalculator.PopupSide.Right;
        }
        else
        {
            if (vkCode == Win32.VK_U)
                return FloatingItemPopupPlacementCalculator.PopupSide.Left;
            if (vkCode == Win32.VK_O)
                return FloatingItemPopupPlacementCalculator.PopupSide.Right;
        }
        return null;
    }

    /// <summary>解析菜单内 Ctrl+H/J/K/L 的纵向移动，与主面板保持一致。</summary>
    public static int? ResolveVerticalMovement(uint vkCode, bool ctrl, bool alt, bool shift)
    {
        if (!ctrl || alt || shift) return null;
        return KeyboardNavigationKeyResolver.ResolveHjklDelta(vkCode);
    }

    /// <summary>菜单导航保留键；激活菜单时应优先于可配置的应用快捷键。</summary>
    public static bool IsMenuNavigationChord(uint vkCode, bool ctrl, bool alt, bool shift)
    {
        if (alt || shift) return false;
        if (ctrl)
        {
            return vkCode is Win32.VK_U or Win32.VK_O
                or Win32.VK_H or Win32.VK_J or Win32.VK_K or Win32.VK_L;
        }

        return vkCode is Win32.VK_UP or Win32.VK_DOWN
            or Win32.VK_LEFT or Win32.VK_RIGHT
            or Win32.VK_RETURN or Win32.VK_ESCAPE;
    }

    /// <summary>移动方向是否指向浮层菜单（右侧浮层向右，左侧浮层向左）。</summary>
    public bool IsMovingTowardMenu(FloatingItemPopupPlacementCalculator.PopupSide side) =>
        _currentSide == side;

    /// <summary>移动方向是否指向主面板（右侧浮层向左，左侧浮层向右）。</summary>
    public bool IsMovingTowardMain(FloatingItemPopupPlacementCalculator.PopupSide side) =>
        _currentSide != side;

    /// <summary>移动方向是否指向二级子菜单。</summary>
    public bool IsMovingTowardSubMenu(FloatingItemPopupPlacementCalculator.PopupSide side) =>
        _subMenuSide == side;

    /// <summary>移动方向是否从二级子菜单退回一级菜单。</summary>
    public bool IsMovingTowardParent(FloatingItemPopupPlacementCalculator.PopupSide side) =>
        _currentSide != side;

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

    /// <summary>按键方向是否指向二级子菜单。</summary>
    public bool IsKeyMovingTowardSubMenu(uint vkCode) =>
        _subMenuSide == FloatingItemPopupPlacementCalculator.PopupSide.Right
            ? vkCode == Win32.VK_RIGHT
            : vkCode == Win32.VK_LEFT;

    /// <summary>按键方向是否从二级子菜单退回一级菜单。</summary>
    public bool IsKeyMovingTowardParent(uint vkCode) =>
        _currentSide == FloatingItemPopupPlacementCalculator.PopupSide.Right
            ? vkCode == Win32.VK_LEFT
            : vkCode == Win32.VK_RIGHT;

    /// <summary>
    /// 直接从主面板激活右键菜单导航（用于 Ctrl+U / Ctrl+O），无需检查输入框光标位置。
    /// 只要菜单已打开、有可选项且位于指定方位侧即可激活。
    /// </summary>
    public bool CanActivateFromMainDirect(FloatingItemPopupPlacementCalculator.PopupSide side)
    {
        if (!_isOpen || _itemCount == 0)
            return false;

        return _currentSide == side;
    }

    public bool CanActivateFromMain(uint vkCode, SearchEditorState? searchEditor)
    {
        if (!_isOpen || _itemCount == 0)
            return false;

        if (!IsKeyMovingTowardMenu(vkCode))
            return false;

        if (searchEditor != null && searchEditor.HasText)
        {
            if (searchEditor.SelectionAnchor >= 0 && searchEditor.SelectionAnchor != searchEditor.CaretIndex)
                return false;

            if (vkCode == Win32.VK_RIGHT && searchEditor.CaretIndex < searchEditor.Text.Length)
                return false;

            if (vkCode == Win32.VK_LEFT && searchEditor.CaretIndex > 0)
                return false;
        }

        return true;
    }

    /// <summary>
    /// 处理菜单激活状态下的键盘输入（快捷键透传执行、上下导航、回车激活、Esc退出、多级对称方向键与 Ctrl+U/Ctrl+O 流转）。
    /// </summary>
    public bool TryHandleMenuKey(uint vkCode, out IntPtr result) =>
        TryHandleMenuKey(vkCode, null, null, null, out result);

    public bool TryHandleMenuKey(
        uint vkCode,
        bool? ctrlOverride,
        bool? altOverride,
        bool? shiftOverride,
        out IntPtr result)
    {
        result = IntPtr.Zero;
        if (!_isNavigationActive)
            return false;

        // 1. 全局快捷键感知：如果在任意层级菜单匹配到快捷键手势，直接触发
        bool ctrl = ctrlOverride ?? (((Win32.GetAsyncKeyState(0x11) & 0x8000) != 0) || ((Win32.GetAsyncKeyState(0xA2) & 0x8000) != 0) || ((Win32.GetAsyncKeyState(0xA3) & 0x8000) != 0));
        bool alt = altOverride ?? (((Win32.GetAsyncKeyState(0x12) & 0x8000) != 0) || ((Win32.GetAsyncKeyState(0xA4) & 0x8000) != 0) || ((Win32.GetAsyncKeyState(0xA5) & 0x8000) != 0));
        bool shift = shiftOverride ?? (((Win32.GetAsyncKeyState(0x10) & 0x8000) != 0) || ((Win32.GetAsyncKeyState(0xA0) & 0x8000) != 0) || ((Win32.GetAsyncKeyState(0xA1) & 0x8000) != 0));

        // 无修饰 Enter 的语义永远是执行当前高亮项。部分菜单的默认动作也把
        // Enter 标成了 Gesture；若先做全菜单手势匹配，就会错误执行第一个
        // 声明 Enter 的条目，而不是用户正在一级/二级菜单中选择的条目。
        if (vkCode == Win32.VK_RETURN && !ctrl && !alt && !shift)
        {
            ExecuteSelected();
            result = (IntPtr)1;
            return true;
        }

        // Escape closes the whole menu-navigation tree in one step. Letting the
        // active child consume it first only returned to level 1, leaving the
        // submenu visible until a second Escape. Directional back-navigation
        // still returns one level at a time below.
        if (vkCode == Win32.VK_ESCAPE)
        {
            var rootController = this;
            while (rootController._parentController != null)
                rootController = rootController._parentController;

            rootController.DeactivateNavigation();
            result = (IntPtr)1;
            return true;
        }

        bool isReservedNavigationChord = IsMenuNavigationChord(vkCode, ctrl, alt, shift);
        if (!isReservedNavigationChord
            && _menuView != null
            && _menuView.TryExecuteGesture(vkCode, ctrl, alt, shift))
        {
            result = (IntPtr)1;
            return true;
        }

        // 没有视图级手势匹配时，再让激活的子菜单处理导航与按键。
        if (_activeChildController != null && _activeChildController.IsNavigationActive)
        {
            if (_activeChildController.TryHandleMenuKey(vkCode, ctrl, alt, shift, out result))
                return true;
        }

        var verticalMovement = ResolveVerticalMovement(vkCode, ctrl, alt, shift);
        if (verticalMovement.HasValue)
        {
            MoveHighlight(verticalMovement.Value);
            result = (IntPtr)1;
            return true;
        }

        var movementSide = ResolveMovementSide(vkCode, ctrl, alt, shift);

        // 3. 如果本控制器是二级子菜单控制器：检查是否按下了指向父级菜单（Level 1）的方向键/快捷键
        if (_parentController != null)
        {
            if (movementSide.HasValue && IsMovingTowardParent(movementSide.Value))
            {
                DeactivateNavigation();
                _parentController.NotifyChildDeactivated();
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
                default:
                    result = (IntPtr)1;
                    return true;
            }
        }

        // 4. 一级菜单控制器处理：
        // 4.1 如果按下的键指向二级子菜单，且当前项拥有子菜单：直接进入子菜单并跳过默认首项（选中第 2 项，即 index 1）
        if (movementSide.HasValue && IsMovingTowardSubMenu(movementSide.Value)
            && _navigator.TryGetSelected(out var selectedItem)
            && selectedItem.SubItems is { Count: > 0 } subItems)
        {
            int targetIndex = subItems.Count > 1 ? 1 : 0;
            _isSubMenuOpen = true;
            if (_childController != null)
            {
                _childController.NotifyPopupOpened();
                _childController.ActivateNavigation(targetIndex);
                _activeChildController = _childController;
                RunOnDispatcher(ApplyRowHighlightState);
            }

            RunOnDispatcher(() =>
            {
                _showSubMenu?.Invoke(selectedItem.Row, subItems);
                if (_childController != null)
                {
                    _childController.NotifyPopupOpened();
                    _childController.ActivateNavigation(targetIndex);
                    _activeChildController = _childController;
                    ApplyRowHighlightState();
                }
            });

            result = (IntPtr)1;
            return true;
        }

        // 4.2 如果按下的键指向主面板：退出一级菜单，光标流转回主面板
        if (movementSide.HasValue && IsMovingTowardMain(movementSide.Value))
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
