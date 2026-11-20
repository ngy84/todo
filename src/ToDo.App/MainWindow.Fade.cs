using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using ToDo.Core;
using Windows.UI;

namespace ToDo.App;

/// <summary>
/// 行の「…」の背後の文字をフェードさせるグラデーションの色(D-023)。
/// 左は「同じ色味で透明」、右は「実際の行の背景色」にする。実際の行の背景は「ウィンドウ背景 + (左ペインは)レイヤー色 + ホバーの強調色」
/// の重なりなので、層ごとのブラシ(<c>FadeBaseBrush</c> / <c>FadeLayerBrush</c> / <c>FadeHoverBrush</c>)を重ねて同じ色にする。
/// 色はテーマのリソースから実行時に取り、XAML のブラシ(3 つの停止点)の色を書き換える。
/// </summary>
/// <remarks>
/// 透明側を「透明な黒(#00000000)」にすると、色への補間の途中で黒ずんだ帯(暗いグレー)が出るため、必ず右端と同じ RGB のアルファ 0 にする。
/// ウィンドウ背景は #F3F3F3(SolidBackgroundFillColorBase)ではなく #FFFFFF(ApplicationPageBackgroundThemeBrush)だった(実測)。
/// </remarks>
public sealed partial class MainWindow
{
    private void ConfigureFadeBrushes()
    {
        var dark = Root.ActualTheme == ElementTheme.Dark;
        var page = ThemeColor("ApplicationPageBackgroundThemeBrush", dark ? Color.FromArgb(255, 0x20, 0x20, 0x20) : Colors.White);
        var layer = ThemeColor("LayerFillColorDefaultBrush", dark ? Color.FromArgb(0x4C, 0x3A, 0x3A, 0x3A) : Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF));
        // すべてのプリセット(スタンダードも)でウィンドウ・ペインの背景を直接設定しているので、その色(不透明)に合わせる(M12)
        if (_theme is { } t && UiColors.TryParse(t.Page, out var tp) && UiColors.TryParse(t.Layer, out var tl))
        {
            page = tp;
            layer = tl;
        }
        var hover = ThemeColor("SubtleFillColorSecondaryBrush", dark ? Color.FromArgb(0x0F, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x09, 0, 0, 0));

        SetFade("FadeBaseBrush", Color.FromArgb(255, page.R, page.G, page.B));   // ウィンドウ背景は不透明
        SetFade("FadeLayerBrush", layer);
        SetFade("FadeHoverBrush", hover);

        // 「…」ボタンの背景(想定の見た目: 行の上に薄い角丸の背景)。明るいテーマは薄い黒、暗いテーマは薄い白
        if (Root.Resources.TryGetValue("MoreRestBrush", out var rest) && rest is SolidColorBrush restBrush)
            restBrush.Color = dark ? Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x1A, 0, 0, 0);

        // 期限切れ・今日の文字色。ダークの背景(#202020 など)で十分なコントラストになる明るい色にする
        SetBrushColor("OverdueTextBrush", dark ? Color.FromArgb(255, 0xFF, 0x6E, 0x6E) : Color.FromArgb(255, 0xD1, 0x34, 0x38));
        SetBrushColor("TodayTextBrush", dark ? Color.FromArgb(255, 0xF2, 0xA6, 0x3A) : Color.FromArgb(255, 0xC7, 0x77, 0x00));
    }

    private void SetBrushColor(string key, Color color)
    {
        if (Root.Resources.TryGetValue(key, out var v) && v is SolidColorBrush b) b.Color = color;
    }

    private void SetFade(string key, Color color)
    {
        if (!Root.Resources.TryGetValue(key, out var value) || value is not LinearGradientBrush brush || brush.GradientStops.Count < 3) return;
        brush.GradientStops[0].Color = Color.FromArgb(0, color.R, color.G, color.B);   // 同じ色味で透明
        brush.GradientStops[1].Color = color;
        brush.GradientStops[2].Color = color;
    }

    // いまのテーマ(Root の RequestedTheme。システムとは限らない)で解決する
    private static Color ThemeColor(string brushKey, Color fallback) =>
        UiColors.ThemeBrush(brushKey, new SolidColorBrush(fallback)) is SolidColorBrush b ? b.Color : fallback;
}
