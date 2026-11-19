namespace ToDo.Core;

/// <summary>ウィンドウ幅に応じたレイアウトの段階(D-023)。</summary>
public enum LayoutMode
{
    /// <summary>狭い(&lt; 700 DIP): 1 ペイン。左ナビはレール、詳細は全面に重ねて表示する。</summary>
    Narrow,
    /// <summary>中(700〜900 DIP): レール + 一覧 + 詳細。左ナビを広げると全面オーバーレイ。</summary>
    Medium,
    /// <summary>広い(900 DIP 以上): 左ナビ + 一覧 + 詳細。左ナビはユーザーの設定でレールにも折りたためる。</summary>
    Wide,
}

/// <summary>詳細ペインの表示のしかた。</summary>
public enum DetailPlacement
{
    Hidden,
    /// <summary>右のペイン(一覧と並べて表示)。</summary>
    Inline,
    /// <summary>全面に重ねて表示(狭い幅。「← 戻る」で一覧へ戻る)。</summary>
    Overlay,
}

/// <summary>ペイン(左ナビ・詳細)の開閉と幅の規則(D-022・D-023)。単位は DIP。</summary>
public static class PaneLayoutRules
{
    /// <summary>アプリの最小の大きさ(幅 360 DIP。D-023)。</summary>
    public const double MinWindowWidth = 360;
    public const double MinWindowHeight = 480;

    /// <summary>左ナビの通常の幅。</summary>
    public const double NavWidth = 260;

    /// <summary>左ナビを折りたたんだとき(アイコンのみのレール)の幅。</summary>
    public const double NavRailWidth = 56;

    /// <summary>左ナビを全面オーバーレイとして開くときの幅(ウィンドウが狭ければウィンドウ幅まで)。</summary>
    public const double NavOverlayWidth = 280;

    /// <summary>詳細ペイン(右)の幅。</summary>
    public const double DetailWidth = 360;

    /// <summary>この幅より狭いと「狭い」(1 ペイン)。</summary>
    public const double NarrowBelowWidth = 700;

    /// <summary>
    /// この幅以上で「広い」(左ナビを広げたまま、一覧・詳細と並べる。既定)。これより狭いと、左ナビはレールになる。
    /// 左ナビ 260 + 一覧(最小 240 台)+ 詳細 360 が収まる幅として 900 にした(以前は 1100。中くらいの幅でも左ペインを出す指摘で下げた)。
    /// </summary>
    public const double WideFromWidth = 900;

    public static LayoutMode ModeFor(double windowWidth) =>
        windowWidth < NarrowBelowWidth ? LayoutMode.Narrow
        : windowWidth < WideFromWidth ? LayoutMode.Medium
        : LayoutMode.Wide;

    /// <summary>左ナビを(レールではなく)通常の幅で並べて表示するか。広いときだけで、ユーザーが折りたたんでいなければ。</summary>
    public static bool IsNavInlineExpanded(bool userCollapsed, LayoutMode mode) =>
        mode == LayoutMode.Wide && !userCollapsed;

    /// <summary>
    /// 左のバー(レール)を出すか。左ナビを並べて広げていないとき(中、または広いときにユーザーが折りたたんだとき)。
    /// 狭いときはバーを出さず、ハンバーガーと設定のボタンだけを一覧の上部に出す。
    /// </summary>
    public static bool IsNavRailVisible(LayoutMode mode, bool navInlineExpanded) =>
        mode != LayoutMode.Narrow && !navInlineExpanded;

    /// <summary>左の列の幅(広げた左ナビ / レール / 狭いときは 0)。</summary>
    public static double NavColumnWidth(LayoutMode mode, bool navInlineExpanded) =>
        navInlineExpanded ? NavWidth : mode == LayoutMode.Narrow ? 0 : NavRailWidth;

    /// <summary>狭いときに、一覧の上部へ出すハンバーガー(左ナビを開く)と設定のボタンを出すか。</summary>
    public static bool ShowNarrowHeaderButtons(LayoutMode mode) => mode == LayoutMode.Narrow;

    /// <summary>左ナビを全面オーバーレイとして開くときの幅。</summary>
    public static double NavOverlayWidthFor(double windowWidth) => Math.Min(NavOverlayWidth, windowWidth);

    /// <summary>
    /// 詳細ペインの表示のしかた。タスクが選択されていないときは出さない(中身が空のため、領域を中央に回す)。
    /// 狭い幅では、並べずに全面に重ねて表示し(<paramref name="overlayOpen"/>)、それ以外では右のペインとして表示する(<paramref name="detailOpen"/>)。
    /// </summary>
    public static DetailPlacement DetailPlacementFor(LayoutMode mode, bool detailOpen, bool overlayOpen, bool hasSelectedTask)
    {
        if (!hasSelectedTask) return DetailPlacement.Hidden;
        if (mode == LayoutMode.Narrow) return overlayOpen ? DetailPlacement.Overlay : DetailPlacement.Hidden;
        return detailOpen ? DetailPlacement.Inline : DetailPlacement.Hidden;
    }

    /// <summary>「詳細を開く」ボタンを出すか。並べて表示できる幅で、閉じていて、タスクが選択されているとき(狭い幅はタップで開く)。</summary>
    public static bool ShowOpenDetailButton(LayoutMode mode, bool detailOpen, bool hasSelectedTask) =>
        mode != LayoutMode.Narrow && !detailOpen && hasSelectedTask;
}
