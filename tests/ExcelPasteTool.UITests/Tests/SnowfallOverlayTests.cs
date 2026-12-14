using ExcelPasteTool.UITests.Infrastructure;

namespace ExcelPasteTool.UITests.Tests;

/// <summary>
/// 「紅白聖誕」的雪花圖層：只在該主題顯示與播放，切走就停止；永遠不攔截滑鼠。
/// </summary>
public class SnowfallOverlayTests
{
    [AvaloniaFact]
    public void Snowfall_OnlyRunsInChristmasTheme_AndStopsWhenSwitchedAway()
    {
        using var host = MainWindowHost.Open(AppTheme.Christmas);
        SnowfallOverlay.AnimationsEnabled = true;
        try
        {
            var snow = host.Find<SnowfallOverlay>("SnowfallLayer");
            Assert.False(snow.IsHitTestVisible);

            // 重新套用主題讓圖層改用動畫模式
            ThemeManager.CurrentTheme = AppTheme.Light;
            ThemeManager.CurrentTheme = AppTheme.Christmas;
            MainWindowHost.Pump();
            Assert.True(snow.IsVisible);
            Assert.True(snow.IsAnimating);

            ThemeManager.CurrentTheme = AppTheme.Tiffany;
            MainWindowHost.Pump();
            Assert.False(snow.IsVisible);
            Assert.False(snow.IsAnimating);
            Assert.Equal(0, snow.FlakeCount);
        }
        finally
        {
            SnowfallOverlay.AnimationsEnabled = false;
        }
    }

    [AvaloniaFact]
    public void Snowfall_HiddenInOtherThemes()
    {
        using var host = MainWindowHost.Open(AppTheme.Dark);
        var snow = host.Find<SnowfallOverlay>("SnowfallLayer");
        Assert.False(snow.IsVisible);
        Assert.False(snow.IsAnimating);
    }
}
