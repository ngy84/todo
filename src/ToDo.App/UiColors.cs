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

    /// <summary>テーマリソースのブラシを取得する。見つからなければ fallback を返す。</summary>
    public static Brush ThemeBrush(string key, Brush fallback) =>
        Microsoft.UI.Xaml.Application.Current.Resources.TryGetValue(key, out var v) && v is Brush b ? b : fallback;

    public static SolidColorBrush Brush(string? hex) =>
        new(TryParse(hex, out var c) ? c : Colors.Gray);
}
