using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace ExcelPasteTool;

/// <summary>
/// 單一實例：同一個使用者、同一個登入工作階段、同一份程式（同一個資料夾的執行檔）只會執行一份，
/// 避免重複開啟時工作列出現多個托盤圖示。
///
/// 流程：
/// 1. <see cref="Program.Main"/> 一開始呼叫 <see cref="EnsureSingleInstance"/>，用具名 Mutex 判斷是不是第一份。
/// 2. 第一份：在 App 建好主視窗後呼叫 <see cref="StartListening"/>，用具名管道等其他程序的通知。
/// 3. 之後再開的程序：透過具名管道送「ACTIVATE」給第一份，第一份把主視窗叫回前景
///    （包含藏在托盤、最小化的情況），然後新的程序立刻結束，不建立視窗與托盤。
///
/// 托盤「重新啟動」（<see cref="RestartArgument"/>）與更新腳本重新啟動（--updated / --update-failed）時，
/// 舊的那份還在結束中，新的程序會先等舊的放開 Mutex（最多 15 秒），不會被當成重複開啟。
///
/// 名稱依「程式資料夾 + 使用者 + 工作階段」算出：開發時的 Debug 版、端到端測試的沙箱與安裝版彼此不會互相擋住；
/// 程式本身沒有註冊系統全域快捷鍵（Alt+F5 等都是視窗內快捷鍵），設定檔也只會有一份程式在寫，不會互相衝突。
/// </summary>
public sealed class SingleInstanceService : IDisposable
{
    /// <summary>托盤「重新啟動」帶的參數：舊程序結束中，新程序要等它放開，而不是喚醒它。</summary>
    public const string RestartArgument = "--restart";

    internal const string ActivateMessage = "ACTIVATE";

    private static readonly TimeSpan HandoverTimeout = TimeSpan.FromSeconds(15);
    private const int ConnectTimeoutMs = 5000;

    private readonly Mutex _mutex;
    private readonly object _gate = new();
    private bool _ownsMutex;
    private bool _disposed;
    private CancellationTokenSource? _listenCts;

    /// <summary>這一份程式持有的單一實例（第一份才有）；App 用來開始接收喚醒通知、結束時釋放。</summary>
    public static SingleInstanceService? Current { get; private set; }

    internal string MutexName { get; }
    internal string PipeName { get; }

    /// <summary>是否為第一份（持有 Mutex）。</summary>
    public bool IsFirstInstance => _ownsMutex;

