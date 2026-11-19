using System.Runtime.InteropServices;

namespace ToDo.App.Native;

/// <summary>
/// マウスカーソルの現在位置(ウィンドウのクライアント座標)を取得する。
/// ポインターが窓の外へ出たときの退出イベントは、最後に窓の内側にいたときの座標を報告するため、イベントの座標だけでは
/// 「まだ一覧の中にいる」のか「外へ出た」のかを区別できない。そのため、実際のカーソル位置で判定する。
/// </summary>
internal static class CursorPosition
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] private static extern bool ScreenToClient(nint hWnd, ref Point p);

    /// <summary>カーソルの位置を、ウィンドウのクライアント座標(DIP)で返す。取得できなければ false。</summary>
    public static bool TryGetClientDip(nint hwnd, double rasterizationScale, out double x, out double y)
    {
        x = y = 0;
        if (rasterizationScale <= 0 || !GetCursorPos(out var p) || !ScreenToClient(hwnd, ref p)) return false;
        x = p.X / rasterizationScale;
        y = p.Y / rasterizationScale;
        return true;
    }
}
