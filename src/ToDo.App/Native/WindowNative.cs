using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;

namespace ToDo.App.Native;

/// <summary>ウィンドウの表示・非表示・前面化。</summary>
internal static class WindowNative
{
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int cmd);
    [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool attach);
    [DllImport("user32.dll")] private static extern bool BringWindowToTop(IntPtr hWnd);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    private const int SW_RESTORE = 9;

    /// <summary>非表示(トレイ格納中)でも最小化でも、ウィンドウを表示して前面に出す。</summary>
    public static void Bring(Window window)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        window.AppWindow.Show();
        if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        window.Activate();

        // 前面化が拒否される場合は、前面スレッドに入力をアタッチして許可を得る。
        // (以前は Alt キーを偽装送信していたが、他アプリのメニュー/ランチャーが反応するため廃止)
        if (GetForegroundWindow() == hwnd) return;
        if (SetForegroundWindow(hwnd) && GetForegroundWindow() == hwnd) return;

        var fg = GetForegroundWindow();
        var fgThread = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, out _);
        var thisThread = GetCurrentThreadId();
        var attached = fgThread != 0 && fgThread != thisThread && AttachThreadInput(thisThread, fgThread, true);
        try
        {
            BringWindowToTop(hwnd);
            SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attached) AttachThreadInput(thisThread, fgThread, false);
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);

    /// <summary>ウィンドウを作る前の致命的なエラーを、OS のメッセージボックスで知らせる(OK のみ)。</summary>
    public static void ShowFatalError(string title, string message) => MessageBoxW(IntPtr.Zero, message, title, 0x10 /* MB_ICONERROR */);

    /// <summary>ウィンドウをタスクバーからも隠す(トレイへ格納)。</summary>
    public static void HideToTray(Window window) => window.AppWindow.Hide();
}
