using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ExcelPasteTool.UITests.Infrastructure;

/// <summary>
/// 開一個無畫面的主視窗，並把會影響畫面的靜態狀態（主題、語言、字型、導覽、檢查更新）重設成固定值，
/// 讓每個測試都從相同的起點開始、截圖可重現。用 using 包起來，結束時會關閉視窗。
/// </summary>
public sealed class MainWindowHost : IDisposable
{
    public const double DefaultWidth = 1100;
    public const double DefaultHeight = 700;

    /// <summary>UI 測試的截圖資料夾（取代使用者的「圖片\DataSplitter」）。</summary>
    public static readonly string ScreenshotTestFolder = Path.Combine(Path.GetTempPath(), "DataSplitter.UITests", "Screenshots");

    /// <summary>畫面上顯示的截圖資料夾路徑（固定文字）。</summary>
    public const string ScreenshotDisplayFolder = @"C:\Users\tester\Pictures\DataSplitter";

    public MainWindow Window { get; }

    private MainWindowHost(MainWindow window) => Window = window;

    public static MainWindowHost Open(
        AppTheme theme = AppTheme.Dark,
        AppLanguage language = AppLanguage.TraditionalChinese,
        double width = DefaultWidth,
        double height = DefaultHeight)
    {
        ResetAppState(theme, language);
        var window = new MainWindow { Width = width, Height = height };
        window.Show();
        Pump();
        return new MainWindowHost(window);
    }

    /// <summary>主題、語言、字型回到指定值；關掉首次導覽與啟動時檢查更新；側邊欄頁面改成每次新建。</summary>
    public static void ResetAppState(AppTheme theme, AppLanguage language)
    {
        MainWindow.SkipStartupChecks = true;
        ConfigServices.Config.TourCompleted = true;
        ConfigServices.Config.CompactTitleBar = false;
        ConfigServices.Config.ShowSqlPanel = true;
        ConfigServices.Config.SqlColumnName = "";
        ConfigServices.Config.SqlUnquoteNumbers = false;
        ConfigServices.Config.SqlItemsPerLine = 0;
        ConfigServices.Config.LeftPanelSplitRatio = 0;
        ConfigServices.Config.ToastPosition = "BottomRight";
        ConfigServices.Config.ToastMaxVisible = 3;
        ConfigServices.Config.DeveloperMode = false;
        ConfigServices.Config.DevToolsFontSize = "Medium";
        DeveloperModeService.Current?.Close();
        // 截圖：存到暫存資料夾（每個測試開始時清空），畫面上顯示固定的路徑，基準圖才不會因電腦而不同
        ConfigServices.Config.ScreenshotFolder = "";
        ScreenshotService.DefaultFolderOverride = ScreenshotTestFolder;
        ScreenshotService.FolderDisplayOverride = ScreenshotDisplayFolder;
        try { if (Directory.Exists(ScreenshotTestFolder)) Directory.Delete(ScreenshotTestFolder, recursive: true); } catch { }
        SidebarPageToContentConverter.ResetCache();

        // 季節限定主題（紅白聖誕只在 12 月）一律可選，基準圖不受執行月份影響
        ThemeManager.SeasonalThemesAlwaysAvailable = true;
        ThemeManager.Today = () => DateTime.Today;
        LanguageManager.CurrentLanguage = language;
        ThemeManager.CurrentTheme = theme;
        ThemeManager.ApplyTheme(theme);
        FontManager.Apply("", 14);

        // 設定頁：回到第 2 層首頁、字體大小列收合；版本號固定，升版時基準圖不必重建
        SettingsViewModel.VersionTextOverride = "1.0.0";
        SettingsViewModel.Instance.CurrentCategory = SettingsCategory.Home;
        SettingsViewModel.Instance.IsFontSizeExpanded = false;
        SettingsViewModel.Instance.IsDeveloperGroupExpanded = true;
        // 展開 / 收合動畫預設關閉，截圖與斷言直接看最終狀態；動畫本身由 ExpanderAnimationTests 另外測
        ExcelPasteTool.Helpers.ExpanderAnimator.AnimationsEnabled = false;
        // 紅白聖誕的雪花：不跑動畫，改畫固定種子的靜態雪花，基準圖才穩定
        SnowfallOverlay.AnimationsEnabled = false;
        Pump();
    }

    /// <summary>跑完排隊中的 UI 工作並推進一次繪製，讓版面與畫面跟上最新狀態。</summary>
    public static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>依 Name 找控制項（會往 UserControl 裡面找）。找不到直接讓測試失敗並列出原因。</summary>
    public T Find<T>(string name) where T : Control
    {
        Pump();
        return Window.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.Name == name)
               ?? throw new Xunit.Sdk.XunitException($"畫面上找不到 {typeof(T).Name}「{name}」");
    }

    /// <summary>把焦點放到控制項上，模擬使用者打字。</summary>
    public void TypeInto(Control target, string text)
    {
        target.Focus();
        Pump();
        Window.KeyTextInput(text);
        Pump();
    }

    public void PressKey(Key key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        Window.KeyPress(key, modifiers, PhysicalKey.None, null);
        Window.KeyRelease(key, modifiers, PhysicalKey.None, null);
        Pump();
    }

    public void Dispose()
    {
        Window.Close();
        Pump();
    }
}
