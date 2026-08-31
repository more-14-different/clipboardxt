using ClipboardManager;

namespace ClipboardX.Tests.Keyboard;

public sealed class PanelFileTransferHotkeyPolicyTests
{
    [Theory]
    [InlineData((int)ClipboardXPanelHotkeyKind.ExplorerCopyTo, true, (int)PanelFileTransferHotkeyAction.RequestCopy)]
    [InlineData((int)ClipboardXPanelHotkeyKind.ExplorerMoveTo, true, (int)PanelFileTransferHotkeyAction.RequestMove)]
    [InlineData((int)ClipboardXPanelHotkeyKind.ExplorerCopyTo, false, (int)PanelFileTransferHotkeyAction.Suppress)]
    [InlineData((int)ClipboardXPanelHotkeyKind.FileJump, true, (int)PanelFileTransferHotkeyAction.Suppress)]
    [InlineData((int)ClipboardXPanelHotkeyKind.Clipboard, true, (int)PanelFileTransferHotkeyAction.PassThrough)]
    [InlineData((int)ClipboardXPanelHotkeyKind.ExplorerQuickFind, true, (int)PanelFileTransferHotkeyAction.PassThrough)]
    [InlineData((int)ClipboardXPanelHotkeyKind.None, true, (int)PanelFileTransferHotkeyAction.NotHandled)]
    public void Resolve_EnforcesNestedPanelPriority(
        int trigger,
        bool canRequestTransfer,
        int expected)
    {
        Assert.Equal(
            (PanelFileTransferHotkeyAction)expected,
            PanelFileTransferHotkeyPolicy.Resolve(
                (ClipboardXPanelHotkeyKind)trigger,
                canRequestTransfer));
    }
}
