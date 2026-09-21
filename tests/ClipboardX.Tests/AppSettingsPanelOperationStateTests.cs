using System.Text.Json;
using ClipboardManager;

namespace ClipboardX.Tests;

public sealed class AppSettingsPanelOperationStateTests
{
    [Fact]
    public void ExplorerQuickFindDefaults_AreScopedByOpeningGesture()
    {
        var store = new PanelOperationStateStore();

        var typing = store.GetExplorerQuickFind(ExplorerQuickFindPanelOperationKind.Typing);
        var hotkey = store.GetExplorerQuickFind(ExplorerQuickFindPanelOperationKind.Hotkey);

        Assert.Equal((int)ExplorerQuickFindLocationFilterMode.CurrentFolder, typing.LocationFilterMode);
        Assert.Equal((int)ExplorerQuickFindLocationFilterMode.All, hotkey.LocationFilterMode);
    }

    [Fact]
    public void ExplorerQuickFindState_RetainsAllThreeFilterAxes()
    {
        var store = new PanelOperationStateStore();

        store.SetExplorerQuickFind(
            ExplorerQuickFindPanelOperationKind.Hotkey,
            "needle",
            filterMode: 3,
            locationFilterMode: 2,
            itemTypeFilterMode: 1);

        var state = store.GetExplorerQuickFind(ExplorerQuickFindPanelOperationKind.Hotkey);
        Assert.Equal("needle", state.Query);
        Assert.Equal(3, state.FilterMode);
        Assert.Equal(2, state.LocationFilterMode);
        Assert.Equal(1, state.ItemTypeFilterMode);
    }

    [Fact]
    public void CompatibilityDefaults_LegacySwitchBecomesEveryGroupDefault()
    {
        using var document = JsonDocument.Parse("""{"RememberPanelOperationState":false}""");
        var settings = JsonSerializer.Deserialize<AppSettings>(document.RootElement.GetRawText())!;

        AppSettings.ApplyCompatibilityDefaults(settings, document.RootElement);

        Assert.False(settings.RememberClipboardPanelOperationState);
        Assert.False(settings.RememberFileJumpPanelOperationState);
        Assert.False(settings.RememberExplorerQuickFindPanelOperationState);
        Assert.Null(settings.RememberClipboardHotkeyPanelOperationStateOverride);
        Assert.Null(settings.RememberManualFileJumpPanelOperationStateOverride);
        Assert.Null(settings.RememberAutomaticFileJumpPanelOperationStateOverride);
        Assert.Null(settings.RememberTargetFolderPanelOperationStateOverride);
        Assert.Null(settings.RememberExplorerTypingQuickFindPanelOperationStateOverride);
        Assert.Null(settings.RememberExplorerHotkeyQuickFindPanelOperationStateOverride);
    }

    [Fact]
    public void CompatibilityDefaults_DetailedValuesWinRegardlessOfJsonPropertyOrder()
    {
        const string json = """
            {
              "RememberClipboardPanelOperationState": true,
              "RememberFileJumpPanelOperationState": false,
              "RememberExplorerQuickFindPanelOperationState": true,
              "RememberManualFileJumpPanelOperationStateOverride": true,
              "RememberAutomaticFileJumpPanelOperationStateOverride": false,
              "RememberExplorerHotkeyQuickFindPanelOperationStateOverride": false,
              "RememberPanelOperationState": false
            }
            """;
        using var document = JsonDocument.Parse(json);
        var settings = JsonSerializer.Deserialize<AppSettings>(json)!;

        AppSettings.ApplyCompatibilityDefaults(settings, document.RootElement);

        Assert.True(settings.RememberClipboardPanelOperationState);
        Assert.False(settings.RememberFileJumpPanelOperationState);
        Assert.True(settings.RememberExplorerQuickFindPanelOperationState);
        Assert.True(settings.RememberManualFileJumpPanelOperationStateOverride);
        Assert.False(settings.RememberAutomaticFileJumpPanelOperationStateOverride);
        Assert.False(settings.RememberExplorerHotkeyQuickFindPanelOperationStateOverride);
        Assert.True(settings.ShouldRememberManualFileJumpPanelOperationState);
        Assert.False(settings.ShouldRememberAutomaticFileJumpPanelOperationState);
        Assert.False(settings.ShouldRememberExplorerHotkeyQuickFindPanelOperationState);
        Assert.True(settings.ShouldRememberExplorerTypingQuickFindPanelOperationState);
    }
}
