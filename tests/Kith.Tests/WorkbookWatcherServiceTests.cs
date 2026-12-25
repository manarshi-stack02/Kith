using Kith.Services;

namespace Kith.Tests;

public sealed class WorkbookWatcherServiceTests : IDisposable
{
    private readonly string _directory;
    private readonly string _targetPath;
    private readonly WorkbookWatcherService _watcher = new();

    public WorkbookWatcherServiceTests()
    {
        _directory = Path.Combine(
            Path.GetTempPath(),
            "Kith.Tests",
            Guid.NewGuid().ToString("N"));

        Directory.CreateDirectory(_directory);
        _targetPath = Path.Combine(_directory, "Contacts.xlsx");
    }

    [Fact]
    public void ExternalWrite_TriggersOneDebouncedNotification()
    {
        File.WriteAllText(_targetPath, "initial");
        using var changed = new ManualResetEventSlim();
        var count = 0;

        _watcher.ExternalChangeDetected += (_, _) =>
        {
            Interlocked.Increment(ref count);
            changed.Set();
        };

        _watcher.Watch(_targetPath);
        File.WriteAllText(_targetPath, "external update");

        Assert.True(changed.Wait(TimeSpan.FromSeconds(10)));
        Thread.Sleep(900);

        Assert.Equal(1, Volatile.Read(ref count));
    }

    [Fact]
    public void AtomicFileReplace_TriggersNotification()
    {
        File.WriteAllText(_targetPath, "initial");
        var temporaryPath = Path.Combine(_directory, "Contacts.next.xlsx");
        var backupPath = Path.Combine(_directory, "Contacts.previous.xlsx");
        File.WriteAllText(temporaryPath, "replacement");

        using var changed = new ManualResetEventSlim();
        _watcher.ExternalChangeDetected += (_, _) => changed.Set();
        _watcher.Watch(_targetPath);

        File.Replace(temporaryPath, _targetPath, backupPath);

        Assert.True(changed.Wait(TimeSpan.FromSeconds(10)));
        Assert.Equal("replacement", File.ReadAllText(_targetPath));
    }

    [Fact]
    public void SuppressInternalWrites_DoesNotRaiseExternalChange()
    {
        File.WriteAllText(_targetPath, "initial");
        using var changed = new ManualResetEventSlim();
        var count = 0;

        _watcher.ExternalChangeDetected += (_, _) =>
        {
            Interlocked.Increment(ref count);
            changed.Set();
        };

        _watcher.Watch(_targetPath);

        using (_watcher.SuppressInternalWrites())
        {
            File.WriteAllText(_targetPath, "Kith internal save");
            Thread.Sleep(250);
        }

        // Allow the debounce window and the internal-write cooldown to expire.
        Thread.Sleep(1800);

        Assert.False(changed.IsSet);
        Assert.Equal(0, Volatile.Read(ref count));
    }

    [Fact]
    public void ChangesToSiblingBackupFile_AreIgnored()
    {
        File.WriteAllText(_targetPath, "initial");
        using var changed = new ManualResetEventSlim();
        var count = 0;

        _watcher.ExternalChangeDetected += (_, _) =>
        {
            Interlocked.Increment(ref count);
            changed.Set();
        };

        _watcher.Watch(_targetPath);
        File.WriteAllText(Path.Combine(_directory, "Contacts.bak.xlsx"), "backup update");

        Assert.False(changed.Wait(TimeSpan.FromMilliseconds(1400)));
        Assert.Equal(0, Volatile.Read(ref count));
    }

    [Fact]
    public void WatchNewPath_StopsReportingChangesToPreviousPath()
    {
        var previousPath = Path.Combine(_directory, "Previous.xlsx");
        var newPath = Path.Combine(_directory, "Current.xlsx");
        File.WriteAllText(previousPath, "previous");
        File.WriteAllText(newPath, "current");

        using var changed = new ManualResetEventSlim();
        _watcher.ExternalChangeDetected += (_, _) => changed.Set();

        _watcher.Watch(previousPath);
        _watcher.Watch(newPath);

        File.WriteAllText(previousPath, "old workbook changed");
        Assert.False(changed.Wait(TimeSpan.FromMilliseconds(1100)));

        File.WriteAllText(newPath, "current workbook changed");
        Assert.True(changed.Wait(TimeSpan.FromSeconds(10)));
    }

    public void Dispose()
    {
        _watcher.Dispose();

        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
