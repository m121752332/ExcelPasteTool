using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using System.Diagnostics;

namespace ExcelPasteTool;

/// <summary>
/// 工作列常駐（系統匣 / 托盤圖示）。
///
/// - 設定 › 一般設置「工作列常駐」開啟時（預設開啟）：在工作列右下角（macOS 為選單列）顯示圖示，
///   關閉主視窗只會把視窗藏起來，程式繼續在背景常駐；點圖示或選「顯示應用程式」再叫出來。
/// - 關閉時：不顯示圖示，關閉主視窗就完整結束程式、釋放記憶體（與舊版行為相同）。
///
/// 右鍵選單：顯示應用程式 | 版本：vX.Y.Z（僅顯示）· 檢查更新 | 重新啟動 · 關閉。
/// Alt+F4、套用更新、托盤「關閉」都會真的結束程式，不會被藏到托盤。
/// </summary>
public static class TrayIconService
{
    private const string IconUri = "Assets/Logos/tiptop.ico";

    private static TrayIcon? _trayIcon;
    private static NativeMenuItem? _showItem;
    private static NativeMenuItem? _versionItem;
    private static NativeMenuItem? _checkUpdateItem;
    private static NativeMenuItem? _restartItem;
    private static NativeMenuItem? _exitItem;
    private static bool _initialized;
    private static bool _checkingUpdate;

    /// <summary>托盤圖示目前是否顯示中（顯示中時，關閉主視窗只會藏到托盤）。</summary>
    public static bool IsActive => _trayIcon != null;

    /// <summary>正在結束程式（托盤「關閉」、「重新啟動」、Alt+F4）：此時關閉視窗不攔截。</summary>
    public static bool IsExiting { get; private set; }

    /// <summary>測試用：固定顯示的版本號。</summary>
    internal static string? VersionTextOverride { get; set; }

    /// <summary>App 啟動、主視窗建立後呼叫一次；UI 測試（Headless）與 --ui-test 模式不會呼叫。</summary>
    public static void Initialize()
    {
        if (_initialized) return;
        _initialized = true;
        LanguageManager.LanguageChanged += () => Dispatcher.UIThread.Post(UpdateTexts);
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Exit += (_, _) => Remove();
        Apply(ConfigServices.Config.TrayResident);
    }

    /// <summary>依設定顯示或移除托盤圖示（設定頁切換時立即套用）。</summary>
    public static void Apply(bool enabled)
    {
        if (!_initialized || enabled == IsActive) return;
        if (enabled) Create();
        else Remove();
    }

    /// <summary>右鍵選單的項目文字（依目前語言），依序對應選單上的項目；分隔線以 "-" 表示。單元測試也用來檢查選單內容。</summary>
    internal static IReadOnlyList<string> GetMenuHeaders() => new[]
    {
        LanguageManager.GetText("TrayShowApp", "顯示應用程式"),
        "-",
        VersionHeader,
        LanguageManager.GetText("TrayCheckUpdate", "檢查更新"),
        "-",
        LanguageManager.GetText("TrayRestart", "重新啟動"),
        LanguageManager.GetText("TrayExit", "關閉"),
    };

    private static string VersionText => VersionTextOverride ?? UpdateService.CurrentVersionText;

    private static string VersionHeader =>
        string.Format(LanguageManager.GetText("TrayVersion", "版本：v{0}"), VersionText);

