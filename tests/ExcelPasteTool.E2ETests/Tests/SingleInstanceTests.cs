using System.Diagnostics;
using ExcelPasteTool.E2ETests.Infrastructure;
using FlaUI.Core.Definitions;

namespace ExcelPasteTool.E2ETests.Tests;

/// <summary>
/// 單一實例：程式已經在執行時再開一次，第二份要立刻結束，並把第一份的主視窗叫回前景（不會多一個視窗 / 托盤圖示）。
/// </summary>
[Trait("Category", "E2E")]
public class SingleInstanceTests
{
    [Fact]
    public void LaunchTwice_SecondExits_AndRestoresFirstWindow()
    {
        E2EGuard.SkipUnlessEnabled();
        using var s = AppSession.Start(nameof(LaunchTwice_SecondExits_AndRestoresFirstWindow));

        s.Step("工具頁出現", () => s.Find("PasteDataButton"));
        var window = s.MainWindow.Patterns.Window.Pattern;

        s.Step("把主視窗最小化（模擬藏到背景）", () =>
        {
            window.SetWindowVisualState(WindowVisualState.Minimized);
            WaitUntil(() => window.WindowVisualState.Value == WindowVisualState.Minimized, "主視窗沒有最小化");
        });

        s.Step("再開一次程式：第二份要在 15 秒內結束、結束代碼 0", () =>
        {
            using var second = s.LaunchAnotherInstance();
            if (!second.WaitForExit(15000))
            {
                second.Kill(entireProcessTree: true);
                throw new TimeoutException("第二份程式 15 秒內沒有結束（單一實例沒有生效）");
            }
            if (second.ExitCode != 0)
                throw new InvalidOperationException($"第二份程式結束代碼 {second.ExitCode}");
        });

        s.Step("第一份的主視窗被叫回來（不再是最小化）", () =>
            WaitUntil(() => window.WindowVisualState.Value != WindowVisualState.Minimized, "第一份的主視窗沒有被叫回來"));

        s.Step("只剩一份程式在執行", () =>
        {
            var count = s.CountSandboxProcesses();
            if (count != 1) throw new InvalidOperationException($"沙箱裡有 {count} 份 DataSplitter 在執行，應該只有 1 份");
            using var first = Process.GetProcessById(s.ProcessId);
            if (first.HasExited) throw new InvalidOperationException("第一份程式不應該被結束");
        });
        s.Screenshot("restored");

        s.Complete();
    }

    private static void WaitUntil(Func<bool> condition, string message, int timeoutMs = 5000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException(message);
            Thread.Sleep(100);
        }
    }
}
