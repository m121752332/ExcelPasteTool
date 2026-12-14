using System.Diagnostics;
using ExcelPasteTool.E2ETests.Infrastructure;

namespace ExcelPasteTool.E2ETests.Tests;

/// <summary>
/// 端到端：用「紅白聖誕」主題啟動真實 exe，確認雪花動畫不擋操作、不吃 CPU，切頁正常。
/// 隔一秒半各拍一張截圖（screenshots/ 裡可以看到雪花位置不同），並量 5 秒的 CPU 使用量。
/// </summary>
[Trait("Category", "E2E")]
public class ChristmasThemeTests
{
    [Fact]
    public void ChristmasTheme_SnowfallRuns_WithLowCpu()
    {
        E2EGuard.SkipUnlessEnabled();
        using var s = AppSession.Start(nameof(ChristmasThemeTests), theme: "Christmas");

        s.Step("工具頁出現", () => s.Find("PasteDataButton"));
        s.Screenshot("snow-1");
        Thread.Sleep(1500);
        s.Screenshot("snow-2");

        s.Step("雪花動畫的 CPU 使用量低（5 秒平均 < 單核 15%）", () =>
        {
            using var p = Process.GetProcessById(s.ProcessId);
            var cpu0 = p.TotalProcessorTime;
            var sw = Stopwatch.StartNew();
            Thread.Sleep(5000);
            p.Refresh();
            double percent = (p.TotalProcessorTime - cpu0).TotalMilliseconds / sw.Elapsed.TotalMilliseconds * 100;
            s.Log($"   CPU（單核百分比）：{percent:F1}%");
            if (percent > 15)
                throw new InvalidOperationException($"雪花動畫 CPU 使用量 {percent:F1}% 太高");
        });

        s.Step("切到「設定」頁", () => s.Invoke("Sidebar_Settings"));
        s.Screenshot("settings");
        s.Complete();
    }
}
