using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using ToDo.App.ViewModels;
using ToDo.Core;

namespace ToDo.App;

/// <summary>
/// ペインの開閉と、ウィンドウ幅に応じたレイアウト(D-022・D-023)。最小幅は 360 DIP。
/// 広い(≥ 900): 左ナビ + 一覧 + 詳細。中(700〜900): レール + 一覧 + 詳細(左ナビは全面オーバーレイ)。
/// 狭い(&lt; 700): レール + 一覧(詳細は全面に重ねて「← 戻る」、左ナビは全面オーバーレイ)。
/// 段階・表示の判定は <see cref="PaneLayoutRules"/>(Core)、ここはその結果を画面へ反映する。
/// </summary>
public sealed partial class MainWindow
{
    // ユーザーの設定(保存する)
    private bool _navCollapsed;         // 広いときの左ナビ: レールに折りたたんでいるか
    private bool _detailOpen = true;    // 広い・中のときの詳細ペイン: 開いているか

    // 一時的な状態(保存しない)
    private bool _navOverlayOpen;       // 中・狭いときに、左ナビを全面オーバーレイとして開いている
    private bool _detailOverlayOpen;    // 狭いときに、詳細を全面に重ねて開いている

    private LayoutMode _mode = LayoutMode.Wide;
    private DetailPlacement _detailPlacement = DetailPlacement.Hidden;
    private Brush? _navFullBackground;
    private Brush? _detailBackground;

    private async Task LoadLayoutAsync()
    {
        (_navCollapsed, _detailOpen) = await VM.LoadLayoutAsync();
        ApplyPaneLayout();
    }

    private void SaveLayout() => _ = VM.SaveLayoutAsync(_navCollapsed, _detailOpen);

    /// <summary>重ねて表示するペインの背景(不透明)。</summary>
    private Brush? SolidBackground() =>
        _overlayBrush ?? (Application.Current.Resources.TryGetValue("SolidBackgroundFillColorBaseBrush", out var brush) ? brush as Brush : null);

