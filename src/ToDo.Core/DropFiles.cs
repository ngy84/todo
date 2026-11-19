using System.Text;

namespace ToDo.Core;

/// <summary>
/// クリップボード・ドラッグ&ドロップの「FileDrop」(CF_HDROP)形式のデータ(Windows の DROPFILES 構造)からファイルのパスを取り出す。
/// WinRT の <c>GetStorageItemsAsync</c> は多数のファイルを先頭 16 件に切り詰める(検証で確認)ため、
/// 生の FileDrop データを読んで全件のパスを取得するために使う。
/// </summary>
public static class DropFiles
{
    /// <summary>DROPFILES ヘッダーの大きさ(pFiles 4 + pt 8 + fNC 4 + fWide 4)。</summary>
    private const int HeaderSize = 20;

    /// <summary>
    /// パス一覧を取り出す。ワイド文字(UTF-16)の形式のみ対応し、それ以外・壊れたデータは空を返す。
    /// 並びはデータの順。
    /// </summary>
    public static IReadOnlyList<string> ParsePaths(ReadOnlySpan<byte> data)
    {
        var result = new List<string>();
        if (data.Length < HeaderSize) return result;

        var offset = BitConverter.ToInt32(data[..4]);
        var isWide = BitConverter.ToInt32(data.Slice(16, 4)) != 0;
        if (!isWide || offset < HeaderSize || offset > data.Length) return result;

        // UTF-16 の文字列が NUL 区切りで並び、空文字列(NUL NUL)で終わる
        var list = data[offset..];
        var start = 0;
        for (var i = 0; i + 1 < list.Length; i += 2)
        {
            if (list[i] != 0 || list[i + 1] != 0) continue;
            if (i == start) break;                                   // 空文字列 = 終端
            result.Add(Encoding.Unicode.GetString(list[start..i]));
            start = i + 2;
        }
        return result;
    }
}
