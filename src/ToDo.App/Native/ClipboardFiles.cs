using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace ToDo.App.Native;

/// <summary>
/// クリップボードにあるファイルのパス一覧(OLE の CF_HDROP)。
/// WinRT の <c>DataPackageView.GetStorageItemsAsync</c> は、多数のファイルがあっても先頭の 16 件しか返さないことが
/// 検証で分かった(51 ファイルの貼り付けで 16 件だけが添付され、エラーも出なかった)ため、貼り付けではこちらを使う。
/// UI スレッド(STA)から呼ぶこと。
/// </summary>
internal static class ClipboardFiles
{
    private const short CF_HDROP = 15;

    [DllImport("ole32.dll")]
    private static extern int OleGetClipboard(out IDataObject dataObject);

    [DllImport("ole32.dll")]
    private static extern void ReleaseStgMedium(ref STGMEDIUM medium);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint DragQueryFile(IntPtr hDrop, uint index, StringBuilder? buffer, uint capacity);

    /// <summary>クリップボードのファイル(フォルダを含む)のパス。ファイルが無ければ空。</summary>
    public static IReadOnlyList<string> GetFilePaths()
    {
        var result = new List<string>();
        if (OleGetClipboard(out var data) != 0 || data == null) return result;
        try
        {
            var format = new FORMATETC
            {
                cfFormat = CF_HDROP, ptd = IntPtr.Zero, dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = -1, tymed = TYMED.TYMED_HGLOBAL,
            };
            if (data.QueryGetData(ref format) != 0) return result;

            data.GetData(ref format, out var medium);
            try
            {
                var hDrop = medium.unionmember;
                var count = DragQueryFile(hDrop, 0xFFFFFFFF, null, 0);
                for (uint i = 0; i < count; i++)
                {
                    var length = DragQueryFile(hDrop, i, null, 0);
                    var sb = new StringBuilder((int)length + 1);
                    DragQueryFile(hDrop, i, sb, length + 1);
                    result.Add(sb.ToString());
                }
            }
            finally { ReleaseStgMedium(ref medium); }
        }
        catch (COMException) { /* クリップボードが他のアプリに使われているなど。ファイルなしとして扱う */ }
        finally { Marshal.ReleaseComObject(data); }
        return result;
    }
}
