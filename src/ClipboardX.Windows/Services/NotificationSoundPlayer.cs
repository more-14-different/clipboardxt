using System.Collections.Concurrent;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Media;

namespace ClipboardManager.Services;

/// <summary>
/// 非阻塞播放短提示音。路径为空、文件不存在或解码失败时静默跳过，
/// 不允许音频故障影响复制、粘贴或模式切换主流程。
/// </summary>
internal static class NotificationSoundPlayer
{
    private const int MaxQueuedSounds = 8;
    private static readonly ConcurrentQueue<string> PendingWavPaths = new();
    private static readonly Queue<string> PendingPaths = [];
    private static MediaPlayer? _currentPlayer;
    private static int _wavWorkerRunning;

    public static void Play(string? configuredPath)
    {
        var path = ResolvePath(configuredPath);
        if (path == null) return;

        if (string.Equals(Path.GetExtension(path), ".wav", StringComparison.OrdinalIgnoreCase))
        {
            EnqueueWav(path);
            return;
        }

        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher == null) return;
        if (!dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => EnqueueResolved(path));
            return;
        }

        EnqueueResolved(path);
    }

    internal static string? ResolvePath(string? configuredPath)
    {
        if (string.IsNullOrWhiteSpace(configuredPath)) return null;
        try
        {
            var path = configuredPath.Trim().Trim('"');
            if (!Path.IsPathRooted(path))
                path = Path.Combine(AppContext.BaseDirectory, path);
            path = Path.GetFullPath(path);
            return File.Exists(path) ? path : null;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>WAV 使用 winmm 后台同步队列，避开 MediaPlayer 每次 Open/解码带来的启动延迟。</summary>
    private static void EnqueueWav(string path)
    {
        while (PendingWavPaths.Count >= MaxQueuedSounds)
            PendingWavPaths.TryDequeue(out _);
        PendingWavPaths.Enqueue(path);
        StartWavWorkerIfIdle();
    }

    private static void StartWavWorkerIfIdle()
    {
        if (Interlocked.Exchange(ref _wavWorkerRunning, 1) != 0) return;
        _ = Task.Run(() =>
        {
            try
            {
                while (PendingWavPaths.TryDequeue(out var path))
                {
                    try
                    {
                        using var player = new SoundPlayer(path);
                        player.Load();
                        player.PlaySync();
                    }
                    catch
                    {
                        // 单个声音失败不阻断后续通知。
                    }
                }
            }
            finally
            {
                Interlocked.Exchange(ref _wavWorkerRunning, 0);
                if (!PendingWavPaths.IsEmpty)
                    StartWavWorkerIfIdle();
            }
        });
    }

    private static void EnqueueResolved(string path)
    {
        while (PendingPaths.Count >= MaxQueuedSounds)
            PendingPaths.Dequeue();
        PendingPaths.Enqueue(path);
        StartNextIfIdle();
    }

    private static void StartNextIfIdle()
    {
        if (_currentPlayer != null || PendingPaths.Count == 0) return;

        MediaPlayer? player = null;
        try
        {
            player = new MediaPlayer { Volume = 0.72 };
            _currentPlayer = player;
            void ClosePlayer()
            {
                if (player == null) return;
                var closingPlayer = player;
                closingPlayer.Close();
                if (ReferenceEquals(_currentPlayer, closingPlayer))
                    _currentPlayer = null;
                player = null;
                StartNextIfIdle();
            }

            player.MediaEnded += (_, _) => ClosePlayer();
            player.MediaFailed += (_, _) => ClosePlayer();
            player.Open(new Uri(PendingPaths.Dequeue(), UriKind.Absolute));
            player.Play();
        }
        catch
        {
            if (player != null)
            {
                player.Close();
                if (ReferenceEquals(_currentPlayer, player))
                    _currentPlayer = null;
            }
            StartNextIfIdle();
        }
    }
}
