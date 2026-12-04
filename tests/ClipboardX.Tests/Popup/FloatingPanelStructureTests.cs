using System.IO;
using System.Xml.Linq;

namespace ClipboardX.Tests.Popup;

public sealed class FloatingPanelStructureTests
{
    private static readonly XNamespace Presentation =
        "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml =
        "http://schemas.microsoft.com/winfx/2006/xaml";

    [Theory]
    [InlineData("ExplorerQuickFind", "ExplorerQuickFindWindow.xaml", "ResultActionPopup", "ResultDetailsPopup")]
    [InlineData("FileDialogPicker", "FileDialogJumpPickerWindow.xaml", "JumpActionPopup", "JumpPreviewPopup")]
    [InlineData("Popup", "PopupWindow.xaml", "ContextPopup", "EntryPreviewPopup")]
    public void PanelFamilies_KeepActionsOpenAlongsideHiddenByDefaultDetails(
        string folder,
        string file,
        string actionName,
        string detailsName)
    {
        var document = XDocument.Load(PresentationPath(folder, file));
        var action = FindPopup(document, actionName);
        var details = FindPopup(document, detailsName);

        Assert.Equal("True", (string?)action.Attribute("StaysOpen"));
        Assert.Equal("True", (string?)details.Attribute("StaysOpen"));
        Assert.Null(details.Attribute("IsOpen"));
    }

    [Theory]
    [InlineData("ExplorerQuickFind", "ExplorerQuickFindWindow.xaml")]
    [InlineData("FileDialogPicker", "FileDialogJumpPickerWindow.xaml")]
    public void ConvertedPanelFamilies_DoNotRetainNativeContextMenus(string folder, string file)
    {
        var document = XDocument.Load(PresentationPath(folder, file));

        Assert.Empty(document.Descendants(Presentation + "ContextMenu"));
    }

