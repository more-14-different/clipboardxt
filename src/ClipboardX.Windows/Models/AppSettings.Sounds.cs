namespace ClipboardManager;

public partial class AppSettings
{
    public const string DefaultCopyStartedSoundPath = @"Sounds\copy-start.wav";
    public const string DefaultCopySucceededSoundPath = @"Sounds\copy-success.wav";
    public const string DefaultPasteStartedSoundPath = @"Sounds\paste-start.wav";
    public const string DefaultPasteSucceededSoundPath = @"Sounds\paste-success.wav";
    public const string DefaultNormalModeSoundPath = @"Sounds\mode-normal.wav";
    public const string DefaultFifoModeSoundPath = @"Sounds\mode-fifo.wav";
    public const string DefaultLifoModeSoundPath = @"Sounds\mode-lifo.wav";

    /// <summary>剪贴板监控开始处理一次外部复制时播放；空字符串表示不播放。</summary>
    public string CopyStartedSoundPath { get; set; } = DefaultCopyStartedSoundPath;

    /// <summary>外部复制内容成功写入历史后播放；空字符串表示不播放。</summary>
    public string CopySucceededSoundPath { get; set; } = DefaultCopySucceededSoundPath;

    /// <summary>检测到全局粘贴快捷键或 ClipboardX 开始一次粘贴操作时播放；空字符串表示不播放。</summary>
    public string PasteStartedSoundPath { get; set; } = DefaultPasteStartedSoundPath;

    /// <summary>全局粘贴快捷键松开或 ClipboardX 已将粘贴操作发送到目标窗口后播放；空字符串表示不播放。</summary>
    public string PasteSucceededSoundPath { get; set; } = DefaultPasteSucceededSoundPath;

    /// <summary>切换到普通模式时播放；空字符串表示不播放。</summary>
    public string NormalModeSoundPath { get; set; } = DefaultNormalModeSoundPath;

    /// <summary>切换到 FIFO 模式时播放；空字符串表示不播放。</summary>
    public string FifoModeSoundPath { get; set; } = DefaultFifoModeSoundPath;

    /// <summary>切换到 LIFO 模式时播放；空字符串表示不播放。</summary>
    public string LifoModeSoundPath { get; set; } = DefaultLifoModeSoundPath;
}