    internal SingleInstanceService(string key, bool waitForPrevious, TimeSpan? waitTimeout = null)
    {
        // Local\：同一個登入工作階段內有效（遠端桌面上不同使用者各自有一份）
        MutexName = (OperatingSystem.IsWindows() ? @"Local\" : "") + "DataSplitter-" + key;
        PipeName = "DataSplitter-" + key;
        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        _ownsMutex = createdNew;
        if (!_ownsMutex && waitForPrevious)
            _ownsMutex = TryWait(waitTimeout ?? HandoverTimeout);
    }

    /// <summary>
    /// 程式一啟動就呼叫。回傳 true 表示照常啟動；false 表示已經有一份在執行、已通知它顯示主視窗，這一份應該直接結束。
    /// </summary>
    public static bool EnsureSingleInstance(string[] args)
    {
        var waitForPrevious = args.Contains(RestartArgument)
            || args.Contains(UpdateService.UpdatedArgument)
            || args.Contains(UpdateService.UpdateFailedArgument);

        SingleInstanceService instance;
        try
        {
            instance = new SingleInstanceService(DefaultKey(), waitForPrevious);
        }
        catch (Exception ex)
        {
            // 平台不支援具名 Mutex 等狀況：不影響使用，照常啟動
            Trace.WriteLine($"[SingleInstance] 無法建立單一實例鎖：{ex}");
            return true;
        }

        if (instance.IsFirstInstance)
        {
            Current = instance;
            return true;
        }

        if (instance.SignalExisting())
        {
            instance.Dispose();
            return false;
        }

        // 已經有一份但叫不醒（例如正卡在結束中）：再等一下，還是不行就照常啟動，至少讓使用者有視窗可用
        if (instance.TryWait(TimeSpan.FromSeconds(3)))
        {
            Current = instance;
            return true;
        }
        Trace.WriteLine("[SingleInstance] 已有執行中的程式但無法通知它，照常啟動");
        instance.Dispose();
        return true;
    }

    /// <summary>第一份程式開始接收「顯示主視窗」通知；<paramref name="onActivate"/> 在背景執行緒呼叫。</summary>
    public void StartListening(Action onActivate)
    {
        lock (_gate)
        {
            if (_disposed || !_ownsMutex || _listenCts != null) return;
            _listenCts = new CancellationTokenSource();
            var token = _listenCts.Token;
            _ = Task.Run(() => ListenLoopAsync(onActivate, token));
        }
    }

    private async Task ListenLoopAsync(Action onActivate, CancellationToken ct)
    {
        // 下一個連線用的管道一定要在處理（並釋放）目前這個連線「之前」就建好：
        // Linux / macOS 的具名管道是 Unix domain socket，同一個程序的所有伺服器端共用一個監聽 socket，
        // 最後一個伺服器端釋放時監聽 socket 會被關掉。用戶端在我們處理上一則通知期間連進來時，
        // 連線只是排在監聽 socket 的佇列裡（用戶端已寫完、回報成功），若此時監聽 socket 被關掉，那則通知就會遺失。
        // Windows 上預先建好下一個執行個體也能讓連續的喚醒不必等待重新建立管道。
        NamedPipeServerStream? next = null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                NamedPipeServerStream? server = null;
                try
                {
                    server = next ?? CreateServer();
                    next = null;
                    await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                    next = CreateServer();

                    using var reader = new StreamReader(server, Encoding.UTF8);
                    var message = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                    if (message == ActivateMessage)
                    {
                        try { onActivate(); }
                        catch (Exception ex) { Trace.WriteLine($"[SingleInstance] 顯示主視窗失敗：{ex}"); }
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Trace.WriteLine($"[SingleInstance] 接收通知失敗：{ex.Message}");
                    try { await Task.Delay(200, ct).ConfigureAwait(false); }
                    catch (OperationCanceledException) { break; }
                }
                finally
                {
                    if (server != null) await server.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
        finally
        {
            if (next != null) await next.DisposeAsync().ConfigureAwait(false);
        }
    }

    // 同時最多兩個伺服器端：正在處理的連線 + 預先建好、等下一個連線的那一個
    private NamedPipeServerStream CreateServer() =>
        new(PipeName, PipeDirection.In, 2, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

    /// <summary>通知已在執行的那一份顯示主視窗。</summary>
    internal bool SignalExisting()
    {
        try
        {
            using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            client.Connect(ConnectTimeoutMs);
            // Windows 只允許前景程序把別的視窗拉到前面：使用者剛開的這一份有前景權，轉給舊的那一份
            if (OperatingSystem.IsWindows())
                AllowServerToTakeForeground(client);
            var bytes = Encoding.UTF8.GetBytes(ActivateMessage + "\n");
            client.Write(bytes, 0, bytes.Length);
            client.Flush();
            return true;
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[SingleInstance] 通知執行中的程式失敗：{ex.Message}");
            return false;
        }
    }

    private bool TryWait(TimeSpan timeout)
    {
        try
        {
            _ownsMutex = _mutex.WaitOne(timeout);
        }
        catch (AbandonedMutexException)
        {
            // 前一份沒有正常釋放就結束（例如當掉、被強制結束）：Mutex 已經轉給我們
            _ownsMutex = true;
        }
        return _ownsMutex;
    }

    /// <summary>依程式資料夾、使用者與工作階段算出的鍵值（同一份程式才算重複開啟）。</summary>
    internal static string DefaultKey()
    {
        int sessionId;
        try { sessionId = Process.GetCurrentProcess().SessionId; }
        catch { sessionId = 0; }
        return ComputeKey(AppContext.BaseDirectory, Environment.UserName, sessionId);
    }

    internal static string ComputeKey(string appDirectory, string userName, int sessionId)
    {
        var dir = Path.GetFullPath(appDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        // Windows / macOS 的路徑與帳號不分大小寫
        if (!OperatingSystem.IsLinux())
        {
            dir = dir.ToUpperInvariant();
            userName = userName.ToUpperInvariant();
        }
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{dir}|{userName}|{sessionId}"));
        // 管道名稱在 Unix 會變成 socket 路徑，長度有限，取 16 個十六進位字就夠
        return Convert.ToHexString(hash, 0, 8);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _listenCts?.Cancel();
            _listenCts?.Dispose();
            _listenCts = null;
        }
        if (_ownsMutex)
        {
            try { _mutex.ReleaseMutex(); }
            catch (Exception ex) { Trace.WriteLine($"[SingleInstance] 釋放 Mutex 失敗：{ex.Message}"); }
            _ownsMutex = false;
        }
        _mutex.Dispose();
        if (ReferenceEquals(Current, this)) Current = null;
    }

    // ===== Windows：把前景權交給第一份程式 =====

    private static void AllowServerToTakeForeground(NamedPipeClientStream client)
    {
        try
        {
            if (GetNamedPipeServerProcessId(client.SafePipeHandle.DangerousGetHandle(), out var pid) && pid != 0)
                AllowSetForegroundWindow(pid);
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[SingleInstance] AllowSetForegroundWindow 失敗：{ex.Message}");
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint serverProcessId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(uint processId);
}
