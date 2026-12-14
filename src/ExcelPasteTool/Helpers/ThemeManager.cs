using Avalonia;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Styling;
using System;
using System.Collections.Generic;
using System.Linq;

namespace ExcelPasteTool;

/// <summary>
/// App 主題。列舉名稱會存進 config.json，請勿更名（Dark 保留給舊設定相容，現在是 GitHub Dark 配色）。
/// </summary>
public enum AppTheme
{
    Light,
    Dark,
    Tiffany,
    /// <summary>彩虹幻境（實驗性、純屬好玩的漸層主題）。</summary>
    Rainbow,
    /// <summary>聖誕雪境：聖誕紅＋白雪底色，搭配零星雪花飄落動畫（Controls/SnowfallOverlay.cs）。只在 12 月出現（見 ThemeManager.IsAvailable）。</summary>
    Christmas
}

/// <summary>
/// 主題管理：每個主題只是一份配色 ResourceDictionary（Assets/Themes/*Palette.axaml），
/// 切換時替換 Application.Resources.MergedDictionaries 中的配色，
/// 樣式（Assets/Styles/AppStyles.axaml）透過 DynamicResource 自動套用新顏色。
/// </summary>
public static class ThemeManager
{
    private const string PaletteFolder = "Assets/Themes/";

    private static AppTheme _currentTheme = AppTheme.Dark;

    public static AppTheme CurrentTheme
    {
        get => _currentTheme;
        set
        {
            if (_currentTheme != value)
            {
                _currentTheme = value;
                ApplyTheme(value);
                ThemeChanged?.Invoke();
            }
        }
    }

    public static event Action? ThemeChanged;

    private static string GetPaletteFile(AppTheme theme) => theme switch
    {
        AppTheme.Light => "LightPalette.axaml",
        AppTheme.Tiffany => "TiffanyPalette.axaml",
        AppTheme.Rainbow => "RainbowPalette.axaml",
        AppTheme.Christmas => "ChristmasPalette.axaml",
        _ => "GitHubDarkPalette.axaml"
    };

    /// <summary>Fluent 內建控制項（下拉、捲軸、Slider…）要用亮或暗的底版。</summary>
    private static ThemeVariant GetVariant(AppTheme theme) => theme switch
    {
        AppTheme.Dark => ThemeVariant.Dark,
        AppTheme.Rainbow => ThemeVariant.Dark,
        _ => ThemeVariant.Light
    };

    public static bool IsDark(AppTheme theme) => GetVariant(theme) == ThemeVariant.Dark;

    public static void ApplyTheme(AppTheme theme)
    {
        var app = Application.Current;
        if (app == null) return;

        app.RequestedThemeVariant = GetVariant(theme);

        var merged = app.Resources.MergedDictionaries;
        for (int i = merged.Count - 1; i >= 0; i--)
        {
            if (merged[i] is ResourceInclude include &&
                include.Source?.ToString().Contains(PaletteFolder, StringComparison.OrdinalIgnoreCase) == true)
            {
                merged.RemoveAt(i);
            }
        }

        var baseUri = new Uri($"avares://{Global.AssemblyName}/");
        merged.Add(new ResourceInclude(baseUri)
        {
            Source = new Uri($"avares://{Global.AssemblyName}/{PaletteFolder}{GetPaletteFile(theme)}")
        });
    }

    public static void NextTheme()
    {
        var values = Enum.GetValues<AppTheme>().Where(t => IsAvailable(t) || t == CurrentTheme).ToArray();
        var nextIndex = (Array.IndexOf(values, CurrentTheme) + 1) % values.Length;
        CurrentTheme = values[nextIndex];
    }

    /// <summary>今天的日期（季節限定主題用）；測試可以換掉。</summary>
    public static Func<DateTime> Today { get; set; } = () => DateTime.Today;

    /// <summary>測試用：季節限定主題不論月份都可選（UI 測試、E2E 測試設成 true，基準圖不受月份影響）。</summary>
    public static bool SeasonalThemesAlwaysAvailable { get; set; }

    /// <summary>主題目前能不能選：「聖誕雪境」只在 12 月出現，其他主題隨時可選。</summary>
    public static bool IsAvailable(AppTheme theme) => theme switch
    {
        AppTheme.Christmas => SeasonalThemesAlwaysAvailable || Today().Month == 12,
        _ => true
    };

    /// <summary>
    /// 啟動時套用設定檔的主題：季節限定主題過了季節就先用預設主題（GitHub 暗黑）顯示。
    /// 設定檔裡的值不改，明年 12 月會自動恢復；使用者自己換主題時才會寫回設定檔。
    /// </summary>
    public static AppTheme ResolveStartupTheme(AppTheme saved) => IsAvailable(saved) ? saved : AppTheme.Dark;

    public static string GetThemeName(AppTheme theme) => theme switch
    {
        AppTheme.Light => LanguageManager.GetText("ThemeLight", "光線模式"),
        AppTheme.Tiffany => LanguageManager.GetText("ThemeTiffany", "蒂芬妮藍"),
        AppTheme.Rainbow => LanguageManager.GetText("ThemeRainbow", "彩虹幻境"),
        AppTheme.Christmas => LanguageManager.GetText("ThemeChristmas", "聖誕雪境"),
        _ => LanguageManager.GetText("ThemeDark", "GitHub 暗黑")
    };

    /// <summary>下拉選單顯示順序。季節限定主題只在當季列出（目前正在用的主題一定列出，避免跨月時選單對不上）。</summary>
    public static List<(AppTheme Theme, string Name)> GetAllThemes()
    {
        return new[] { AppTheme.Dark, AppTheme.Light, AppTheme.Tiffany, AppTheme.Rainbow, AppTheme.Christmas }
            .Where(t => IsAvailable(t) || t == CurrentTheme)
            .Select(t => (t, GetThemeName(t)))
            .ToList();
    }
}
