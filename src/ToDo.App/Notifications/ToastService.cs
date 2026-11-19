using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using ToDo.Core;
using ToDo.Data;

namespace ToDo.App.Notifications;

/// <summary>トースト通知から返ってきた操作。</summary>
internal sealed record ToastAction(string Action, Guid? TaskId, SnoozeOption? Snooze)
{
    public const string Open = "open";
    public const string Complete = "complete";
    public const string SnoozeAction = "snooze";
}

/// <summary>
/// Windows App SDK の AppNotificationManager によるトースト通知(仕様 4.7)。
/// 操作ボタン: 開く / 完了にする / スヌーズ(10 分後・1 時間後・明日)。
/// 操作の結果は <see cref="ActionInvoked"/> で通知する(任意のスレッドから発生するため、受け側で UI スレッドへ移すこと)。
/// </summary>
internal sealed class ToastService
{
    private const string ArgAction = "action";
    private const string ArgTaskId = "taskId";
    private const string InputSnooze = "snooze";
    private const string Group = "tasks";

    public bool IsAvailable { get; private set; }

    public event Action<ToastAction>? ActionInvoked;

    /// <summary>通知の受け付けを開始する。失敗しても(環境により未対応の場合など)アプリは動作を続ける。</summary>
    public void Initialize()
    {
        try
        {
            AppNotificationManager.Default.NotificationInvoked += (_, e) =>
                ActionInvoked?.Invoke(Parse(e.Arguments, e.UserInput));
            AppNotificationManager.Default.Register();
            IsAvailable = true;
        }
        catch (Exception ex)
        {
            IsAvailable = false;
            AppLog.Error("ToastService.Initialize", ex);
        }
    }

    public void Unregister()
    {
        try { AppNotificationManager.Default.Unregister(); }
        catch (Exception ex) { AppLog.Error("ToastService.Unregister", ex); }
    }

    /// <summary>起動時(トーストのクリックでアプリが起動された場合)や、二重起動のリダイレクトで届いた操作を解釈する。</summary>
    public static ToastAction Parse(IDictionary<string, string> arguments, IDictionary<string, string>? userInput)
    {
        arguments.TryGetValue(ArgAction, out var action);
        Guid? taskId = arguments.TryGetValue(ArgTaskId, out var id) && Guid.TryParse(id, out var g) ? g : null;
        SnoozeOption? snooze = null;
        if (userInput != null && userInput.TryGetValue(InputSnooze, out var s))
            snooze = s switch { "oneHour" => SnoozeOption.OneHour, "tomorrow" => SnoozeOption.Tomorrow, _ => SnoozeOption.TenMinutes };
        return new ToastAction(action ?? ToastAction.Open, taskId, snooze);
    }

    /// <summary>タスクの通知を表示する。</summary>
    public void ShowTask(DueNotification n)
    {
        if (!IsAvailable) return;
        var id = n.TaskId.ToString();

        var body = n.Location;
        if (n.DueDate is { } due)
            body += $"\n期限: {Format(due, n.DueHasTime)}";

        var builder = new AppNotificationBuilder()
            .AddArgument(ArgAction, ToastAction.Open)        // 本文のクリック = 開く
            .AddArgument(ArgTaskId, id)
            .AddText(n.Title)
            .AddText(body)
            .AddComboBox(new AppNotificationComboBox(InputSnooze)
                .AddItem("tenMinutes", "10 分後")
                .AddItem("oneHour", "1 時間後")
                .AddItem("tomorrow", "明日(9:00)")
                .SetSelectedItem("tenMinutes"))
            .AddButton(new AppNotificationButton("完了にする")
                .AddArgument(ArgAction, ToastAction.Complete).AddArgument(ArgTaskId, id))
            .AddButton(new AppNotificationButton("スヌーズ")
                .AddArgument(ArgAction, ToastAction.SnoozeAction).AddArgument(ArgTaskId, id))
            .AddButton(new AppNotificationButton("開く")
                .AddArgument(ArgAction, ToastAction.Open).AddArgument(ArgTaskId, id));

        var notification = builder.BuildNotification();
        notification.Tag = n.TaskId.ToString("N");
        notification.Group = Group;
        Show(notification);
    }

    /// <summary>多数の通知(見逃し・同時多発)を 1 件にまとめて表示する。</summary>
    public void ShowSummary(int count)
    {
        if (!IsAvailable) return;
        var notification = new AppNotificationBuilder()
            .AddArgument(ArgAction, ToastAction.Open)
            .AddText($"{count} 件のタスクの通知があります")
            .AddText("ToDo を開いて確認してください。")
            .BuildNotification();
        notification.Tag = "summary";
        notification.Group = Group;
        Show(notification);
    }

    /// <summary>設定画面の「テスト通知」。</summary>
    public void ShowTest()
    {
        if (!IsAvailable) return;
        var notification = new AppNotificationBuilder()
            .AddArgument(ArgAction, ToastAction.Open)
            .AddText("ToDo のテスト通知")
            .AddText("この通知が表示されていれば、タスクの通知も表示されます。")
            .BuildNotification();
        notification.Tag = "test";
        notification.Group = Group;
        Show(notification);
    }

    /// <summary>表示済みの通知を取り消す(タスクの完了・削除時)。</summary>
    public async Task RemoveAsync(Guid taskId)
    {
        if (!IsAvailable) return;
        try { await AppNotificationManager.Default.RemoveByTagAsync(taskId.ToString("N")); }
        catch (Exception ex) { AppLog.Error("ToastService.Remove", ex); }
    }

    private static void Show(AppNotification notification)
    {
        try { AppNotificationManager.Default.Show(notification); }
        catch (Exception ex) { AppLog.Error("ToastService.Show", ex); }
    }

    private static string Format(DateTime due, bool hasTime) =>
        hasTime ? due.ToString("yyyy/M/d(ddd) HH:mm", new System.Globalization.CultureInfo("ja-JP"))
                : due.ToString("yyyy/M/d(ddd)", new System.Globalization.CultureInfo("ja-JP"));
}