    /// <summary>設定・ウィンドウ幅・選択中のタスクから、各ペインの幅と表示を決める。</summary>
    private void ApplyPaneLayout()
    {
        var width = Root.ActualWidth;
        _mode = width > 0 ? PaneLayoutRules.ModeFor(width) : LayoutMode.Wide;   // まだ幅が決まっていない(起動直後)ときは広いとして扱う

        VM.SetLayoutMode(_mode);                               // 一覧の行の段の分け方・見出しのグループ名(幅に応じて)
        var hasTask = VM.CurrentTask != null || VM.IsBulk;     // 複数選択中は一括操作を詳細ペインに出す
        UpdateBulkPanel();
        if (_mode == LayoutMode.Wide) _navOverlayOpen = false;                       // 広いときはオーバーレイを使わない
        if (_mode != LayoutMode.Narrow || !hasTask) _detailOverlayOpen = false;      // 重ね表示は、狭いときにタスクを選んでいる間だけ

        // ── 左ナビ ──
        var navInline = PaneLayoutRules.IsNavInlineExpanded(_navCollapsed, _mode);
        var navOverlay = !navInline && _navOverlayOpen;
        NavColumn.Width = new GridLength(PaneLayoutRules.NavColumnWidth(_mode, navInline));
        NavRail.Visibility = PaneLayoutRules.IsNavRailVisible(_mode, navInline) ? Visibility.Visible : Visibility.Collapsed;
        // 狭いときは左のバーを出さず、ハンバーガーと設定のボタンだけを一覧の上部(見出しの左右)に出す
        var headerButtons = PaneLayoutRules.ShowNarrowHeaderButtons(_mode) ? Visibility.Visible : Visibility.Collapsed;
        NarrowSettingsButton.Visibility = headerButtons;
        NavFull.Visibility = navInline || navOverlay ? Visibility.Visible : Visibility.Collapsed;
        _navFullBackground ??= NavFull.Background;
        if (navOverlay)
        {
            // レールの上に、全面オーバーレイとして重ねる(背後は暗くして、タップで閉じる)
            Grid.SetColumnSpan(NavFull, 3);
            NavFull.HorizontalAlignment = HorizontalAlignment.Left;
            NavFull.Width = PaneLayoutRules.NavOverlayWidthFor(width);
            Canvas.SetZIndex(NavFull, 20);
            NavFull.Background = SolidBackground() ?? _navFullBackground;
            NavScrim.Visibility = Visibility.Visible;
        }
        else
        {
            Grid.SetColumnSpan(NavFull, 1);
            NavFull.HorizontalAlignment = HorizontalAlignment.Stretch;
            NavFull.Width = double.NaN;
            Canvas.SetZIndex(NavFull, 0);
            NavFull.Background = _navFullBackground;
            NavScrim.Visibility = Visibility.Collapsed;
        }

        // ── 詳細ペイン ──
        _detailPlacement = PaneLayoutRules.DetailPlacementFor(_mode, _detailOpen, _detailOverlayOpen, hasTask);
        _detailBackground ??= DetailScroll.Background;
        switch (_detailPlacement)
        {
            case DetailPlacement.Inline:
                DetailColumn.Width = new GridLength(PaneLayoutRules.DetailWidth);
                Grid.SetColumn(DetailScroll, 2);
                Grid.SetColumnSpan(DetailScroll, 1);
                Canvas.SetZIndex(DetailScroll, 0);
                DetailScroll.Background = _detailBackground;
                DetailScroll.Visibility = Visibility.Visible;
                break;
            case DetailPlacement.Overlay:
                DetailColumn.Width = new GridLength(0);
                Grid.SetColumn(DetailScroll, 0);
                Grid.SetColumnSpan(DetailScroll, 3);
                Canvas.SetZIndex(DetailScroll, 15);
                DetailScroll.Background = SolidBackground() ?? _detailBackground;
                DetailScroll.Visibility = Visibility.Visible;
                break;
            default:
                DetailColumn.Width = new GridLength(0);
                DetailScroll.Visibility = Visibility.Collapsed;
                break;
        }
        var overlay = _detailPlacement == DetailPlacement.Overlay;
        DetailBackButton.Visibility = overlay ? Visibility.Visible : Visibility.Collapsed;
        DetailTitleText.Visibility = overlay ? Visibility.Collapsed : Visibility.Visible;
        DetailCloseButton.Visibility = overlay ? Visibility.Collapsed : Visibility.Visible;
        OpenDetailButton.Visibility = PaneLayoutRules.ShowOpenDetailButton(_mode, _detailOpen, hasTask) ? Visibility.Visible : Visibility.Collapsed;

        // ── 中央 ──
        CenterPane.Padding = _mode == LayoutMode.Narrow ? new Thickness(8, 8, 8, 8) : new Thickness(16, 12, 16, 12);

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
            // 選択していないボタンは、押していない状態でも角丸の形が見えるよう薄く塗る(選択中はアクセントのスタイルの色)
            if (selected) button.ClearValue(Control.BackgroundProperty);
            else if (Root.Resources.TryGetValue("MoreRestBrush", out var rest) && rest is Brush restBrush) button.Background = restBrush;
        }
    }

    // ───────── 左ナビ ─────────

    private void NavCollapse_Click(object sender, RoutedEventArgs e)
    {
        if (_navOverlayOpen)
        {
            _navOverlayOpen = false;   // オーバーレイを閉じる(設定は変えない)
            ApplyPaneLayout();
            return;
        }
        _navCollapsed = true;
        ApplyPaneLayout();
        SaveLayout();
    }

    private void NavExpand_Click(object sender, RoutedEventArgs e)
    {
        if (_mode == LayoutMode.Wide)
        {
            _navCollapsed = false;
            ApplyPaneLayout();
            SaveLayout();
            return;
        }
        // 中・狭いときは、並べずに全面オーバーレイとして開く(設定は変えない)
        _navOverlayOpen = true;
        ApplyPaneLayout();
    }

    private void NavScrim_Tapped(object sender, TappedRoutedEventArgs e)
    {
        _navOverlayOpen = false;
        ApplyPaneLayout();
    }

    /// <summary>ビューやセクションを選んだら、オーバーレイの左ナビは閉じる。</summary>
    private void CloseNavOverlay()
    {
        if (!_navOverlayOpen) return;
        _navOverlayOpen = false;
        ApplyPaneLayout();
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

    /// <summary>狭いとき、全面に重ねた詳細から一覧へ戻る(選択は維持する)。</summary>
    private void DetailBack_Click(object sender, RoutedEventArgs e)
    {
        _detailOverlayOpen = false;
        ApplyPaneLayout();
    }

    private void OpenDetail_Click(object sender, RoutedEventArgs e) => OpenDetail();

    /// <summary>詳細を開く。狭いときは全面に重ねて表示(保存しない)、それ以外は右のペインを開く(設定を保存)。</summary>
    private void OpenDetail()
    {
        if (_mode == LayoutMode.Narrow)
        {
            _detailOverlayOpen = true;
            ApplyPaneLayout();
            return;
        }
        _detailOpen = true;
        ApplyPaneLayout();
        SaveLayout();
    }

    /// <summary>詳細が表示されていないとき、一覧の行のダブルクリックで開く(行内のボタン・チェックは除く)。</summary>
    private void TaskList_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (_detailPlacement != DetailPlacement.Hidden || VM.SelectedTask == null) return;
        if (e.OriginalSource is not DependencyObject source || RowOf(source) == null || IsInsideButton(source)) return;   // 行以外(余白)では開かない
        OpenDetail();
    }

    /// <summary>狭いとき、一覧の行をタップすると詳細を全面に重ねて開く(行内のボタン・チェックは除く)。</summary>
    private void TaskList_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (_mode != LayoutMode.Narrow || VM.SelectedTask == null) return;
        if (e.OriginalSource is not DependencyObject source || RowOf(source) == null || IsInsideButton(source)) return;   // 行以外(余白)では開かない
        OpenDetail();
    }

    /// <summary>かんばんのカードを選んだとき(狭いときは詳細を重ねて開く)。</summary>
    private void Board_CardSelected(TaskVM task)
    {
        VM.SelectedTask = task;
        if (_mode == LayoutMode.Narrow) OpenDetail();
    }
}
