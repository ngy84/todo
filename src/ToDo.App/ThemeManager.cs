using Microsoft.UI.Xaml;
using ToDo.Core;
using Windows.UI;

namespace ToDo.App;

/// <summary>
/// プリセットのアクセント色を、システムのアクセント色のリソースへ設定する(M12。D-028)。
/// コントロールが作られる前(<c>MainWindow</c> の生成前)に設定する必要があるため、起動時にだけ呼ぶ。
/// スタンダードは何も設定せず、Windows のアクセント色をそのまま使う。
/// </summary>
internal static class ThemeManager
{
    /// <summary>
    /// アクセント色を設定する。ライトのテーマで使われる <c>SystemAccentColorDark1</c> にはライト用の色、
    /// ダークのテーマで使われる <c>SystemAccentColorLight2</c> にはダーク用の色をそのまま入れる(テストしたコントラストと一致させる)。
    /// </summary>
    public static void ApplyAccent(ThemePreset preset)
    {
        var light = ThemeRules.Resolve(preset, dark: false).Accent;
        var dark = ThemeRules.Resolve(preset, dark: true).Accent;
        if (light == null || dark == null) return;

        var shades = ThemeRules.Shades(light);
        var res = Application.Current.Resources;
        res["SystemAccentColor"] = Parse(light);
        res["SystemAccentColorDark1"] = Parse(light);
        res["SystemAccentColorDark2"] = Parse(shades.Dark2);
        res["SystemAccentColorDark3"] = Parse(shades.Dark3);
        res["SystemAccentColorLight1"] = Parse(ThemeRules.Shades(dark).Light1);
        res["SystemAccentColorLight2"] = Parse(dark);
        res["SystemAccentColorLight3"] = Parse(ThemeRules.Shades(dark).Light3);
    }

    /// <summary>
    /// コンパクトのとき、WinUI の密度リソース(コントロールの高さ・余白を詰める)を、標準のリソースの後ろへ追加する。
    /// コントロールが作られる前に呼ぶ必要があるため、起動時にだけ呼ぶ(D-034)。
    /// </summary>
    public static void ApplyDensity(UiDensity density)
    {
        if (density != UiDensity.Compact) return;
        Application.Current.Resources.MergedDictionaries.Add(
            new ResourceDictionary { Source = new Uri("ms-appx:///Microsoft.UI.Xaml/DensityStyles/Compact.xaml") });
    }

    private static Color Parse(string hex)
    {
        var (r, g, b) = ContrastRules.Parse(hex);
        return Color.FromArgb(255, (byte)r, (byte)g, (byte)b);
    }
}
