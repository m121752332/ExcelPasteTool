using ExcelPasteTool;

namespace ExcelPasteTool.Tests;

/// <summary>「聖誕雪境」只在 12 月出現；過了季節，啟動時改用預設主題。</summary>
public class SeasonalThemeTests
{
    private static void WithDate(DateTime today, Action action)
    {
        var oldToday = ThemeManager.Today;
        var oldForce = ThemeManager.SeasonalThemesAlwaysAvailable;
        try
        {
            ThemeManager.Today = () => today;
            ThemeManager.SeasonalThemesAlwaysAvailable = false;
            action();
        }
        finally
        {
            ThemeManager.Today = oldToday;
            ThemeManager.SeasonalThemesAlwaysAvailable = oldForce;
        }
    }

    [Theory]
    [InlineData(12, 1, true)]
    [InlineData(12, 31, true)]
    [InlineData(11, 30, false)]
    [InlineData(1, 1, false)]
    [InlineData(7, 15, false)]
    public void Christmas_OnlyAvailableInDecember(int month, int day, bool expected) =>
        WithDate(new DateTime(2026, month, day), () =>
        {
            Assert.Equal(expected, ThemeManager.IsAvailable(AppTheme.Christmas));
            Assert.Equal(expected, ThemeManager.GetAllThemes().Any(t => t.Theme == AppTheme.Christmas));
        });

    [Fact]
    public void OtherThemes_AlwaysAvailable() =>
        WithDate(new DateTime(2026, 7, 1), () =>
        {
            foreach (var t in new[] { AppTheme.Dark, AppTheme.Light, AppTheme.Tiffany, AppTheme.Rainbow })
                Assert.True(ThemeManager.IsAvailable(t));
        });

    [Fact]
    public void StartupTheme_FallsBackToDefault_OutsideDecember()
    {
        WithDate(new DateTime(2027, 1, 2), () =>
        {
            Assert.Equal(AppTheme.Dark, ThemeManager.ResolveStartupTheme(AppTheme.Christmas));
            Assert.Equal(AppTheme.Tiffany, ThemeManager.ResolveStartupTheme(AppTheme.Tiffany));
        });
        WithDate(new DateTime(2026, 12, 24), () =>
            Assert.Equal(AppTheme.Christmas, ThemeManager.ResolveStartupTheme(AppTheme.Christmas)));
    }

    [Fact]
    public void ForceFlag_MakesChristmasAvailableAnyMonth() =>
        WithDate(new DateTime(2026, 6, 1), () =>
        {
            ThemeManager.SeasonalThemesAlwaysAvailable = true;
            Assert.True(ThemeManager.IsAvailable(AppTheme.Christmas));
        });
}
