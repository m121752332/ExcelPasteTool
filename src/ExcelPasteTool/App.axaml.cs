using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace ExcelPasteTool;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        ConfigServices.Load();
        // 套用預設語言
        if (Enum.TryParse<AppLanguage>(ConfigServices.Config.Language, out var lang))
            LanguageManager.CurrentLanguage = lang;
        // 套用預設主題
        if (Enum.TryParse<AppTheme>(ConfigServices.Config.Theme, out var theme))
            ThemeManager.CurrentTheme = ThemeManager.ResolveStartupTheme(theme); // 紅白聖誕過了 12 月就先用預設主題

        // 初始化主題配色與字型（在建立視窗前，避免第一個畫面閃爍）
        ThemeManager.ApplyTheme(ThemeManager.CurrentTheme);
        FontManager.Apply(ConfigServices.Config.FontFamily, ConfigServices.Config.FontSize);
        LanguageManager.Initialize();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new MainWindow();
            // 工作列常駐（托盤圖示）；端到端測試（--ui-test）不顯示，避免關閉視窗後程式留在背景
            if (!UiTestMode.IsEnabled)
                TrayIconService.Initialize();

            // 單一實例：之後再開啟的程序會通知這一份，把主視窗（含藏在托盤、最小化）叫回前景
            if (SingleInstanceService.Current is { } single)
            {
                single.StartListening(() => Dispatcher.UIThread.Post(TrayIconService.ShowMainWindow));
                desktop.Exit += (_, _) => single.Dispose();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
