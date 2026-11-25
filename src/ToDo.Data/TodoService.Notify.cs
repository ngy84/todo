using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data;

/// <summary>通知対象のタスク(トースト表示に必要な情報)。</summary>
public record DueNotification(
    Guid TaskId, string Title, string Location, DateTime? DueDate, bool DueHasTime, DateTime NotifyAtUtc);

// v0.5.0: 通知・設定
public partial class TodoService
{
    // ───────── 通知日時 ─────────

    /// <summary>通知日時(UTC)を設定する(null で解除)。通知済みの印はクリアされ、再び通知対象になる。</summary>
    public async Task SetNotifyAtAsync(Guid taskId, DateTime? notifyAtUtc)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var t = await db.Tasks.FindAsync(taskId) ?? throw NotFound("タスク");
        t.NotifyAt = notifyAtUtc is { } v ? DateTime.SpecifyKind(NotifyRules.Truncate(v), DateTimeKind.Utc) : null;
        t.NotifiedAt = null;
        t.UpdatedAt = _now();
        await db.SaveChangesAsync();
    }

    /// <summary>スヌーズ: 指定時刻(UTC)へ通知日時を移し、再び通知対象にする。</summary>
    public Task SnoozeAsync(Guid taskId, DateTime untilUtc) => SetNotifyAtAsync(taskId, untilUtc);

    // 未完了(完了種別でない)で、通知日時が設定され、まだ通知していないタスク
    private static IQueryable<TaskItem> Notifiable(TodoDbContext db) =>
        db.Tasks.Where(t => t.NotifyAt != null && t.NotifiedAt == null && t.Status!.Kind != StatusKind.Done);

    /// <summary>通知日時が <paramref name="utcNow"/> 以前で、まだ通知していないタスク(通知日時の古い順)。</summary>
    public async Task<List<DueNotification>> GetPendingNotificationsAsync(DateTime utcNow)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var tasks = await Notifiable(db).AsNoTracking()
            .Where(t => t.NotifyAt <= utcNow)
            .Include(t => t.Section!).ThenInclude(s => s.Group)
            .OrderBy(t => t.NotifyAt)
            .ToListAsync();
        return tasks.Select(t => new DueNotification(
            t.Id, t.Title, $"{t.Section!.Group!.Name} / {t.Section.Name}", t.DueDate, t.DueHasTime, t.NotifyAt!.Value)).ToList();
    }

    /// <summary>未通知のタスクのうち最も早い通知日時(UTC)。無ければ null。</summary>
    public async Task<DateTime?> GetNextNotifyAtAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        return await Notifiable(db).AsNoTracking().OrderBy(t => t.NotifyAt).Select(t => t.NotifyAt).FirstOrDefaultAsync();
    }

    /// <summary>通知済みにする。</summary>
    public async Task MarkNotifiedAsync(IEnumerable<Guid> taskIds, DateTime utcNow)
    {
        var ids = taskIds.ToList();
        if (ids.Count == 0) return;
        await using var db = await _factory.CreateDbContextAsync();
        var tasks = await db.Tasks.Where(t => ids.Contains(t.Id)).ToListAsync();
        foreach (var t in tasks) t.NotifiedAt = DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        await db.SaveChangesAsync();
    }

    // ───────── 設定 ─────────

    public async Task<string> GetSettingAsync(string key, string defaultValue = "")
    {
        await using var db = await _factory.CreateDbContextAsync();
        var s = await db.Settings.AsNoTracking().FirstOrDefaultAsync(x => x.Key == key);
        return s?.Value ?? defaultValue;
    }

    public async Task SetSettingAsync(string key, string value)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var s = await db.Settings.FindAsync(key);
        if (s == null) db.Settings.Add(new AppSetting { Key = key, Value = value });
        else s.Value = value;
        await db.SaveChangesAsync();
    }

    public async Task<bool> GetBoolSettingAsync(string key, bool defaultValue) =>
        (await GetSettingAsync(key, defaultValue ? "1" : "0")) == "1";

    public Task SetBoolSettingAsync(string key, bool value) => SetSettingAsync(key, value ? "1" : "0");
}

/// <summary>設定のキー。</summary>
public static class SettingKeys
{
    /// <summary>常駐する(Windows 起動時に自動起動し、ウィンドウを閉じてもタスクトレイに残る)。既定は有効(D-005)。</summary>
    public const string Resident = "resident";

    /// <summary>起動時に開く画面(last / today / all)。既定は last(D-022)。</summary>
    public const string StartupView = "startup_view";

    /// <summary>最後に開いていた画面("view:Today" / "node:<GUID>")。</summary>
    public const string LastView = "last_view";

    /// <summary>旧: グループ選択時の一覧の表示形式(grouped / flat。v0.7.6〜v0.7.8)。<see cref="GroupBySection"/> へ移行済み(読み取りのみ)。</summary>
    public const string GroupListMode = "group_list_mode";

    /// <summary>「セクション別」(一覧は見出し、かんばんはレーン)の ON/OFF(1/0)。一覧とかんばんで共有。既定は ON(D-023)。</summary>
    public const string GroupBySection = "group_by_section";

    /// <summary>ショートカットのカスタマイズ(既定と異なるものだけの JSON。空なら既定)。D-022。</summary>
    public const string Shortcuts = "shortcuts";

    /// <summary>左ナビをレール(アイコンのみ)に折りたたんでいるか。既定は展開(D-022)。</summary>
    public const string NavCollapsed = "nav_collapsed";

    /// <summary>詳細ペインを開いているか。既定は開く(D-022)。</summary>
    public const string DetailOpen = "detail_open";

    /// <summary>テーマのモード(system / light / dark)。既定は system(D-028)。</summary>
    public const string ThemeMode = "theme_mode";

    /// <summary>配色のプリセット(white / warm / cool / mint / lavender / slate)。既定は white(D-028)。</summary>
    public const string ThemePreset = "theme_preset";

    /// <summary>週の開始曜日(0〜6 = 日〜土)。既定は 0(日曜)。ヒートマップ・日付ピッカー・繰り返しの曜日の並びに使う(D-031)。</summary>
    public const string WeekStart = "week_start";

    /// <summary>ヒートマップの表示期間(月。1 / 2 / 3 / 6 / 12)。既定は 3(D-031)。</summary>
    public const string HeatmapMonths = "heatmap_months";

    /// <summary>画面の密度(standard / compact)。既定は standard。反映は次回の起動から(D-034)。</summary>
    public const string UiDensity = "ui_density";
}
