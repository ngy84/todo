using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using ToDo.Core;
using Windows.UI;

namespace ToDo.App;

/// <summary>
/// 独自のタイトルバー(D-029)。コンテンツをタイトルバーの領域まで広げ、左上にハンバーガー(左ナビの開閉)、
/// 中央をウィンドウのドラッグ領域、右をシステムのウィンドウ操作ボタン(最小化・最大化・閉じる)の分だけ空ける。
/// 色はテーマ(モード + 配色プリセット)に合わせる(<see cref="ApplyTitleBarTheme"/>)。
/// </summary>
public sealed partial class MainWindow
{
    private bool _titleBarCustom;

    private void ConfigureTitleBar()
    {
        if (!AppWindowTitleBar.IsCustomizationSupported()) { TitleBarGrid.Visibility = Visibility.Collapsed; return; }

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleDragRegion);                       // ドラッグ領域。ハンバーガーはこの外にあるので、クリックできる
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;   // 標準の高さ(32 DIP)。ハンバーガーもこの高さに合わせる
        _titleBarCustom = true;

        Root.Loaded += (_, _) => UpdateTitleBarInsets();
        Root.SizeChanged += (_, _) => UpdateTitleBarInsets();
        // システムのライト/ダークが切り替わったとき(モードがシステムのとき)、配色のライト/ダーク側の色へ切り替える
        Root.ActualThemeChanged += (_, _) => { if (_themeCaptured && _themeMode == ThemeMode.System) ApplyTheme(_themeMode, _themePreset); };
    }

    /// <summary>右の、システムのウィンドウ操作ボタンの分の幅(物理ピクセル → DIP)を空ける。</summary>
    private void UpdateTitleBarInsets()
    {
        if (!_titleBarCustom) return;
        var scale = Root.XamlRoot?.RasterizationScale ?? 1.0;
        TitleBarRightInset.Width = new GridLength(AppWindow.TitleBar.RightInset / scale);
        TitleBarGrid.Padding = new Thickness(AppWindow.TitleBar.LeftInset / scale, 0, 0, 0);
    }

    /// <summary>
    /// タイトルバーの背景とウィンドウ操作ボタンの色を、テーマに合わせる。ホワイトは背景を透明(元の見た目)、
    /// それ以外のプリセットはペインと同じ色(レイヤー)で塗る。文字・ボタンの色はプリセットの本文の色(コントラストは単体テストで検証済み)。
    /// </summary>
    private void ApplyTitleBarTheme()
    {
        if (!_titleBarCustom || _theme is not { } t) return;

        TitleBarGrid.Background = _themePreset == ThemePreset.White ? null : UiColors.Brush(t.Layer);

        var fg = ColorOf(t.Text);
        var secondary = ColorOf(t.SecondaryText);
        var bar = AppWindow.TitleBar;
        bar.BackgroundColor = Colors.Transparent;
        bar.InactiveBackgroundColor = Colors.Transparent;
        bar.ButtonBackgroundColor = Colors.Transparent;
        bar.ButtonInactiveBackgroundColor = Colors.Transparent;
        bar.ButtonForegroundColor = fg;
        bar.ButtonInactiveForegroundColor = secondary;
        bar.ButtonHoverForegroundColor = fg;
        bar.ButtonPressedForegroundColor = fg;
        bar.ButtonHoverBackgroundColor = Color.FromArgb(0x24, fg.R, fg.G, fg.B);     // 文字色を薄く重ねる(ライトは黒、ダークは白)
        bar.ButtonPressedBackgroundColor = Color.FromArgb(0x3A, fg.R, fg.G, fg.B);

        TitleBarText.Foreground = UiColors.Brush(t.Text);
    }

    private static Color ColorOf(string hex)
    {
        var (r, g, b) = ContrastRules.Parse(hex);
        return Color.FromArgb(255, (byte)r, (byte)g, (byte)b);
    }

    // ───────── ハンバーガー(左ナビの開閉) ─────────

    /// <summary>
    /// 左ナビを開閉する。オーバーレイを開いているなら閉じる。広いときは、並べて表示する / レールに折りたたむ(設定を保存)、
    /// 中・狭いときは、全面オーバーレイとして開く(設定は変えない)。
    /// </summary>
    private void NavToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_navOverlayOpen || (_mode == LayoutMode.Wide && !_navCollapsed)) NavCollapse_Click(sender, e);
        else NavExpand_Click(sender, e);
    }
}
