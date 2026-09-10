using ClipboardManager.Models;

namespace ClipboardManager;

internal sealed record FileJumpPickerHintContext(
    bool IsTargetFolderMode,
    bool IsStandaloneMode,
    bool AutoForegroundStickyMode,
    string TargetActionLabel,
    string PanelModifierDisplayName,
    string FavoriteHotkeyDisplayName,
    string EditPhraseHotkeyDisplayName,
    string RemoveRecentHotkeyDisplayName);

internal sealed record FileJumpPickerHintSet(
    IReadOnlyList<PanelHintItem> PrimaryHints,
    IReadOnlyList<PanelHintItem> FooterHints,
    string Subtitle,
    IReadOnlyList<PanelHintSection> Sections);

/// <summary>
/// Builds the mode-dependent FileJump hint model independently from WPF controls.
/// </summary>
internal static class FileJumpPickerHintCatalog
{
    public static FileJumpPickerHintSet Build(FileJumpPickerHintContext context)
    {
        var modifier = context.PanelModifierDisplayName;
        var primaryHints = new List<PanelHintItem>();
        PanelHintItem commitHint;
        PanelHintItem transferHint;

        if (context.IsTargetFolderMode)
        {
            commitHint = new(
                "Enter / Click / Ctrl+Click",
                context.TargetActionLabel,
                "选择一个或多个目标文件夹并执行；Ctrl+Click 可切换多选。",
                PanelHintTone.Action);
            transferHint = new(
                "Esc",
                "取消",
                "取消本次操作，不改变源项目。",
                PanelHintTone.Exit);
        }
        else if (context.IsStandaloneMode)
        {
            commitHint = new(
                "Ctrl+Enter",
                "粘贴带引号路径",
                "把所选文件夹带双引号的完整路径粘贴回打开面板前的原窗口。",
                PanelHintTone.Transfer);
            transferHint = new(
                "Enter / Ctrl+Click",
                "打开",
                "在资源管理器中打开当前选中的文件夹。",
                PanelHintTone.Action);
        }
        else
        {
            commitHint = new(
                "Ctrl+Enter",
                "复制带引号路径",
                "复制所选文件夹带双引号的完整路径，不改变文件对话框目录。",
                PanelHintTone.Transfer);
            transferHint = new(
                "Enter / Ctrl+Click",
                context.AutoForegroundStickyMode ? "切换目录" : "跳转",
                context.AutoForegroundStickyMode
                    ? "切换文件对话框目录；面板保持贴靠并继续跟随对话框。"
                    : "让当前文件对话框跳转到所选文件夹。",
                PanelHintTone.Action);
        }

        primaryHints.Add(commitHint);
        primaryHints.Add(transferHint);
        if (!context.IsTargetFolderMode)
        {
            primaryHints.Add(new PanelHintItem(
                "Alt+V / Click",
                context.IsStandaloneMode ? "粘贴完整路径" : "复制完整路径",
                context.IsStandaloneMode
                    ? "把不带引号的完整路径粘贴回打开面板前的原窗口；单击行为不变。"
                    : "复制不带引号的完整路径，不改变文件对话框目录；单击行为不变。",
                PanelHintTone.Transfer));
            primaryHints.Add(new PanelHintItem(
                "Alt+Enter",
                "资源管理器定位",
                "打开所在文件夹并选中当前文件夹。",
                PanelHintTone.Action));
        }

        PanelHintItem? numberHint = null;
        if (!context.IsStandaloneMode)
        {
            numberHint = new(
                $"{modifier}+1～9",
                "数字直达",
                "直接跳转到列表第 1～9 项，无需先移动选择。",
                PanelHintTone.Action);
            primaryHints.Add(numberHint);
        }

        var searchHint = new PanelHintItem(
            "输入 / 空格",
            "搜索",
            "搜索路径、关键词和来源；Everything 补充结果不支持拼音。",
            PanelHintTone.Search);
        primaryHints.Add(searchHint);

        var moveHint = new PanelHintItem(
            "↑↓ / Ctrl+HJKL / Shift",
            "选择",
            "向上或向下移动当前选择；按住 Shift 扩展多选。",
            PanelHintTone.Navigation);
        var edgeHint = new PanelHintItem(
            "Home / End",
            "首尾",
            "无搜索时移动到列表首项或末项；搜索时移动文本光标。",
            PanelHintTone.Navigation);
        var pageHint = new PanelHintItem(
            "PgUp / PgDn",
            "翻页",
            "列表向上或向下翻页。",
            PanelHintTone.Navigation);
        var filterHint = new PanelHintItem(
            "Tab / Alt+1…3",
            "范围标签",
            "Tab 前进、Shift+Tab 后退；Alt+数字直接选择全部、收藏或常用。",
            PanelHintTone.Filter);
        var favoriteHint = new PanelHintItem(
            context.FavoriteHotkeyDisplayName,
            "收藏",
            "收藏或取消收藏当前文件夹。",
            PanelHintTone.Manage);
        var editHint = new PanelHintItem(
            context.EditPhraseHotkeyDisplayName,
            "关键词",
            "修改当前文件夹用于搜索的自定义关键词。",
            PanelHintTone.Manage);
        var removeHint = new PanelHintItem(
            context.RemoveRecentHotkeyDisplayName,
            "移除常用",
            "从常用路径中移除当前文件夹；不会删除磁盘内容。",
            PanelHintTone.Manage);
        var caretHint = new PanelHintItem(
            "←→ / Ctrl+←→",
            "搜索光标",
            "按字符或词段移动搜索光标；配合 Shift 可扩展选区。",
            PanelHintTone.Search);
        var detailHint = new PanelHintItem(
            "F1",
            "详情",
            "显示当前文件夹的标签、来源和完整路径。",
            PanelHintTone.Filter);
        var menuHint = new PanelHintItem(
            "Right Click",
            "管理菜单",
            "打开收藏、关键词和常用路径管理菜单。",
            PanelHintTone.Manage);
        var escapeHint = new PanelHintItem(
            "Esc",
            "返回 / 关闭",
            "按层级关闭详情、清空搜索，最后关闭面板。",
            PanelHintTone.Exit);

        var coreItems = new List<PanelHintItem> { commitHint, transferHint };
        if (numberHint != null) coreItems.Add(numberHint);
        coreItems.Add(searchHint);

        var subtitle = context.IsTargetFolderMode
            ? $"选择一个或多个目标目录并{context.TargetActionLabel}；不会打开这些目录。"
            : context.IsStandaloneMode
                ? "打开文件夹，或把完整路径送回原窗口。"
                : context.AutoForegroundStickyMode
                    ? "为文件对话框切换目录；选择后面板仍保持跟随。"
                    : "为当前文件对话框选择目标目录。";

        var footerHints = new[]
        {
            moveHint,
            filterHint,
            favoriteHint,
            detailHint,
            escapeHint,
        };
        var sections = new[]
        {
            new PanelHintSection(
                "★",
                "核心操作",
                subtitle,
                coreItems,
                PanelHintTone.Action),
            new PanelHintSection(
                "↕",
                "选择与浏览",
                "在列表与搜索文本中快速定位。",
                new[] { moveHint, edgeHint, pageHint, caretHint },
                PanelHintTone.Navigation),
            new PanelHintSection(
                "⌕",
                "筛选与查看",
                "缩小路径范围，并查看当前文件夹详情。",
                new[] { filterHint, detailHint },
                PanelHintTone.Filter),
            new PanelHintSection(
                "✦",
                "收藏与管理",
                "整理收藏、关键词与常用路径。",
                new[] { favoriteHint, editHint, removeHint, menuHint },
                PanelHintTone.Manage),
            new PanelHintSection(
                "×",
                "退出与恢复",
                "Esc 会优先撤销当前层级，不会立刻粗暴关窗。",
                new[] { escapeHint },
                PanelHintTone.Exit),
        };

        return new FileJumpPickerHintSet(primaryHints, footerHints, subtitle, sections);
    }
}
