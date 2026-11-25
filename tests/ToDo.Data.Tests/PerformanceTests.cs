using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;
using Xunit.Abstractions;

namespace ToDo.Data.Tests;

/// <summary>
/// タスク 10,000 件でのデータ操作の性能(仕様 6 章・V-070)。画面の描画は含まない。
/// 閾値は環境差を見込んだ緩い値(退行の検出用)。実測値はテストの出力に表示される。
/// </summary>
public sealed class PerformanceTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    private const int Count = 10_000;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    private readonly ITestOutputHelper _out;
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly Factory _factory;
    private readonly TodoService _svc;
    private Group _group = null!;
    private Section _section = null!;
    private Guid _todoStatus, _doingStatus;

    public PerformanceTests(ITestOutputHelper output)
    {
        _out = output;
        _conn.Open();
        _factory = new Factory(_conn);
        using (var db = _factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(_factory, localNow: () => new DateTime(2026, 6, 15, 12, 0, 0));
    }

    public void Dispose() => _conn.Dispose();

    /// <summary>1 グループ・1 セクションに 10,000 件(期限・フラグ・タグ・サブタスクを混ぜる)。</summary>
    private async Task SeedAsync()
    {
        _group = await _svc.CreateGroupAsync("大量データ");
        _section = _group.Sections.Single();
        var statuses = await _svc.GetStatusesAsync(_group.Id);
        _todoStatus = statuses.Single(s => s.Kind == StatusKind.NotStarted).Id;
        _doingStatus = statuses.Single(s => s.Kind == StatusKind.InProgress).Id;
        var doneStatus = statuses.Single(s => s.Kind == StatusKind.Done).Id;

        await using var db = _factory.CreateDbContext();
        var tags = Enumerable.Range(0, 20).Select(i => new Tag { Name = $"タグ{i}" }).ToList();
        db.Tags.AddRange(tags);

        var baseDate = new DateTime(2026, 6, 1);
        var now = DateTime.UtcNow;
        for (var i = 0; i < Count; i++)
        {
            var t = new TaskItem
            {
                SectionId = _section.Id,
                StatusId = i % 10 == 0 ? doneStatus : i % 3 == 0 ? _doingStatus : _todoStatus,
                Title = $"タスク {i:00000} 設計レビューと資料作成",
                Description = i % 7 == 0 ? "メモ: 見積もりを確認する" : "",
                SortOrder = i,
                KanbanOrder = i,
                Flag = i % 25 == 0,
                DueDate = i % 2 == 0 ? baseDate.AddDays(i % 60) : null,
                CreatedAt = now,
                UpdatedAt = now,
            };
            if (i % 5 == 0) t.Tags.Add(tags[i % tags.Count]);
            if (i % 4 == 0) t.Subtasks.Add(new Subtask { Title = $"サブ {i}", SortOrder = 0 });
            db.Tasks.Add(t);
        }
        await db.SaveChangesAsync();
    }

    private async Task<T> Measure<T>(string name, Func<Task<T>> action)
    {
        var sw = Stopwatch.StartNew();
        var result = await action();
        sw.Stop();
        _out.WriteLine($"{name}: {sw.ElapsedMilliseconds} ms");
        Assert.True(sw.Elapsed < Limit, $"{name} が {sw.ElapsedMilliseconds} ms かかった(上限 {Limit.TotalMilliseconds} ms)");
        return result;
    }

    [Fact]
    public async Task ListOperations_With10000Tasks_AreFast()
    {
        var seed = Stopwatch.StartNew();
        await SeedAsync();
        _out.WriteLine($"データ投入({Count} 件): {seed.ElapsedMilliseconds} ms");

        var section = await Measure("セクションの一覧(10,000 件)", () => _svc.QueryTasksAsync(new TaskFilter { SectionId = _section.Id }));
        Assert.Equal(Count, section.Count);

        var hideDone = await Measure("一覧(完了を隠す)", () => _svc.QueryTasksAsync(new TaskFilter { SectionId = _section.Id, HideDone = true }));
        Assert.Equal(Count - Count / 10, hideDone.Count);

        await Measure("スマートビュー: すべて", () => _svc.QueryTasksAsync(new TaskFilter { View = SmartView.All }));
        await Measure("スマートビュー: 今日", () => _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Today }));
        var overdue = await Measure("スマートビュー: 期限切れ", () => _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Overdue }));
        Assert.NotEmpty(overdue);
        var flagged = await Measure("スマートビュー: フラグ付き", () => _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Flagged }));
        Assert.NotEmpty(flagged);

        foreach (var view in new[] { SmartView.Today, SmartView.Overdue, SmartView.Flagged, SmartView.All })
            await Measure($"件数: {view}", () => _svc.CountAsync(view));
    }

    [Fact]
    public async Task Heatmap_Aggregation_With10000Tasks_And12Months_IsFast()
    {
        await SeedAsync();
        // 完了日時を、直近 12 か月に散らす(完了のタスクの一部)
        await using (var db = _factory.CreateDbContext())
        {
            var today = new DateTime(2026, 6, 15, 12, 0, 0);
            var done = db.Tasks.Where(t => t.Status!.Kind == StatusKind.Done).ToList();
            for (var i = 0; i < done.Count; i++) done[i].CompletedAt = today.AddDays(-(i % 360)).ToUniversalTime();
            // 今日のタスクの設定日も散らす
            var marked = db.Tasks.Where(t => t.DueDate == null).Take(2000).ToList();
            for (var i = 0; i < marked.Count; i++) marked[i].TodayOn = today.Date.AddDays(-(i % 360));
            await db.SaveChangesAsync();
        }
        var to = new DateTime(2026, 6, 15);
        var from = to.AddMonths(-12);

        var completed = await Measure("ヒートマップ: 完了数(12 か月)", () => _svc.GetCompletedCountsAsync(from, to));
        Assert.NotEmpty(completed);
        var planned = await Measure("ヒートマップ: 予定作業数(12 か月 + 先 4 週間)", () => _svc.GetPlannedCountsAsync(from, to.AddDays(28)));
        Assert.NotEmpty(planned);
        await Measure("今日の消化状況(進捗)", () => _svc.GetTodayProgressAsync());
        await Measure("直近 7 日の完了数", () => _svc.GetDailyCompletedAsync());
    }

    /// <summary>
    /// v0.18.2: 開始日(D-033)を持つタスクが多くても「今日」は速く、結果は Core の規則(<see cref="TodayRules.IsInToday"/>)と一致する。
    /// 時計は 2026-06-15 12:00(ローカル)。期限・今日のタスク・開始日(過去・今日・未来)を散らす。
    /// </summary>
    [Fact]
    public async Task TodayView_With10000Tasks_AndStartDates_IsFast_AndMatchesTheRules()
    {
        await SeedAsync();
        var today = new DateTime(2026, 6, 15);
        await using (var db = _factory.CreateDbContext())
        {
            var all = db.Tasks.ToList();
            for (var i = 0; i < all.Count; i++)
            {
                var t = all[i];
                if (i % 3 == 0) t.DueDate = today.AddHours(i % 2 == 0 ? 9 : 0);               // 期限が今日(時刻つき・日付のみ)
                if (i % 4 == 1) t.TodayOn = today.AddDays(-(i % 5));                            // 今日のタスク(持ち越しを含む)
                // 開始日: 期限がある・期限が無い、過去・今日・未来を散らす(期限がある場合は開始日 ≦ 期限を守る)
                if (i % 5 != 0)
                {
                    var offset = (i % 7) - 3;                                                  // -3〜+3 日
                    var start = today.AddDays(offset);
                    if (t.DueDate is { } due && start > due.Date) start = due.Date;
                    t.StartDate = start;
                }
            }
            await db.SaveChangesAsync();
        }

        var localNow = new DateTime(2026, 6, 15, 12, 0, 0);
        List<TaskItem> everything;
        await using (var db = _factory.CreateDbContext())
            everything = db.Tasks.AsNoTracking().Include(t => t.Status).ToList();
        var expected = everything.Count(t => TodayRules.IsInToday(
            t.DueDate, t.TodayOn, t.Status!.Kind == StatusKind.Done,
            t.CompletedAt is { } c ? c.ToLocalTime() : null, localNow, t.StartDate));
        var notStarted = everything.Count(t => t.StartDate is { } s && s.Date > today);
        Assert.True(notStarted > 1000, "未来の開始日のタスクが十分にある前提");

        var today10k = await Measure("スマートビュー: 今日(開始日あり)", () => _svc.QueryTasksAsync(new TaskFilter { View = SmartView.Today }));
        Assert.Equal(expected, today10k.Count);
        Assert.All(today10k, t => Assert.True(TodayRules.IsStarted(t.StartDate, localNow)));
        var count = await Measure("件数: 今日(開始日あり)", () => _svc.CountAsync(SmartView.Today));
        Assert.Equal(today10k.Count(t => t.Status!.Kind != StatusKind.Done), count);
        var progress = await Measure("今日の消化状況(開始日あり)", () => _svc.GetTodayProgressAsync());
        Assert.Equal(expected, progress.Total);
    }

    [Fact]
    public async Task SearchAndFilters_With10000Tasks_AreFast()
    {
        await SeedAsync();
        var tags = await _svc.GetTagsAsync();

        var hit = await Measure("キーワード検索(タイトル)", () => _svc.QueryTasksAsync(new TaskFilter { Keyword = "00123" }));
        Assert.Single(hit);

        var desc = await Measure("キーワード検索(説明・多数ヒット)", () => _svc.QueryTasksAsync(new TaskFilter { Keyword = "見積もり" }));
        Assert.NotEmpty(desc);

        await Measure("キーワード検索(2 語 AND)", () => _svc.QueryTasksAsync(new TaskFilter { Keyword = "設計 資料" }));
        await Measure("キーワード検索(ヒットなし)", () => _svc.QueryTasksAsync(new TaskFilter { Keyword = "存在しない語" }));

        await Measure("タグ絞り込み(いずれか)", () => _svc.QueryTasksAsync(
            new TaskFilter { TagIds = tags.Take(3).Select(t => t.Id).ToList(), TagMode = TagMatchMode.Any }));
        await Measure("タグ絞り込み(すべて一致)", () => _svc.QueryTasksAsync(
            new TaskFilter { TagIds = tags.Take(2).Select(t => t.Id).ToList(), TagMode = TagMatchMode.All }));
    }

    [Fact]
    public async Task Kanban_And_SingleTaskOperations_With10000Tasks_AreFast()
    {
        await SeedAsync();

        var board = await Measure("かんばんの取得(グループ全体)", () => _svc.QueryTasksAsync(
            new TaskFilter { GroupId = _group.Id, OrderForKanban = true }));
        Assert.Equal(Count, board.Count);

        var created = await Measure("タスクの追加(10,000 件の中へ)", () => _svc.CreateTaskAsync(_section.Id, "新しいタスク"));
        await Measure("完了にする", () => Task.Run(async () => { await _svc.CompleteTaskAsync(created.Id); return 0; }));
        await Measure("ステータス変更", () => Task.Run(async () => { await _svc.SetTaskStatusAsync(created.Id, _doingStatus); return 0; }));

        var inColumn = board.First(t => t.StatusId == _todoStatus);
        await Measure("かんばんで別の列の末尾へ移動", () => Task.Run(async () =>
        {
            await _svc.MoveTaskInKanbanAsync(inColumn.Id, _doingStatus, null);
            return 0;
        }));
        await Measure("かんばんで列の先頭付近へ挿入", () => Task.Run(async () =>
        {
            var first = board.First(t => t.StatusId == _doingStatus && t.Id != inColumn.Id);
            await _svc.MoveTaskInKanbanAsync(inColumn.Id, _doingStatus, first.Id);
            return 0;
        }));

        await Measure("タスクの取得(詳細)", () => _svc.GetTaskAsync(created.Id));
        await Measure("手動の並べ替え保存(10,000 件)", () => Task.Run(async () =>
        {
            var ids = (await _svc.QueryTasksAsync(new TaskFilter { SectionId = _section.Id })).Select(t => t.Id).Reverse().ToList();
            await _svc.ReorderTasksAsync(_section.Id, ids);
            return 0;
        }));
    }

    [Fact]
    public async Task RecurringCompletion_With10000Tasks_IsFast()
    {
        await SeedAsync();
        var t = await _svc.CreateTaskAsync(_section.Id, "繰り返し");
        await _svc.SetDueAsync(t.Id, new DateTime(2026, 6, 15), false);
        await _svc.SetRecurrenceAsync(t.Id, new Recurrence { Pattern = RecurrencePattern.Daily });

        await Measure("繰り返しタスクの完了(次回生成)", () => Task.Run(async () => { await _svc.CompleteTaskAsync(t.Id); return 0; }));
    }

    [Fact]
    public async Task Notifications_With10000Tasks_AreFast()
    {
        await SeedAsync();
        var tasks = await _svc.QueryTasksAsync(new TaskFilter { SectionId = _section.Id });
        // 通知日時を 1,000 件に設定(半分は期限切れ)
        await using (var db = _factory.CreateDbContext())
        {
            var ids = tasks.Take(1000).Select(t => t.Id).ToList();
            var now = DateTime.UtcNow;
            var targets = await db.Tasks.Where(t => ids.Contains(t.Id)).ToListAsync();
            for (var i = 0; i < targets.Count; i++) targets[i].NotifyAt = now.AddHours(i % 2 == 0 ? -1 : 1);
            await db.SaveChangesAsync();
        }

        await Measure("未通知の取得", () => _svc.GetPendingNotificationsAsync(DateTime.UtcNow));
        await Measure("次の通知時刻", () => _svc.GetNextNotifyAtAsync());
    }
}
