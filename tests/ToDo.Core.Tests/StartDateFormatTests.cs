using ToDo.Core;

namespace ToDo.Core.Tests;

/// <summary>開始日の CSV の列と Markdown の書式(M14 G1。D-033)。</summary>
public class StartDateFormatTests
{
    private static CsvTask Task(string title, DateTime? start, DateTime? due, bool dueHasTime = false) =>
        new(title, "S", "未着手", due, dueHasTime, null, Array.Empty<string>(), false, false, "", Array.Empty<string>(), start);

    // ───────── CSV ─────────

    [Fact] public void Header_HasStartColumn_BeforeDue()
    {
        var h = TaskCsv.Header.ToList();
        Assert.Contains("開始日", h);
        Assert.True(h.IndexOf("開始日") < h.IndexOf("期限"));
    }

    [Fact] public void Write_ThenParse_RoundTripsStartAndDue()
    {
        var csv = TaskCsv.Write(new[]
        {
            Task("A", new DateTime(2026, 12, 1), new DateTime(2026, 12, 10, 17, 0, 0), dueHasTime: true),
            Task("B", new DateTime(2026, 12, 3), null),
            Task("C", null, new DateTime(2026, 12, 5)),
        });
        var p = TaskCsv.Parse(csv);
        Assert.Empty(p.Errors);
        var rows = p.Rows.Select(r => r.Task).ToList();
        Assert.Equal(new DateTime(2026, 12, 1), rows[0].Start);
        Assert.Equal(new DateTime(2026, 12, 10, 17, 0, 0), rows[0].Due);
        Assert.Equal(new DateTime(2026, 12, 3), rows[1].Start);
        Assert.Null(rows[1].Due);
        Assert.Null(rows[2].Start);
    }

    [Fact] public void OldCsvWithoutStartColumn_StillImports()
    {
        var p = TaskCsv.Parse("タイトル,期限\nA,2026-12-01\n");
        Assert.Empty(p.Errors);
        Assert.Null(p.Rows[0].Task.Start);
        Assert.Equal(new DateTime(2026, 12, 1), p.Rows[0].Task.Due);
    }

    [Theory]
    [InlineData("開始日")]
    [InlineData("Start")]
    [InlineData("開始")]
    public void StartColumn_Aliases(string name)
    {
        var p = TaskCsv.Parse($"タイトル,{name}\nA,2026/12/3\n");
        Assert.Equal(new DateTime(2026, 12, 3), p.Rows[0].Task.Start);
    }

    [Fact] public void StartWithTime_UsesTheDateOnly()
    {
        var p = TaskCsv.Parse("タイトル,開始日\nA,2026-12-03 10:30\n");
        Assert.Equal(new DateTime(2026, 12, 3), p.Rows[0].Task.Start);
    }

    [Fact] public void UnreadableStart_IsAnErrorRow_OthersStillImport()
    {
        var p = TaskCsv.Parse("タイトル,開始日\nA,あした\nB,2026-12-03\n");
        Assert.Single(p.Errors);
        Assert.Contains("開始日", p.Errors[0].Message);
        Assert.Single(p.Rows);
    }

    [Fact] public void StartAfterDue_IsAnErrorRow()
    {
        var p = TaskCsv.Parse("タイトル,開始日,期限\nA,2026-12-10,2026-12-01\nB,2026-12-01,2026-12-01\n");
        Assert.Single(p.Errors);
        Assert.Contains("後", p.Errors[0].Message);
        Assert.Equal("B", p.Rows.Single().Task.Title);      // 同じ日は可
    }

    [Fact] public void Template_ParsesAndHasAStart()
    {
        var p = TaskCsv.Parse(TaskCsv.Template());
        Assert.Empty(p.Errors);
        Assert.NotNull(p.Rows[0].Task.Start);
        Assert.Null(p.Rows[1].Task.Start);
    }

    // ───────── Markdown ─────────

    private static string Md(MdTask t) => MarkdownExporter.Write(new MdGroup("G", true, new[] { new MdSection("S", new[] { t }) }));

    private static MdTask MdTaskOf(DateTime? start, DateTime? due, bool hasTime = false) =>
        new("T", false, due, hasTime, Array.Empty<string>(), "", Array.Empty<MdSubtask>(), Array.Empty<string>(), false, false, start);

    [Fact] public void Markdown_StartAndDue_ShowsRange() =>
        Assert.Contains("- [ ] T 📅 2026-12-01 〜 2026-12-10\n", Md(MdTaskOf(new DateTime(2026, 12, 1), new DateTime(2026, 12, 10))));

    [Fact] public void Markdown_StartAndDueWithTime_ShowsTimeOnTheDueOnly() =>
        Assert.Contains("📅 2026-12-01 〜 2026-12-10 17:00", Md(MdTaskOf(new DateTime(2026, 12, 1), new DateTime(2026, 12, 10, 17, 0, 0), true)));

    [Fact] public void Markdown_StartOnly_ShowsOpenRange() =>
        Assert.Contains("- [ ] T 📅 2026-12-01 〜\n", Md(MdTaskOf(new DateTime(2026, 12, 1), null)));

    [Fact] public void Markdown_DueOnly_IsUnchanged() =>
        Assert.Contains("- [ ] T 📅 2026-12-10\n", Md(MdTaskOf(null, new DateTime(2026, 12, 10))));

    [Fact] public void Markdown_WithoutDueAndTags_OmitsTheStartToo()
    {
        var md = MarkdownExporter.Write(new MdGroup("G", true, new[] { new MdSection("S", new[] { MdTaskOf(new DateTime(2026, 12, 1), new DateTime(2026, 12, 10)) }) }),
            new MarkdownOptions(IncludeDueAndTags: false));
        Assert.DoesNotContain("📅", md);
    }
}
