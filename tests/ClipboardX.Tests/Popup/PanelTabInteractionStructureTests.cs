using System.IO;
using System.Xml.Linq;

namespace ClipboardX.Tests;

public sealed class PanelTabInteractionStructureTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    [Fact]
    public void SharedPanelTabs_WrapWithoutDisablingTabItemFocus()
    {
        var document = LoadPresentationXaml("Shared", "SharedPopupStyles.xaml");
        var tabControlStyle = FindStyle(document, "PanelTabControlStyle");
        var tabItemStyle = FindStyle(document, "PanelTabItemStyle");

        Assert.NotNull(tabControlStyle.Descendants(Presentation + "WrapPanel")
            .SingleOrDefault(panel => (string?)panel.Attribute("IsItemsHost") == "True"));
        Assert.DoesNotContain(tabItemStyle.Elements(Presentation + "Setter"), setter =>
            (string?)setter.Attribute("Property") == "Focusable"
            && (string?)setter.Attribute("Value") == "False");
    }

    [Fact]
    public void BatchModeTabs_DoNotBindRightClickAction()
    {
        var popup = LoadPresentationXaml("Popup", "PopupWindow.xaml");
        var batchHeader = popup.Descendants(Presentation + "Border")
            .Single(element => (string?)element.Attribute(Xaml + "Name") == "BatchModeHeaderBorder");
        var source = File.ReadAllText(PresentationPath("Popup", "PopupWindow.BatchPasteMenu.cs"));

        Assert.Null(batchHeader.Attribute("MouseRightButtonUp"));
        Assert.DoesNotContain("BatchModeHeader_RightClick", source, StringComparison.Ordinal);
    }

    [Fact]
    public void PanelTabToolTips_ShowShortcutThenFunction()
    {
        var popup = LoadPresentationXaml("Popup", "PopupWindow.xaml");
        var fileJump = LoadPresentationXaml("FileDialogPicker", "FileDialogJumpPickerWindow.xaml");
        var tabItems = FindTabItems(popup, "TypeFilterTabs")
            .Concat(FindTabItems(popup, "BatchModeTabs"))
            .Concat(FindTabItems(fileJump, "FileJumpFilterTabs"));

        foreach (var tabItem in tabItems)
        {
            var lines = ((string?)tabItem.Attribute("ToolTip"))?.Split('\n');
            Assert.NotNull(lines);
            Assert.Equal(2, lines.Length);
            Assert.StartsWith("快捷键：", lines[0], StringComparison.Ordinal);
            Assert.StartsWith("功能：", lines[1], StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("1 普通", "BatchModeNormalTabItemStyle", "BatchModeNormalHoverFill", "#139493")]
    [InlineData("2 FIFO", "BatchModeFifoTabItemStyle", "BatchModeFifoHoverFill", "#2563EB")]
    [InlineData("3 LIFO", "BatchModeLifoTabItemStyle", "BatchModeLifoHoverFill", "#CA8A04")]
    public void BatchModeTabs_HoverWithTheirTargetModeColor(
        string header,
        string styleKey,
        string brushKey,
        string expectedColor)
    {
        var styles = LoadPresentationXaml("Shared", "SharedPopupStyles.xaml");
        var popup = LoadPresentationXaml("Popup", "PopupWindow.xaml");
        var tabItem = FindTabItems(popup, "BatchModeTabs")
            .Single(element => (string?)element.Attribute("Header") == header);
        var style = FindStyle(styles, styleKey);
        var hoverTrigger = style.Descendants(Presentation + "MultiTrigger").Single();
        var backgroundSetter = hoverTrigger.Elements(Presentation + "Setter")
            .Single(setter => (string?)setter.Attribute("Property") == "Background");
        var brush = styles.Descendants(Presentation + "SolidColorBrush")
            .Single(element => (string?)element.Attribute(Xaml + "Key") == brushKey);

        Assert.Equal($"{{StaticResource {styleKey}}}", (string?)tabItem.Attribute("Style"));
        Assert.Equal($"{{StaticResource {brushKey}}}", (string?)backgroundSetter.Attribute("Value"));
        Assert.Equal(expectedColor, (string?)brush.Attribute("Color"));
        Assert.Contains(hoverTrigger.Descendants(Presentation + "Condition"), condition =>
            (string?)condition.Attribute("Property") == "IsMouseOver"
            && (string?)condition.Attribute("Value") == "True");
    }

    [Theory]
    [InlineData("Popup", "PopupWindow.xaml", "TypeFilterTabs", 5)]
    [InlineData("FileDialogPicker", "FileDialogJumpPickerWindow.xaml", "FileJumpFilterTabs", 3)]
    [InlineData("ExplorerQuickFind", "ExplorerQuickFindWindow.xaml", "QuickFindFilterTabs", 3)]
    public void ItemTypeTabs_ShowSemanticLogoWithMatchingTextColor(
        string folder,
        string file,
        string tabControlName,
        int expectedCount)
    {
        var document = LoadPresentationXaml(folder, file);
        var tabItems = FindTabItems(document, tabControlName).ToArray();

        Assert.Equal(expectedCount, tabItems.Length);
        foreach (var tabItem in tabItems)
        {
            var header = tabItem.Element(Presentation + "TabItem.Header");
            var image = header?.Descendants(Presentation + "Image").Single();
            var text = header?.Descendants(Presentation + "TextBlock").Single();
            var icon = (string?)image?.Attribute("Source");
            var color = (string?)text?.Attribute("Tag");

            Assert.NotNull(header);
            Assert.StartsWith("{local:SvgIcon Kind=", icon, StringComparison.Ordinal);
            Assert.Equal(icon?.Replace("SvgIcon Kind=", "SvgIconColor Kind=", StringComparison.Ordinal), color);
            Assert.Equal("{StaticResource PanelTabHeaderTextStyle}", (string?)text?.Attribute("Style"));
        }
    }

    [Fact]
    public void SelectedItemTypeTab_TextUsesItsLogoMainColor()
    {
        var styles = LoadPresentationXaml("Shared", "SharedPopupStyles.xaml");
        var style = FindStyle(styles, "PanelTabHeaderTextStyle");
        var selectedTrigger = style.Descendants(Presentation + "DataTrigger")
            .Single(trigger => ((string?)trigger.Attribute("Binding"))?.Contains("IsSelected", StringComparison.Ordinal) == true);
        var foreground = selectedTrigger.Elements(Presentation + "Setter")
            .Single(setter => (string?)setter.Attribute("Property") == "Foreground");

        Assert.Equal("True", (string?)selectedTrigger.Attribute("Value"));
        Assert.Equal("{Binding Tag, RelativeSource={RelativeSource Self}}", (string?)foreground.Attribute("Value"));
    }

    [Fact]
    public void ClipboardItemSelectionAndHoverOutlines_UseCurrentBatchModeColor()
    {
        var styles = LoadPresentationXaml("Shared", "SharedPopupStyles.xaml");
        var listStyle = FindStyle(styles, "PanelListBoxItemStyle");
        var outlines = listStyle.Descendants(Presentation + "Rectangle")
            .Where(rectangle => (string?)rectangle.Attribute(Xaml + "Name") is "SelectedOutline" or "HoverOutline")
            .ToArray();
        var chromeSource = File.ReadAllText(PresentationPath("Popup", "PopupWindow.BatchPasteChrome.cs"));

        Assert.Equal(2, outlines.Length);
        Assert.All(outlines, outline =>
            Assert.Equal("{DynamicResource PanelItemOutlineBrush}", (string?)outline.Attribute("Stroke")));
        Assert.Contains("Resources[\"PanelItemOutlineBrush\"] = fill;", chromeSource, StringComparison.Ordinal);
        Assert.Contains("TrayIconSvg.GetModeMainHex(mode)", chromeSource, StringComparison.Ordinal);
    }

    private static IEnumerable<XElement> FindTabItems(XDocument document, string tabControlName) =>
        document.Descendants(Presentation + "TabControl")
            .Single(element => (string?)element.Attribute(Xaml + "Name") == tabControlName)
            .Elements(Presentation + "TabItem");

    private static XElement FindStyle(XDocument document, string key) =>
        document.Descendants(Presentation + "Style")
            .Single(element => (string?)element.Attribute(Xaml + "Key") == key);

    private static XDocument LoadPresentationXaml(params string[] pathParts) =>
        XDocument.Load(PresentationPath(pathParts));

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
