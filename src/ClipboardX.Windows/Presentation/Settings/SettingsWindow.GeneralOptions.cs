using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace ClipboardManager;

public partial class SettingsWindow : Window
{
    private void RememberClipboardPanelOperationStateCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingRememberClipboardPanelOperationState = !_pendingRememberClipboardPanelOperationState;
        UpdateRememberPanelOperationStateTexts();
    }

    private void RememberFileJumpPanelOperationStateCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingRememberFileJumpPanelOperationState = !_pendingRememberFileJumpPanelOperationState;
        UpdateRememberPanelOperationStateTexts();
    }

    private void RememberExplorerQuickFindPanelOperationStateCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingRememberExplorerQuickFindPanelOperationState = !_pendingRememberExplorerQuickFindPanelOperationState;
        UpdateRememberPanelOperationStateTexts();
    }

    private void RememberClipboardHotkeyPanelOperationStateCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingRememberClipboardHotkeyPanelOperationStateOverride =
            CyclePanelOperationStateOverride(_pendingRememberClipboardHotkeyPanelOperationStateOverride);
        UpdateRememberPanelOperationStateTexts();
    }

    private void RememberManualFileJumpPanelOperationStateCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingRememberManualFileJumpPanelOperationStateOverride =
            CyclePanelOperationStateOverride(_pendingRememberManualFileJumpPanelOperationStateOverride);
        UpdateRememberPanelOperationStateTexts();
    }

    private void RememberAutomaticFileJumpPanelOperationStateCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingRememberAutomaticFileJumpPanelOperationStateOverride =
            CyclePanelOperationStateOverride(_pendingRememberAutomaticFileJumpPanelOperationStateOverride);
        UpdateRememberPanelOperationStateTexts();
    }

    private void RememberTargetFolderPanelOperationStateCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingRememberTargetFolderPanelOperationStateOverride =
            CyclePanelOperationStateOverride(_pendingRememberTargetFolderPanelOperationStateOverride);
        UpdateRememberPanelOperationStateTexts();
    }

    private void RememberExplorerTypingQuickFindPanelOperationStateCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingRememberExplorerTypingQuickFindPanelOperationStateOverride =
            CyclePanelOperationStateOverride(_pendingRememberExplorerTypingQuickFindPanelOperationStateOverride);
        UpdateRememberPanelOperationStateTexts();
    }

    private void RememberExplorerHotkeyQuickFindPanelOperationStateCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingRememberExplorerHotkeyQuickFindPanelOperationStateOverride =
            CyclePanelOperationStateOverride(_pendingRememberExplorerHotkeyQuickFindPanelOperationStateOverride);
        UpdateRememberPanelOperationStateTexts();
    }

    private static bool? CyclePanelOperationStateOverride(bool? value) => value switch
    {
        null => true,
        true => false,
        false => null
    };

    private static string PanelOperationStateOverrideDisplayName(bool? value) => value switch
    {
        true => "保留",
        false => "不保留",
        null => "跟随分类"
    };

    private void UpdateRememberPanelOperationStateTexts()
    {
        RememberClipboardPanelOperationStateText.Text =
            _pendingRememberClipboardPanelOperationState ? "保留" : "不保留";
        RememberFileJumpPanelOperationStateText.Text =
            _pendingRememberFileJumpPanelOperationState ? "保留" : "不保留";
        RememberExplorerQuickFindPanelOperationStateText.Text =
            _pendingRememberExplorerQuickFindPanelOperationState ? "保留" : "不保留";
        RememberClipboardHotkeyPanelOperationStateText.Text =
            PanelOperationStateOverrideDisplayName(_pendingRememberClipboardHotkeyPanelOperationStateOverride);
        RememberManualFileJumpPanelOperationStateText.Text =
            PanelOperationStateOverrideDisplayName(_pendingRememberManualFileJumpPanelOperationStateOverride);
        RememberAutomaticFileJumpPanelOperationStateText.Text =
            PanelOperationStateOverrideDisplayName(_pendingRememberAutomaticFileJumpPanelOperationStateOverride);
        RememberTargetFolderPanelOperationStateText.Text =
            PanelOperationStateOverrideDisplayName(_pendingRememberTargetFolderPanelOperationStateOverride);
        RememberExplorerTypingQuickFindPanelOperationStateText.Text =
            PanelOperationStateOverrideDisplayName(_pendingRememberExplorerTypingQuickFindPanelOperationStateOverride);
        RememberExplorerHotkeyQuickFindPanelOperationStateText.Text =
            PanelOperationStateOverrideDisplayName(_pendingRememberExplorerHotkeyQuickFindPanelOperationStateOverride);
    }

    private static string ThemeDisplayName(string t) => t switch
    {
        "Dark" => "暗色",
        "Light" => "亮色",
        _ => "跟随系统"
    };

    private static string PositionDisplayName(string p) => p switch
    {
        "Mouse" => "鼠标处",
        _ => "光标处"
    };

    private void ThemeCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingTheme = _pendingTheme switch
        {
            "System" => "Dark",
            "Dark" => "Light",
            _ => "System"
        };
        ThemeText.Text = ThemeDisplayName(_pendingTheme);
        ThemeManager.Apply(_pendingTheme);
    }

    private void PositionCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingPosition = _pendingPosition == "Caret" ? "Mouse" : "Caret";
        PositionText.Text = PositionDisplayName(_pendingPosition);
    }

    private void ClickHideCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingHideOnClick = !_pendingHideOnClick;
        ClickHideText.Text = _pendingHideOnClick ? "任意点击隐藏" : "仅切换应用隐藏";
    }

    private void StartupCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingRunAtStartup = !_pendingRunAtStartup;
        StartupText.Text = _pendingRunAtStartup ? "开启" : "关闭";
    }

    private void RunAsAdminCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingRunAsAdministrator = !_pendingRunAsAdministrator;
        RunAsAdminText.Text = _pendingRunAsAdministrator ? "开启" : "关闭";
    }

    private void CheckUpdateOnStartupCycle_Click(object sender, RoutedEventArgs e)
    {
        _pendingCheckUpdatesOnStartup = !_pendingCheckUpdatesOnStartup;
        CheckUpdateOnStartupText.Text = _pendingCheckUpdatesOnStartup ? "开启" : "关闭";
    }

    private void ReplaceSystemWinV_Click(object sender, RoutedEventArgs e)
    {
        _pendingReplaceSystemWinV = !_pendingReplaceSystemWinV;
        ReplaceSystemWinVText.Text = _pendingReplaceSystemWinV ? "开启" : "关闭";
    }

    private void ClearHistoryOnExit_Click(object sender, RoutedEventArgs e)
    {
        _pendingClearHistoryOnExit = !_pendingClearHistoryOnExit;
        ClearHistoryOnExitText.Text = _pendingClearHistoryOnExit ? "开启" : "关闭";
    }
}

