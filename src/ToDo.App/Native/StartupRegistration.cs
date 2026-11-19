using Microsoft.Win32;

namespace ToDo.App.Native;

/// <summary>
/// Windows ログイン時の自動起動(HKCU の Run キー)。バックグラウンド起動用に <c>--background</c> を付ける。
/// 未パッケージ配布のための方式(MSIX 化(M7)後は StartupTask へ移行する。D-019)。
/// </summary>
internal static class StartupRegistration
{
    public const string BackgroundArg = "--background";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "ToDo";

    /// <summary>開発用ビルド(bin\Debug 配下)かどうか。開発機の自動起動を汚さないため、登録の対象外にする。</summary>
    public static bool IsDevBuild =>
        (Environment.ProcessPath ?? "").Contains(@"\bin\Debug\", StringComparison.OrdinalIgnoreCase);

    public static bool IsRegistered
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) != null;
        }
    }

    /// <summary>自動起動の登録/解除を現在の設定に合わせる。</summary>
    public static void Apply(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (key == null) return;
            if (enabled && !IsDevBuild && Environment.ProcessPath is { } exe)
                key.SetValue(ValueName, $"\"{exe}\" {BackgroundArg}");
            else
                key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception ex)
        {
            AppLog.Error("StartupRegistration.Apply", ex);
        }
    }
}
