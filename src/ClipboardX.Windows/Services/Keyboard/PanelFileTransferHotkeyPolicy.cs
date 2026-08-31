namespace ClipboardManager;

internal enum PanelFileTransferHotkeyAction
{
    NotHandled,
    PassThrough,
    Suppress,
    RequestCopy,
    RequestMove,
}

internal static class PanelFileTransferHotkeyPolicy
{
    internal static PanelFileTransferHotkeyAction Resolve(
        ClipboardXPanelHotkeyKind trigger,
        bool canRequestTransfer) => trigger switch
        {
            ClipboardXPanelHotkeyKind.None => PanelFileTransferHotkeyAction.NotHandled,
            ClipboardXPanelHotkeyKind.Clipboard or ClipboardXPanelHotkeyKind.ExplorerQuickFind =>
                PanelFileTransferHotkeyAction.PassThrough,
            ClipboardXPanelHotkeyKind.ExplorerCopyTo when canRequestTransfer =>
                PanelFileTransferHotkeyAction.RequestCopy,
            ClipboardXPanelHotkeyKind.ExplorerMoveTo when canRequestTransfer =>
                PanelFileTransferHotkeyAction.RequestMove,
            _ => PanelFileTransferHotkeyAction.Suppress,
        };
}
