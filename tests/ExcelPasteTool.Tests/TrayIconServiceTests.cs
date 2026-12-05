namespace ExcelPasteTool.Tests;

/// <summary>工作列常駐（托盤）右鍵選單的內容與預設值。</summary>
public class TrayIconServiceTests
{
    [Fact]
    public void TrayResident_IsOnByDefault()
    {
        Assert.True(new AppConfig().TrayResident);
    }

    [Fact]
    public void OldConfigWithoutTrayResident_DefaultsToOn()
    {
        var config = System.Text.Json.JsonSerializer.Deserialize<AppConfig>("{\"Theme\":\"Dark\"}");
        Assert.True(config!.TrayResident);
    }

    [Theory]
    [InlineData(AppLanguage.TraditionalChinese, "版本：v9.8.7")]
    [InlineData(AppLanguage.English, "Version: v9.8.7")]
    public void MenuHeaders_ShowVersionCheckUpdateRestartAndExit(AppLanguage language, string expectedVersion)
    {
        var previous = LanguageManager.CurrentLanguage;
        TrayIconService.VersionTextOverride = "9.8.7";
        try
        {
            LanguageManager.CurrentLanguage = language;
            LanguageManager.Initialize();
            var texts = LanguageManager.GetTexts(language);
            var headers = TrayIconService.GetMenuHeaders();

            Assert.Equal(new[]
            {
                texts["TrayShowApp"], "-", expectedVersion, texts["TrayCheckUpdate"], "-", texts["TrayRestart"], texts["TrayExit"],
            }, headers);
        }
        finally
        {
            TrayIconService.VersionTextOverride = null;
            LanguageManager.CurrentLanguage = previous;
            LanguageManager.Initialize();
        }
    }
}
