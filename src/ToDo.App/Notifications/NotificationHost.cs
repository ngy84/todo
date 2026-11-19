using ToDo.Core;
using ToDo.Data;

namespace ToDo.App.Notifications;

/// <summary>
/// 通知のスケジューラ(常駐アプリ内で DB を元に発火する。D-009)。
/// 次の通知日時まで待機し(最長 60 秒ごとに再確認 = スリープ復帰・時刻変更に追随)、時刻になったらトーストを表示する。
/// 起動直後に既に過ぎていた通知は「見逃し通知」として同じ経路で表示する(多数なら 1 件に要約)。
/// すべて UI スレッドの同期コンテキスト上で動作する。
/// </summary>
internal sealed class NotificationHost
{
    private static readonly TimeSpan MaxSleep = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan MinSleep = TimeSpan.FromSeconds(1);

    private readonly TodoService _svc;
    private readonly ToastService _toast;
    private readonly SemaphoreSlim _wake = new(0, 1);
    private CancellationTokenSource? _cts;
    private Task? _loop;

    /// <summary>通知の操作でデータが変わった後(完了・スヌーズ)に UI を更新する。</summary>
    public Func<Task>? DataChanged { get; set; }

    /// <summary>「開く」操作(タスク ID、null なら画面を開くだけ)。</summary>
    public Func<Guid?, Task>? OpenRequested { get; set; }

    public NotificationHost(TodoService svc, ToastService toast)
    {
        _svc = svc;
        _toast = toast;
    }

    public void Start()
    {
        if (_loop != null) return;
        _cts = new CancellationTokenSource();
        _loop = RunAsync(_cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _loop = null;
    }

    /// <summary>通知日時が変わった(より早い通知ができた)ことを知らせ、待機を再計算させる。</summary>
    public void Wake()
    {
        try { _wake.Release(); }
        catch (SemaphoreFullException) { /* 既に通知済み */ }
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await ProcessDueAsync();
                var delay = await NextDelayAsync();
                await _wake.WaitAsync(delay, ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                // 通知処理の失敗でアプリを落とさない。少し待って再試行する
                AppLog.Error("NotificationHost.Run", ex);
                try { await Task.Delay(MaxSleep, ct); } catch (OperationCanceledException) { break; }
            }
        }
    }

    private async Task<TimeSpan> NextDelayAsync()
    {
        if (await _svc.GetNextNotifyAtAsync() is not { } next) return MaxSleep;
        var wait = next - DateTime.UtcNow;
        return wait < MinSleep ? MinSleep : wait > MaxSleep ? MaxSleep : wait;
    }

    /// <summary>時刻を過ぎた未通知のタスクを通知し、通知済みにする。</summary>
    public async Task ProcessDueAsync()
    {
        // トーストが使えない環境では通知済みにしない(使えるようになった後に通知できるように)
        if (!_toast.IsAvailable) return;

        var now = DateTime.UtcNow;
        var due = await _svc.GetPendingNotificationsAsync(now);
        if (due.Count == 0) return;

        if (NotificationPlanner.ShouldSummarize(due.Count)) _toast.ShowSummary(due.Count);
        else foreach (var n in due) _toast.ShowTask(n);

        await _svc.MarkNotifiedAsync(due.Select(d => d.TaskId), now);
    }

    /// <summary>トーストの操作(開く / 完了にする / スヌーズ)を処理する。UI スレッドから呼ぶこと。</summary>
    public async Task HandleActionAsync(ToastAction action)
    {
        try
        {
            switch (action.Action)
            {
                case ToastAction.Complete when action.TaskId is { } completeId:
                    await _svc.CompleteTaskAsync(completeId);
                    await _toast.RemoveAsync(completeId);
                    await RefreshAsync();
                    break;

                case ToastAction.SnoozeAction when action.TaskId is { } snoozeId:
                {
                    var until = NotifyRules.SnoozeUntil(action.Snooze ?? SnoozeOption.TenMinutes, DateTime.Now);
                    await _svc.SnoozeAsync(snoozeId, NotifyRules.ToUtc(until));
                    await _toast.RemoveAsync(snoozeId);
                    Wake();
                    await RefreshAsync();
                    break;
                }

                default:
                    if (OpenRequested != null) await OpenRequested(action.TaskId);
                    break;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("NotificationHost.HandleAction", ex);
        }
    }

    private async Task RefreshAsync()
    {
        if (DataChanged != null) await DataChanged();
    }
}
