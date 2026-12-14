using Avalonia;
using System;

namespace ExcelPasteTool;

class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // 端到端 UI 測試（FlaUI）帶 --ui-test 啟動；一般執行不受影響
        UiTestMode.EnableIfRequested(args);
        // 單一實例：已經有一份在執行時，通知它顯示主視窗後直接結束（避免重複開啟產生多個托盤圖示）
        if (!SingleInstanceService.EnsureSingleInstance(args)) return;
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Windows 改用軟體繪製：省去啟動時初始化 GPU（ANGLE / Direct3D）的約 0.3～0.4 秒。
            // 本工具畫面單純，CPU 繪製已足夠；若日後加入大量動畫，可改回 AngleEgl 優先。
            .With(new Win32PlatformOptions { RenderingMode = new[] { Win32RenderingMode.Software } })
            // 重畫時只重畫真正變動的幾個小區塊，而不是把它們合併成一個大矩形：
            // 「紅白聖誕」的雪花散在整個視窗，沒開這個會變成每格整個視窗重畫（軟體繪製很吃 CPU）
            .With(new Avalonia.Rendering.Composition.CompositionOptions { UseRegionDirtyRectClipping = true })
            .LogToTrace();
}
