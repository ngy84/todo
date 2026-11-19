using System.Runtime.InteropServices;
using System.Text;

namespace ToDo.App.Native;

/// <summary>パッケージ ID(MSIX としてインストールされて実行されているか)の判定。</summary>
internal static class PackageIdentity
{
    private const int APPMODEL_ERROR_NO_PACKAGE = 15700;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref int length, StringBuilder? name);

    /// <summary>MSIX パッケージとして実行されていれば true(未パッケージの exe 実行なら false)。</summary>
    public static bool IsPackaged { get; } = Check();

    private static bool Check()
    {
        var length = 0;
        return GetCurrentPackageFullName(ref length, null) != APPMODEL_ERROR_NO_PACKAGE;
    }
}
