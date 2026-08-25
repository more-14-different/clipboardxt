using System.Windows;
using System.Windows.Controls;

namespace ClipboardManager;

public partial class PopupWindow : Window
{
    private void BatchModeTabs_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.Source != BatchModeTabs) return;
        var mode = BatchPasteModeController.FromTabIndex(BatchModeTabs.SelectedIndex);
        if (mode != GetBatchMode())
            SetBatchPasteMode(mode);
    }

    private BatchPasteQueueMode GetBatchMode() => _batchPasteMode.Mode;

    private void SetBatchPasteMode(BatchPasteQueueMode mode)
    {
        if (_appSettings == null) return;
#if CLIPX_CLIPBOARD
        _batchPasteCompletion.ClearAwaitingSwitchOff();
#endif
        var transition = _batchPasteMode.Set(mode);
        _appSettings.BatchPasteMode = mode.ToString();
        if (mode == BatchPasteQueueMode.Off)
        {
            _batchQueue.Clear();
#if CLIPX_CLIPBOARD
            if (_batchQueueProviderSession != null)
            {
                _ = _batchQueueProviderSession.DisposeAsync();
                _batchQueueProviderSession = null;
            }
#endif
        }
        _appSettings.Save();
        UpdateBatchHeaderUi();
        UpdateBatchOrderProperties();
        RefreshFilter();
#if CLIPX_CLIPBOARD
        SyncBatchPasteKeyboardHook();
#endif
        if (transition.Changed)
        {
            var soundPath = mode switch
            {
                BatchPasteQueueMode.Fifo => _appSettings.FifoModeSoundPath,
                BatchPasteQueueMode.Lifo => _appSettings.LifoModeSoundPath,
                _ => _appSettings.NormalModeSoundPath
            };
            ClipboardManager.Services.NotificationSoundPlayer.Play(soundPath);
            BatchPasteModeChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>顺序：普通（关队列）→ LIFO → FIFO → 普通。全局快捷键由 App 侧消息窗口注册；顶栏标签可直接选择。</summary>
    public void CycleBatchPasteMode()
    {
        if (!_batchPasteMode.TryGetNextCycleMode(Environment.TickCount64, out var next))
            return;
        SetBatchPasteMode(next);
    }
}
