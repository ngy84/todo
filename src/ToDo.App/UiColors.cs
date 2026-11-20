using Microsoft.UI;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace ToDo.App;

/// <summary>"#RRGGBB" 形式の色文字列(ステータスの色)を扱う。</summary>
public static class UiColors
{
    /// <summary>ステータスの色として選べるプリセット。</summary>
    public static readonly string[] Presets =
    {
        "#8A8A8A", "#0F7BD8", "#2E9E5B", "#D83B01", "#8E24AA", "#C79A00", "#00897B", "#C2185B",
    };

    public static bool TryParse(string? hex, out Color color)
    {
        color = Colors.Gray;
        if (string.IsNullOrWhiteSpace(hex)) return false;
        var s = hex.Trim().TrimStart('#');
        if (s.Length != 6 || !int.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var rgb)) return false;
        color = Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    /// <summary>
    /// いま使っているテーマ(ライト / ダーク。<c>MainWindow.ApplyTheme</c> が設定する。起動直後は Default)。
    /// <c>Application.Resources</c> の検索は「アプリのテーマ(システムの設定)」で解決されるため、モードを設定画面で
    /// ライト/ダークに固定したときに食い違う。コードで取る色とダイアログの <c>RequestedTheme</c> には、この値を使う。
    /// </summary>
    public static Microsoft.UI.Xaml.ElementTheme Theme { get; set; } = Microsoft.UI.Xaml.ElementTheme.Default;

    /// <summary>テーマリソースのブラシを、いまのテーマ(<see cref="Theme"/>)で取得する。見つからなければ fallback を返す。</summary>
    public static Brush ThemeBrush(string key, Brush fallback)
    {
        var res = Microsoft.UI.Xaml.Application.Current.Resources;
        if (Theme != Microsoft.UI.Xaml.ElementTheme.Default && Find(res, key, Theme.ToString()) is Brush themed) return themed;
        return res.TryGetValue(key, out var v) && v is Brush b ? b : fallback;
    }

    // 辞書(と、結合された辞書)の ThemeDictionaries["Light" / "Dark"] から、key を探す
    private static object? Find(Microsoft.UI.Xaml.ResourceDictionary dict, string key, string theme)
    {
        if (dict.ThemeDictionaries.TryGetValue(theme, out var td) && td is Microsoft.UI.Xaml.ResourceDictionary themeDict
            && themeDict.TryGetValue(key, out var found)) return found;
        foreach (var merged in dict.MergedDictionaries)
            if (Find(merged, key, theme) is { } r) return r;
        return null;
    }

    public static SolidColorBrush Brush(string? hex) =>
        new(TryParse(hex, out var c) ? c : Colors.Gray);
}