    [Theory]
    [InlineData("ExplorerQuickFind", "ExplorerQuickFindWindow.AuxiliaryPopups.cs")]
    [InlineData("FileDialogPicker", "FileDialogJumpPickerWindow.Preview.cs")]
    [InlineData("Popup", "PopupWindow.ContextMenu.Navigation.cs")]
    public void PanelFamilies_UseSharedItemFollowPositioner(string folder, string file)
    {
        var source = File.ReadAllText(PresentationPath(folder, file));

        Assert.Contains("FloatingItemPopupPositioner.Position(", source, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ExplorerQuickFind", "ExplorerQuickFindWindow.xaml", "ResultsList", "ResultsListItem_MouseEnter")]
    [InlineData("FileDialogPicker", "FileDialogJumpPickerWindow.xaml", "ItemsList", "ItemsListItem_MouseEnter")]
    [InlineData("Popup", "PopupWindow.xaml", "ItemsList", "ItemsListItem_MouseEnter")]
    public void MainPanelRows_TriggerActionPanelFollowOnMouseEnter(
        string folder,
        string file,
        string listName,
        string handlerName)
    {
        var document = XDocument.Load(PresentationPath(folder, file));
        var list = document.Descendants(Presentation + "ListBox")
            .Single(element => (string?)element.Attribute(Xaml + "Name") == listName);
        var eventSetter = list
            .Descendants(Presentation + "EventSetter")
            .Single(element => (string?)element.Attribute("Event") == "MouseEnter");

        Assert.Equal(handlerName, (string?)eventSetter.Attribute("Handler"));
        Assert.Empty(list.Attributes("MouseMove"));
        Assert.Empty(list.Attributes("PreviewMouseMove"));
    }

    [Fact]
    public void FileJumpFloatingPopups_RegisterTheirNativeOutsideClickBoundary()
    {
        var document = XDocument.Load(PresentationPath("FileDialogPicker", "FileDialogJumpPickerWindow.xaml"));
        var action = FindPopup(document, "JumpActionPopup");
        var details = FindPopup(document, "JumpPreviewPopup");
        var hookSource = File.ReadAllText(PresentationPath(
            "FileDialogPicker",
            "FileDialogJumpPickerWindow.Hooks.cs"));

        foreach (var popup in new[] { action, details })
        {
            Assert.Equal("JumpAuxiliaryPopup_Opened", (string?)popup.Attribute("Opened"));
            Assert.Equal("JumpAuxiliaryPopup_Closed", (string?)popup.Attribute("Closed"));
        }
        Assert.Contains("_auxiliaryPopupBoundary.ContainsRoot(rootHwnd)", hookSource, StringComparison.Ordinal);
    }

    [Fact]
    public void FileJump_FirstFrameUsesBoundedVirtualizationAndDeferredRichVisuals()
    {
        var document = XDocument.Load(PresentationPath(
            "FileDialogPicker",
            "FileDialogJumpPickerWindow.xaml"));
        var list = document.Descendants(Presentation + "ListBox")
            .Single(element => (string?)element.Attribute(Xaml + "Name") == "ItemsList");
        var mainBorder = document.Descendants(Presentation + "Border")
            .Single(element => (string?)element.Attribute(Xaml + "Name") == "MainBorder");
        var placement = File.ReadAllText(PresentationPath(
            "FileDialogPicker",
            "FileDialogJumpPickerWindow.Placement.cs"));

        Assert.Equal("True", (string?)list.Attribute("VirtualizingPanel.IsVirtualizing"));
        Assert.Equal("Recycling", (string?)list.Attribute("VirtualizingPanel.VirtualizationMode"));
        Assert.Equal("0", (string?)list.Attribute("VirtualizingPanel.CacheLength"));
        Assert.Contains(
            document.Descendants(Presentation + "DataTemplate"),
            template => (string?)template.Attribute(Xaml + "Key") == "FileJumpFullRowTemplate");
        Assert.Contains(
            document.Descendants(Presentation + "Border"),
            border => (string?)border.Attribute(Xaml + "Name") == "MainShadowOuter");
        Assert.Contains("RestoreDeferredPresentationVisuals", placement, StringComparison.Ordinal);
        Assert.Empty(mainBorder.Elements(Presentation + "Border.Effect"));
    }

    [Fact]
    public void ClipboardFloatingPopupsParticipateInNativeOutsideClickBoundary()
    {
        var initializationSource = File.ReadAllText(PresentationPath("Popup", "PopupWindow.xaml.cs"));
        var hookSource = File.ReadAllText(PresentationPath("Popup", "PopupWindow.MouseHook.Popup.cs"));

        Assert.Contains("_floatingPopupBoundary.Register(popup)", initializationSource, StringComparison.Ordinal);
        Assert.Contains("_floatingPopupBoundary.ContainsRoot(rootHwnd)", hookSource, StringComparison.Ordinal);
    }

    [Fact]
    public void ActionMenuHosts_UseUnifiedTreeDismissalWhenTheirWindowHides()
    {
        var clipboardNavigation = File.ReadAllText(PresentationPath(
            "Popup",
            "PopupWindow.ContextMenu.Navigation.cs"));
        var quickFindWindow = File.ReadAllText(PresentationPath(
            "ExplorerQuickFind",
            "ExplorerQuickFindWindow.xaml.cs"));
        var fileJumpWindow = File.ReadAllText(PresentationPath(
            "FileDialogPicker",
            "FileDialogJumpPickerWindow.xaml.cs"));
        var fileJumpLifecycle = File.ReadAllText(PresentationPath(
            "FileDialogPicker",
            "FileDialogJumpPickerWindow.Lifecycle.cs"));

        Assert.Contains("ContextMenuView.DismissMenuTree()", clipboardNavigation, StringComparison.Ordinal);
        Assert.Contains("ResultActionMenuView.DismissMenuTree()", quickFindWindow, StringComparison.Ordinal);
        Assert.Contains("IsVisibleChanged +=", fileJumpWindow, StringComparison.Ordinal);
        Assert.Contains("DismissTransientPopups();", fileJumpWindow, StringComparison.Ordinal);
        Assert.Contains("JumpActionMenuView.DismissMenuTree()", fileJumpLifecycle, StringComparison.Ordinal);
    }

    [Fact]
    public void NativeOutsideClickBoundaries_IncludeDynamicSubMenus()
    {
        var clipboardWindow = File.ReadAllText(PresentationPath("Popup", "PopupWindow.xaml.cs"));
        var clipboardMouseHook = File.ReadAllText(PresentationPath(
            "Popup",
            "PopupWindow.MouseHook.Popup.cs"));
        var fileJumpWindow = File.ReadAllText(PresentationPath(
            "FileDialogPicker",
            "FileDialogJumpPickerWindow.xaml.cs"));

        Assert.Contains(
            "ContextMenuView.BindPopup(ContextPopup, _floatingPopupBoundary)",
            clipboardWindow,
            StringComparison.Ordinal);
        Assert.Contains(
            "JumpActionMenuView.BindPopup(JumpActionPopup, _auxiliaryPopupBoundary)",
            fileJumpWindow,
            StringComparison.Ordinal);
        Assert.DoesNotContain("!_isContextPopupOpen", clipboardMouseHook, StringComparison.Ordinal);
    }

    private static XElement FindPopup(XDocument document, string name) =>
        document.Descendants(Presentation + "Popup")
            .Single(element => (string?)element.Attribute(Xaml + "Name") == name);

    private static string PresentationPath(params string[] pathParts) =>
        Path.Combine(
            new[] { FindRepositoryRoot(), "src", "ClipboardX.Windows", "Presentation" }
                .Concat(pathParts)
                .ToArray());

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "clipboardx.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
