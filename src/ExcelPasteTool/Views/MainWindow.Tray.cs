using Avalonia.Controls;

namespace ExcelPasteTool;

/// <summary>
/// MainWindow 的工作列常駐部分（見 TrayIconService）：
/// 「工作列常駐」開啟時，按關閉（系統標題列或精簡標題列的 ✕）只把視窗藏到托盤，程式繼續執行；
/// 關閉「工作列常駐」時照舊直接結束程式。Alt+F4、套用更新、系統關機一律真的結束。
/// </summary>
public partial class MainWindow
{
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;

        if (TrayIconService.IsActive && !TrayIconService.IsExiting
            && e.CloseReason == WindowCloseReason.WindowClosing)
        {
            e.Cancel = true;
            Hide();
        }
    }
}
