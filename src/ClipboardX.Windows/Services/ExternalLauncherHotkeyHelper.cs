namespace ClipboardManager;

/// <summary>
/// 外部无焦点 launcher / AHK 使用的私有功能键载波。
/// ClipboardX 的任何键盘 owner 都必须在配对 KeyUp 跟踪之前无条件放行，
/// 否则会切断后续 launcher 的输入协议。
/// </summary>
internal static class ExternalLauncherHotkeyHelper
{
    private const uint VkF10 = 0x79;
    private const uint VkF18 = 0x81;
    private const uint VkF24 = 0x87;

    internal static bool IsTriggerKey(uint virtualKey) =>
        virtualKey is >= VkF10 and <= VkF18 or VkF24;
}
