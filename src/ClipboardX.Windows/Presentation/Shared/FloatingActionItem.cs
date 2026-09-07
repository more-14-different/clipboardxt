using System;

namespace ClipboardManager;

/// <summary>
/// 声明式右键/浮动菜单动作项定义。
/// 集中定义标识、文案、快捷键提示、图标、所属分组、执行回调及可见/可用状态。
/// </summary>
public sealed record FloatingActionItem
{
    public string Id { get; init; } = "";
    public string Text { get; init; } = "";
    public string? Gesture { get; init; }
    public CommandIconKind? IconKind { get; init; }
    public int Group { get; init; }
    public Action? Action { get; init; }
    public bool IsVisible { get; init; } = true;
    public bool IsEnabled { get; init; } = true;
    public bool IsDestructive { get; init; } = false;
    public bool IsBatch { get; init; } = false;
    public System.Collections.Generic.IReadOnlyList<FloatingActionItem>? SubItems { get; init; }
    public bool HasSubItems => SubItems != null && SubItems.Count > 0;

    public FloatingActionItem()
    {
    }

    public FloatingActionItem(
        string id,
        string text,
        string? gesture = null,
        CommandIconKind? iconKind = null,
        int group = 0,
        Action? action = null,
        bool isVisible = true,
        bool isEnabled = true,
        bool isDestructive = false,
        bool isBatch = false,
        System.Collections.Generic.IReadOnlyList<FloatingActionItem>? subItems = null)
    {
        Id = id;
        Text = text;
        Gesture = gesture;
        IconKind = iconKind;
        Group = group;
        Action = action ?? (subItems != null && subItems.Count > 0 ? subItems[0].Action : null);
        IsVisible = isVisible;
        IsEnabled = isEnabled;
        IsDestructive = isDestructive;
        IsBatch = isBatch;
        SubItems = subItems;
    }
}
