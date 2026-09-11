using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class FileJumpPickerHintCatalogTests
{
    [Fact]
    public void Build_TargetFolderMode_UsesActionAndCancelWithoutNumberShortcut()
    {
        var hints = FileJumpPickerHintCatalog.Build(Context(
            isTargetFolderMode: true,
            isStandaloneMode: true,
            autoForegroundStickyMode: false,
            targetActionLabel: "复制到此处"));

        Assert.Equal("复制到此处", hints.PrimaryHints[0].Label);
        Assert.Equal("Enter / Click", hints.PrimaryHints[0].Key);
        Assert.Equal("取消", hints.PrimaryHints[1].Label);
        Assert.Contains(hints.FooterHints, item => item.Key.Contains("Ctrl/Shift+Click"));
        Assert.DoesNotContain(hints.PrimaryHints, item => item.Label == "数字直达");
        Assert.Equal("选择一个或多个目标目录并复制到此处；不会打开这些目录。", hints.Subtitle);
    }

    [Fact]
    public void Build_StandaloneMode_UsesPastePathAsPrimaryAction()
    {
        var hints = FileJumpPickerHintCatalog.Build(Context(
            isTargetFolderMode: false,
            isStandaloneMode: true,
            autoForegroundStickyMode: false));

        Assert.Equal("粘贴带引号路径", hints.PrimaryHints[0].Label);
        Assert.Equal("Ctrl+Enter", hints.PrimaryHints[0].Key);
        Assert.Equal("打开", hints.PrimaryHints[1].Label);
        Assert.Equal("Enter / Click", hints.PrimaryHints[1].Key);
        Assert.Contains(hints.PrimaryHints, item => item is { Key: "Alt+V", Label: "粘贴完整路径" });
        Assert.Contains(hints.FooterHints, item => item.Key.Contains("Ctrl/Shift+Click"));
        Assert.Contains(hints.PrimaryHints, item => item is { Key: "Alt+Enter", Label: "资源管理器定位" });
        Assert.DoesNotContain(hints.PrimaryHints, item => item.Label == "数字直达");
        Assert.Equal("打开文件夹，或把完整路径送回原窗口。", hints.Subtitle);
    }

    [Fact]
    public void Build_StickyDialogMode_UsesKeepOpenNavigationAndCompleteSections()
    {
        var hints = FileJumpPickerHintCatalog.Build(Context(
            isTargetFolderMode: false,
            isStandaloneMode: false,
            autoForegroundStickyMode: true));

        Assert.Equal("复制带引号路径", hints.PrimaryHints[0].Label);
        Assert.Equal("Ctrl+Enter", hints.PrimaryHints[0].Key);
        Assert.Equal("切换目录", hints.PrimaryHints[1].Label);
        Assert.Equal("Enter / Click", hints.PrimaryHints[1].Key);
        Assert.Contains(hints.PrimaryHints, item => item is { Key: "Alt+V", Label: "复制完整路径" });
        Assert.Contains(hints.FooterHints, item => item.Key.Contains("Ctrl/Shift+Click"));
        Assert.Contains(hints.PrimaryHints, item => item is { Key: "Alt+Enter", Label: "资源管理器定位" });
        Assert.Contains(hints.PrimaryHints, item => item.Label == "数字直达");
        Assert.Equal(5, hints.Sections.Count);
        Assert.Equal(new[] { "选择", "范围标签", "收藏", "详情", "返回 / 关闭" },
            hints.FooterHints.Select(item => item.Label));
    }

    private static FileJumpPickerHintContext Context(
        bool isTargetFolderMode,
        bool isStandaloneMode,
        bool autoForegroundStickyMode,
        string targetActionLabel = "跳转到文件夹") => new(
            isTargetFolderMode,
            isStandaloneMode,
            autoForegroundStickyMode,
            targetActionLabel,
            PanelModifierDisplayName: "Ctrl",
            FavoriteHotkeyDisplayName: "Ctrl+F",
            EditPhraseHotkeyDisplayName: "E",
            RemoveRecentHotkeyDisplayName: "Delete");
}
