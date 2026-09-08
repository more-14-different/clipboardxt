using System;
using System.Windows;

namespace ClipboardManager;

public partial class ExplorerQuickFindWindow
{
    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;
        UpdatePrimaryHints(settings);
        Width = settings.ExplorerQuickFindWidth;
        MaxHeight = settings.ExplorerQuickFindMaxHeight;
        if (settings.ExplorerQuickFindHeight > 0)
        {
            UserHasResized = true;
            SizeToContent = SizeToContent.Manual;
            Height = settings.ExplorerQuickFindHeight;
        }
    }

    private void SaveSize()
    {
        if (_settings == null) return;
        _settings.ExplorerQuickFindWidth = Width;
        _settings.ExplorerQuickFindMaxHeight = MaxHeight;
        if (UserHasResized && ActualHeight > 0)
            _settings.ExplorerQuickFindHeight = ActualHeight;
        _settings.Save();
    }

    protected override void OnWindowSizeMoveEnded()
    {
        SaveSize();
    }
}