    private static void Create()
    {
        var app = Application.Current;
        if (app == null) return;
        try
        {
            _showItem = new NativeMenuItem();
            _showItem.Click += (_, _) => ShowMainWindow();
            // 版本只是顯示用，停用避免被點
            _versionItem = new NativeMenuItem { IsEnabled = false };
            _checkUpdateItem = new NativeMenuItem();
            _checkUpdateItem.Click += (_, _) => CheckForUpdate();
            _restartItem = new NativeMenuItem();
            _restartItem.Click += (_, _) => Restart();
            _exitItem = new NativeMenuItem();
            _exitItem.Click += (_, _) => ExitApplication();

            var menu = new NativeMenu();
            menu.Items.Add(_showItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(_versionItem);
            menu.Items.Add(_checkUpdateItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            menu.Items.Add(_restartItem);
            menu.Items.Add(_exitItem);

            _trayIcon = new TrayIcon { Menu = menu, IsVisible = true };
            using (var stream = AssetLoader.Open(new Uri($"avares://{Global.AssemblyName}/{IconUri}")))
                _trayIcon.Icon = new WindowIcon(stream);
            // Windows：左鍵點圖示叫出主視窗（右鍵才是選單）
            _trayIcon.Clicked += (_, _) => ShowMainWindow();
            TrayIcon.SetIcons(app, new TrayIcons { _trayIcon });
            UpdateTexts();
        }
        catch (Exception ex)
        {
            // 平台不支援托盤（例如部分 Linux 桌面）時就當作沒有常駐，關閉視窗會直接結束
            Trace.WriteLine($"[TrayIcon] 無法建立托盤圖示：{ex}");
            Remove();
        }
    }

    private static void Remove()
    {
        var icon = _trayIcon;
        _trayIcon = null;
        if (icon == null) return;
        try
        {
            // 先藏起來再釋放，避免 Windows 工作列殘留「幽靈圖示」
            icon.IsVisible = false;
            if (Application.Current is { } app)
                TrayIcon.SetIcons(app, new TrayIcons());
            icon.Dispose();
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[TrayIcon] 移除托盤圖示失敗：{ex}");
        }
    }

    private static void UpdateTexts()
    {
        if (_trayIcon == null) return;
        var headers = GetMenuHeaders();
        _showItem!.Header = headers[0];
        _versionItem!.Header = headers[2];
        _checkUpdateItem!.Header = headers[3];
        _restartItem!.Header = headers[5];
        _exitItem!.Header = headers[6];
        _trayIcon.ToolTipText = $"{Global.AssemblyName} v{VersionText}";
    }

    private static Window? MainWindowInstance =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    /// <summary>把藏在托盤（或最小化）的主視窗叫回前景。</summary>
    public static void ShowMainWindow()
    {
        if (MainWindowInstance is not { } window) return;
        if (!window.IsVisible) window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    /// <summary>托盤「檢查更新」：叫出主視窗後做手動檢查（同「設定 › 更新設置」的按鈕）。</summary>
    private static async void CheckForUpdate()
    {
        if (_checkingUpdate || MainWindowInstance is not { } window) return;
        _checkingUpdate = true;
        try
        {
            ShowMainWindow();
            await MainWindow.CheckForUpdateManuallyAsync(window);
        }
        finally
        {
            _checkingUpdate = false;
        }
    }

    /// <summary>托盤「重新啟動」：啟動新的一份程式（帶 --restart，會等這一份結束），再結束目前這一份。</summary>
    public static void Restart()
    {
        try
        {
            var psi = BuildRestartStartInfo();
            Process.Start(psi);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[TrayIcon] 重新啟動失敗：{ex}");
            return;
        }
        ExitApplication();
    }

    internal static ProcessStartInfo BuildRestartStartInfo()
    {
        // macOS .app：用 open -n 開新的一份，才會帶出正確的 Dock 圖示與 Bundle 環境
        if (AppPaths.MacBundlePath is { } bundle)
            return new ProcessStartInfo("open")
            {
                ArgumentList = { "-n", bundle, "--args", SingleInstanceService.RestartArgument },
                UseShellExecute = false,
            };

        var exe = UpdateService.ExecutablePath;
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            WorkingDirectory = Environment.CurrentDirectory,
        };
        // 以 `dotnet DataSplitter.dll` 執行時，ProcessPath 是 dotnet，要把 dll 帶上
        if (string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase))
            // 不用 Assembly.Location：單檔發佈時它永遠是空字串（IL3000），改由程式資料夾組出 dll 路徑
            psi.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, typeof(TrayIconService).Assembly.GetName().Name + ".dll"));
        // 告訴新的那一份：舊的正在結束，等它放開單一實例鎖，不要當成重複開啟
        psi.ArgumentList.Add(SingleInstanceService.RestartArgument);
        return psi;
    }

    /// <summary>真的結束程式：移除托盤圖示、關閉所有視窗並釋放記憶體。</summary>
    public static void ExitApplication()
    {
        IsExiting = true;
        Remove();
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.Shutdown();
        else
            MainWindowInstance?.Close();
    }
}
