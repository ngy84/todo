namespace ToDo.Core;

/// <summary>ペイン(左ナビ・詳細)の開閉と幅の規則(D-022)。単位は DIP。</summary>
public static class PaneLayoutRules
{
    /// <summary>左ナビの通常の幅。</summary>
    public const double NavWidth = 260;

    /// <summary>左ナビを折りたたんだとき(アイコンのみのレール)の幅。</summary>
    public const double NavRailWidth = 52;

    /// <summary>詳細ペインの幅。</summary>
    public const double DetailWidth = 360;

    /// <summary>ウィンドウ幅がこれより狭いとき、左ナビは自動でレールに折りたたまれる。</summary>
    public const double AutoCollapseNavBelowWidth = 1100;

    /// <summary>
    /// 左ナビをレールにするか。ユーザーが折りたたんだとき、または幅が狭いとき(ただし狭い幅でユーザーが明示的に展開した場合を除く)。
    /// </summary>
    public static bool IsNavCollapsed(bool userCollapsed, bool userForcedOpenWhenNarrow, double windowWidth) =>
        userCollapsed || (windowWidth < AutoCollapseNavBelowWidth && !userForcedOpenWhenNarrow);

    /// <summary>詳細ペインを表示するか。開いていて、かつタスクが選択されているとき(選択が無いと中身が空のため、領域を中央に回す)。</summary>
    public static bool ShowDetail(bool detailOpen, bool hasSelectedTask) => detailOpen && hasSelectedTask;

    /// <summary>「詳細を開く」ボタンを出すか。閉じていて、タスクが選択されているとき。</summary>
    public static bool ShowOpenDetailButton(bool detailOpen, bool hasSelectedTask) => !detailOpen && hasSelectedTask;
}
