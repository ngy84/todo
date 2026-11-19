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
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, int flags, int extra);

    private const int SW_RESTORE = 9;
    private const byte VK_MENU = 0x12;
    private const int KEYEVENTF_KEYUP = 0x2;

    /// <summary>非表示(トレイ格納中)でも最小化でも、ウィンドウを表示して前面に出す。</summary>
    public static void Bring(Window window)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        window.AppWindow.Show();
        if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        window.Activate();

        // 他のアプリが前面のときは SetForegroundWindow が拒否されることがあるため、Alt キーの押下で許可を得る
        keybd_event(VK_MENU, 0, 0, 0);
        keybd_event(VK_MENU, 0, KEYEVENTF_KEYUP, 0);
        SetForegroundWindow(hwnd);
    }

    /// <summary>ウィンドウをタスクバーからも隠す(トレイへ格納)。</summary>
    public static void HideToTray(Window window) => window.AppWindow.Hide();
}
