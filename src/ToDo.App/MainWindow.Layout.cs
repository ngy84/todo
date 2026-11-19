using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using ToDo.Core;

namespace ToDo.App;

/// <summary>ペインの開閉(D-022): 左ナビはアイコンのみのレールへ、詳細ペインは閉じられ、閉じると中央が広がる。</summary>
public sealed partial class MainWindow
{
    // ユーザーの設定(保存する)
    private bool _navCollapsed;
    private bool _detailOpen = true;

    // 幅が狭くて自動で折りたたまれているときに、ユーザーが明示的に展開した(幅が戻るまで有効。保存しない)
    private bool _navForcedOpenWhenNarrow;

    private async Task LoadLayoutAsync()
    {
        (_navCollapsed, _detailOpen) = await VM.LoadLayoutAsync();
        ApplyPaneLayout();
    }

    private void SaveLayout() => _ = VM.SaveLayoutAsync(_navCollapsed, _detailOpen);

    /// <summary>設定・ウィンドウ幅・選択中のタスクから、各ペインの幅と表示を決める。</summary>
    private void ApplyPaneLayout()
    {
        var width = Root.ActualWidth;
        if (width >= PaneLayoutRules.AutoCollapseNavBelowWidth) _navForcedOpenWhenNarrow = false;

        var navCollapsed = width > 0
            ? PaneLayoutRules.IsNavCollapsed(_navCollapsed, _navForcedOpenWhenNarrow, width)
            : _navCollapsed;   // まだ幅が決まっていない(起動直後)ときは設定だけに従う
        NavColumn.Width = new GridLength(navCollapsed ? PaneLayoutRules.NavRailWidth : PaneLayoutRules.NavWidth);
        NavFull.Visibility = navCollapsed ? Visibility.Collapsed : Visibility.Visible;
        NavRail.Visibility = navCollapsed ? Visibility.Visible : Visibility.Collapsed;

        var hasTask = VM.CurrentTask != null;
        var showDetail = PaneLayoutRules.ShowDetail(_detailOpen, hasTask);
        DetailColumn.Width = new GridLength(showDetail ? PaneLayoutRules.DetailWidth : 0);
        DetailScroll.Visibility = showDetail ? Visibility.Visible : Visibility.Collapsed;
        OpenDetailButton.Visibility = PaneLayoutRules.ShowOpenDetailButton(_detailOpen, hasTask) ? Visibility.Visible : Visibility.Collapsed;
        UpdateRailSelection();
    }

    /// <summary>レールの、現在のスマートビューのボタンを強調する(展開時の一覧の選択表示に相当)。</summary>
    private void UpdateRailSelection()
    {
        var accent = Application.Current.Resources.TryGetValue("AccentButtonStyle", out var style) ? style as Style : null;
        foreach (var child in NavRailViews.Children)
        {
            if (child is not Button { Tag: string tag } button || !int.TryParse(tag, out var i)) continue;
            var selected = i >= 0 && i < VM.SmartViews.Count && ReferenceEquals(VM.SelectedView, VM.SmartViews[i]);
            button.Style = selected ? accent : null;
        }
    }

    // ───────── 左ナビ ─────────

    private void NavCollapse_Click(object sender, RoutedEventArgs e)
    {
        _navCollapsed = true;
        _navForcedOpenWhenNarrow = false;
        ApplyPaneLayout();
        SaveLayout();
    }

    private void NavExpand_Click(object sender, RoutedEventArgs e)
    {
        _navCollapsed = false;
        // 幅が狭くて自動で折りたたまれていた場合は、幅が戻るまで展開したままにする
        if (Root.ActualWidth < PaneLayoutRules.AutoCollapseNavBelowWidth) _navForcedOpenWhenNarrow = true;
        ApplyPaneLayout();
        SaveLayout();
    }

    /// <summary>レールのスマートビュー(今日 / 期限切れ / フラグ付き / すべて)。</summary>
    private void NavRailView_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } && int.TryParse(tag, out var i) && i >= 0 && i < VM.SmartViews.Count)
            VM.SelectedView = VM.SmartViews[i];
    }

    // ───────── 詳細ペイン ─────────

    private void DetailClose_Click(object sender, RoutedEventArgs e)
    {
        _detailOpen = false;
        ApplyPaneLayout();
        SaveLayout();
    }

    private void OpenDetail_Click(object sender, RoutedEventArgs e) => OpenDetail();

    private void OpenDetail()
    {
        _detailOpen = true;
        ApplyPaneLayout();
        SaveLayout();
    }

    /// <summary>閉じているとき、一覧の行のダブルクリックで開く(行内のボタン・チェックは除く)。</summary>
    private void TaskList_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (_detailOpen || VM.SelectedTask == null) return;
        if (e.OriginalSource is DependencyObject source && IsInsideButton(source)) return;
        OpenDetail();
    }
}
