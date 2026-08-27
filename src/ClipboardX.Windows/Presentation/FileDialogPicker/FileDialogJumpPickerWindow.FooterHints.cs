using System.Windows;
using System.Windows.Input;
using ClipboardManager.Services;

namespace ClipboardManager;

public partial class FileDialogJumpPickerWindow : Window
{
    private void UpdateFooterHints()
    {
        var hints = FileJumpPickerHintCatalog.Build(new FileJumpPickerHintContext(
            IsTargetFolderMode,
            _isStandaloneMode,
            _autoForegroundStickyMode,
            _purpose.ActionLabel(),
            FileJumpPickerHotkeyMatcher.PanelModifierDisplayName(_settings.PanelModifierKey),
            _settings.FileJumpFavoriteHotkeyDisplayName,
            _settings.FileJumpEditPhraseHotkeyDisplayName,
            _settings.FileJumpRemoveRecentHotkeyDisplayName));

        FileJumpPrimaryHints.ItemsSource = hints.PrimaryHints;
        FooterHintsText.ItemsSource = hints.FooterHints;
        FileJumpShortcutHelpSubtitle.Text = hints.Subtitle;
        FileJumpShortcutHelpSections.ItemsSource = hints.Sections;
    }

    private void FileJumpShortcutHelpMore_Click(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        CloseJumpPreviewBubble();
        FileJumpShortcutHelpPopup.IsOpen = !FileJumpShortcutHelpPopup.IsOpen;
    }
}
