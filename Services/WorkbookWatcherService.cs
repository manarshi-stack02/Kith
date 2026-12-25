using System.IO;
using System.Security.Cryptography;

namespace Kith.Services;

/// <summary>
/// Watches one workbook path and reports content changes made outside Kith.
/// This service deliberately has no WPF or dispatcher dependencies.
/// </summary>
public sealed class WorkbookWatcherService : IDisposable
{
    private static readonly TimeSpan DebounceDelay = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan InternalWriteCooldown = TimeSpan.FromMilliseconds(1000);

    private readonly object _gate = new();
    private readonly Timer _debounceTimer;

    private FileSystemWatcher? _watcher;
    private string? _targetPath;
    private string? _fingerprint;
    private DateTime _suppressEventsUntilUtc;
    private int _suppressionCount;
    private bool _disposed;

    public event EventHandler? ExternalChangeDetected;

    public WorkbookWatcherService()
    {
        _debounceTimer = new Timer(
            OnDebounceElapsed,
            null,
            Timeout.InfiniteTimeSpan,
            Timeout.InfiniteTimeSpan);
    }

    public void Watch(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);

        var fullPath = Path.GetFullPath(filePath);
        var directory = Path.GetDirectoryName(fullPath);

        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            throw new DirectoryNotFoundException(
                "The workbook directory does not exist.");

        lock (_gate)
        {
            ThrowIfDisposed();
            StopWatcherCore();

            _targetPath = fullPath;
            _fingerprint = ComputeFingerprintWithRetry(fullPath);
            _suppressEventsUntilUtc = DateTime.MinValue;
            _suppressionCount = 0;

            var watcher = new FileSystemWatcher(directory)
            {
                Filter = "*",
                NotifyFilter =
                    NotifyFilters.LastWrite |
                    NotifyFilters.FileName |
                    NotifyFilters.Size |
                    NotifyFilters.CreationTime,
                IncludeSubdirectories = false,
                EnableRaisingEvents = false
            };

            watcher.Changed += Watcher_Changed;
            watcher.Created += Watcher_Created;
            watcher.Renamed += Watcher_Renamed;

            _watcher = watcher;
            watcher.EnableRaisingEvents = true;
        }
    }

    public IDisposable SuppressInternalWrites()
    {
        lock (_gate)
        {
            ThrowIfDisposed();
            _suppressionCount++;
            _debounceTimer.Change(
                Timeout.InfiniteTimeSpan,
                Timeout.InfiniteTimeSpan);
        }

        return new SuppressionScope(this);
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            StopWatcherCore();
            _targetPath = null;
            _fingerprint = null;
            _suppressionCount = 0;
            _suppressEventsUntilUtc = DateTime.MinValue;
        }
    }

    private void Watcher_Changed(object sender, FileSystemEventArgs e) =>
        ScheduleVerification(e.FullPath);

    private void Watcher_Created(object sender, FileSystemEventArgs e) =>
        ScheduleVerification(e.FullPath);

    private void Watcher_Renamed(object sender, RenamedEventArgs e) =>
        ScheduleVerification(e.FullPath);

    private void ScheduleVerification(string changedPath)
    {
        lock (_gate)
        {
            if (_disposed ||
                _targetPath is null ||
                !string.Equals(
                    Path.GetFullPath(changedPath),
                    _targetPath,
                    StringComparison.OrdinalIgnoreCase) ||
                _suppressionCount > 0 ||
                DateTime.UtcNow < _suppressEventsUntilUtc)
            {
                return;
            }

            _debounceTimer.Change(
                DebounceDelay,
                Timeout.InfiniteTimeSpan);
        }
    }

    private void OnDebounceElapsed(object? state)
    {
        string? targetPath;

        lock (_gate)
        {
            if (_disposed ||
                _targetPath is null ||
                _suppressionCount > 0 ||
                DateTime.UtcNow < _suppressEventsUntilUtc)
            {
                return;
            }

            targetPath = _targetPath;
        }

        var newFingerprint = ComputeFingerprintWithRetry(targetPath);

        if (newFingerprint is null)
            return;

        var changed = false;

        lock (_gate)
        {
            if (_disposed ||
                !string.Equals(
                    targetPath,
                    _targetPath,
                    StringComparison.OrdinalIgnoreCase) ||
                _suppressionCount > 0 ||
                DateTime.UtcNow < _suppressEventsUntilUtc)
            {
                return;
            }

            if (!string.Equals(
                _fingerprint,
                newFingerprint,
                StringComparison.Ordinal))
            {
                _fingerprint = newFingerprint;
                changed = true;
            }
        }

        if (changed)
            ExternalChangeDetected?.Invoke(this, EventArgs.Empty);
    }

    private void EndSuppression()
    {
        string? targetPath;

        lock (_gate)
        {
            if (_disposed || _suppressionCount == 0)
                return;

            _suppressionCount--;

            if (_suppressionCount > 0)
                return;

            targetPath = _targetPath;
        }

        var fingerprint = targetPath is null
            ? null
            : ComputeFingerprintWithRetry(targetPath);

        lock (_gate)
        {
            if (_disposed)
                return;

            _fingerprint = fingerprint;
            _suppressEventsUntilUtc = DateTime.UtcNow + InternalWriteCooldown;
        }
    }

    private static string? ComputeFingerprintWithRetry(string filePath)
    {
        const int attempts = 6;

        for (var attempt = 0; attempt < attempts; attempt++)
        {
            try
            {
                if (!File.Exists(filePath))
                    return null;

                using var stream = new FileStream(
                    filePath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete);

                return Convert.ToHexString(SHA256.HashData(stream));
            }
            catch (IOException) when (attempt < attempts - 1)
            {
                Thread.Sleep(60);
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        return null;
    }

    private void StopWatcherCore()
    {
        _debounceTimer.Change(
            Timeout.InfiniteTimeSpan,
            Timeout.InfiniteTimeSpan);

        if (_watcher is null)
            return;

        _watcher.EnableRaisingEvents = false;
        _watcher.Changed -= Watcher_Changed;
        _watcher.Created -= Watcher_Created;
        _watcher.Renamed -= Watcher_Renamed;
        _watcher.Dispose();
        _watcher = null;
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            StopWatcherCore();
            _targetPath = null;
            _fingerprint = null;
        }

        _debounceTimer.Dispose();
        ExternalChangeDetected = null;
    }

    private sealed class SuppressionScope : IDisposable
    {
        private WorkbookWatcherService? _owner;

        public SuppressionScope(WorkbookWatcherService owner)
        {
            _owner = owner;
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref _owner, null)?.EndSuppression();
        }
    }
}
