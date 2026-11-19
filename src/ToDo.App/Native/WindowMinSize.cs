using System.Runtime.InteropServices;

namespace ToDo.App.Native;

/// <summary>
/// ウィンドウの最小サイズを設定する(WM_GETMINMAXINFO)。幅が狭すぎると 3 ペインのレイアウトが崩れる(右の詳細ペインが切れる)ため。
/// WinUI 3 には最小サイズの API が無いので、ウィンドウをサブクラス化する。
/// </summary>
internal sealed class WindowMinSize
{
    private const uint WM_GETMINMAXINFO = 0x0024;
    private delegate nint SubclassProc(nint hWnd, uint msg, nint wParam, nint lParam, nuint id, nuint refData);

    [StructLayout(LayoutKind.Sequential)]
    private struct Point { public int X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MinMaxInfo { public Point Reserved, MaxSize, MaxPosition, MinTrackSize, MaxTrackSize; }

    [DllImport("comctl32.dll")] private static extern bool SetWindowSubclass(nint hWnd, SubclassProc proc, nuint id, nuint refData);
    [DllImport("comctl32.dll")] private static extern nint DefSubclassProc(nint hWnd, uint msg, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint hWnd);

    private readonly SubclassProc _proc;   // GC されないよう保持する
    private readonly double _minWidthDip, _minHeightDip;

    private WindowMinSize(nint hwnd, double minWidthDip, double minHeightDip)
    {
        _minWidthDip = minWidthDip;
        _minHeightDip = minHeightDip;
        _proc = OnMessage;
        SetWindowSubclass(hwnd, _proc, 1, 0);
    }

    /// <summary>最小サイズ(DIP)を設定する。戻り値はウィンドウの生存期間中、保持すること。</summary>
    public static WindowMinSize Apply(nint hwnd, double minWidthDip, double minHeightDip) => new(hwnd, minWidthDip, minHeightDip);

    private nint OnMessage(nint hWnd, uint msg, nint wParam, nint lParam, nuint id, nuint refData)
    {
        if (msg == WM_GETMINMAXINFO)
        {
            var scale = GetDpiForWindow(hWnd) / 96.0;
            var info = Marshal.PtrToStructure<MinMaxInfo>(lParam);
            info.MinTrackSize.X = (int)(_minWidthDip * scale);
            info.MinTrackSize.Y = (int)(_minHeightDip * scale);
            Marshal.StructureToPtr(info, lParam, false);
            return 0;
        }
        return DefSubclassProc(hWnd, msg, wParam, lParam);
    }
}
