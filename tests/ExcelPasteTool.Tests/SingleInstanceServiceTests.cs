// Mutex 有執行緒歸屬，測試刻意在同一條執行緒上同步等待（不改成 async/await），所以關掉 xUnit v3 這兩個分析器警告
#pragma warning disable xUnit1031, xUnit1051

namespace ExcelPasteTool.Tests;

/// <summary>單一實例（具名 Mutex + 具名管道）：重複開啟時第二份要拿不到鎖、能喚醒第一份；重新啟動時要等舊的放開。</summary>
public class SingleInstanceServiceTests
{
    private static string NewKey() => "TEST" + Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();

    [Fact]
    public void ComputeKey_IsStable_AndDiffersByFolderUserAndSession()
    {
        var dir = Path.Combine(Path.GetTempPath(), "DataSplitterA");
        var key = SingleInstanceService.ComputeKey(dir, "tiger", 1);

        Assert.Equal(key, SingleInstanceService.ComputeKey(dir + Path.DirectorySeparatorChar, "tiger", 1));
        Assert.Equal(16, key.Length);
        Assert.NotEqual(key, SingleInstanceService.ComputeKey(Path.Combine(Path.GetTempPath(), "DataSplitterB"), "tiger", 1));
        Assert.NotEqual(key, SingleInstanceService.ComputeKey(dir, "someone", 1));
        Assert.NotEqual(key, SingleInstanceService.ComputeKey(dir, "tiger", 2));
    }

    [Fact]
    public void SecondInstance_DoesNotOwnLock_AndWakesFirst()
    {
        var key = NewKey();
        using var first = new SingleInstanceService(key, waitForPrevious: false);
        Assert.True(first.IsFirstInstance);

        var activated = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.StartListening(() => activated.TrySetResult());

        using var second = new SingleInstanceService(key, waitForPrevious: false);
        Assert.False(second.IsFirstInstance);
        Assert.True(second.SignalExisting());
        Assert.True(activated.Task.Wait(TimeSpan.FromSeconds(5)), "第一份沒有收到喚醒通知");
    }

    [Fact]
    public void FirstInstance_CanBeWokenRepeatedly()
    {
        var key = NewKey();
        using var first = new SingleInstanceService(key, waitForPrevious: false);
        var count = 0;
        var twice = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        first.StartListening(() => { if (Interlocked.Increment(ref count) == 2) twice.TrySetResult(); });

        for (var i = 0; i < 2; i++)
        {
            using var other = new SingleInstanceService(key, waitForPrevious: false);
            Assert.True(other.SignalExisting());
        }
        Assert.True(twice.Task.Wait(TimeSpan.FromSeconds(5)), $"應收到 2 次通知，實際 {count} 次");
    }

    [Fact]
    public void Restart_WaitsForPreviousToRelease_ThenOwnsLock()
    {
        var key = NewKey();
        using var acquired = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();

        // Mutex 有執行緒歸屬：舊的那一份在自己的執行緒上取得、釋放
        var previous = new Thread(() =>
        {
            using var old = new SingleInstanceService(key, waitForPrevious: false);
            Assert.True(old.IsFirstInstance);
            acquired.Set();
            release.Wait(TimeSpan.FromSeconds(10));
        });
        previous.Start();
        Assert.True(acquired.Wait(TimeSpan.FromSeconds(5)));

        _ = Task.Delay(300).ContinueWith(_ => release.Set());
        using var restarted = new SingleInstanceService(key, waitForPrevious: true, waitTimeout: TimeSpan.FromSeconds(10));
        Assert.True(restarted.IsFirstInstance);
        previous.Join();
    }

    [Fact]
    public void SignalExisting_WithNoListener_ReturnsFalse()
    {
        // 有人持有鎖但沒有在聽（例如舊的那份卡住）：通知失敗（約 5 秒逾時），呼叫端改成照常啟動
        using var stuck = new SingleInstanceService(NewKey(), waitForPrevious: false);
        Assert.False(stuck.SignalExisting());
    }

    [Fact]
    public void RestartStartInfo_PassesRestartArgument()
    {
        var psi = TrayIconService.BuildRestartStartInfo();
        Assert.Contains(SingleInstanceService.RestartArgument, psi.ArgumentList);
    }
}
