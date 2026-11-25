using Microsoft.UI.Xaml;
using ToDo.Core;

namespace ToDo.App;

/// <summary>
/// 今日の消化状況(M13。D-030)と「ふりかえり」ビュー(M16。D-031)の表示の更新。
/// 値は <see cref="ViewModels.MainViewModel.RefreshTodayProgressAsync"/> / <see cref="ViewModels.MainViewModel.RefreshReviewAsync"/> が
/// 一覧の再読込のたびに更新し、描画は部品(<see cref="TodayProgressView"/> / <see cref="ReviewView"/>)が行う。
/// 日付をまたいだとき(0 時)は、タイマーで日付の変化を見て一覧を読み直す(期限が今日の対象・持ち越し・ヒートマップの今日の位置が変わるため)。
/// </summary>
public sealed partial class MainWindow
{
    private DateTime _progressDate = DateTime.Today;

    private void WireTodayProgress()
    {
        VM.TodayProgressUpdated += RenderTodayProgress;
        VM.ReviewUpdated += RenderReview;
        // クリックでの絞り込み(D-032)
        TodayProgressPanel.RingHint = "クリックで未完了のタスクだけ表示 / もう一度で元に戻す";
        TodayProgressPanel.RingClicked += ToggleHideDoneFromRing;
        TodayProgressPanel.DayClicked += async d => await Safe(() => VM.ShowDayAsync(DayFilterKind.Completed, d));
        ReviewPanel.DayRequested += async (kind, d) => await Safe(() => VM.ShowDayAsync(kind, d));
        ReviewPanel.OpenTodayRequested += () => VM.SelectedView = VM.SmartViews.First(v => v.View == SmartView.Today);
        var timer = DispatcherQueue.CreateTimer();
        timer.Interval = TimeSpan.FromSeconds(30);
        timer.Tick += async (_, _) =>
        {
            if (DateTime.Today == _progressDate) return;
            _progressDate = DateTime.Today;
            await Safe(() => VM.ReloadTasksAsync());      // 「今日」の対象・件数・進捗・ヒートマップを新しい日で数え直す
        };
        timer.Start();
    }

    /// <summary>「今日」ビューの進捗リングのクリック: 「完了を隠す」を切り替える(未完了のタスクだけ表示 / 元に戻す)。</summary>
    private async void ToggleHideDoneFromRing()
    {
        HideDoneToggle.IsChecked = HideDoneToggle.IsChecked != true;
        VM.HideDone = HideDoneToggle.IsChecked == true;
        await Safe(() => VM.ReloadTasksAsync());
    }

    /// <summary>日付での絞り込みを解除して、「ふりかえり」/「今日」に戻る。</summary>
    private async void DayFilterClear_Click(object sender, RoutedEventArgs e) => await Safe(() => VM.ClearDayFilterAsync());

    /// <summary>今日ビューの進捗リング・棒を、VM の値で描き直す。</summary>
    private void RenderTodayProgress()
    {
        if (!VM.ShowTodayProgress) return;
        _progressDate = DateTime.Today;
        TodayProgressPanel.Render(VM.CurrentTodayProgress, VM.DailyCounts);
    }

    /// <summary>「ふりかえり」ビューを、VM の値で描き直す。</summary>
    private void RenderReview()
    {
        if (!VM.ShowReview || VM.Review is not { } data) return;
        _progressDate = DateTime.Today;
        ReviewPanel.Render(data);
    }

    /// <summary>テーマが変わったとき、コードで描いた色(リング・棒・ヒートマップ)を描き直す。</summary>
    private void RedrawProgressForTheme()
    {
        TodayProgressPanel.Redraw();
        ReviewPanel.Redraw();
        GanttPanel.Redraw();
    }
}
