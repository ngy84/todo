using ToDo.Core;

namespace ToDo.Core.Tests;

public class MarkdownExporterTests
{
    private static MdTask Task(string title, bool done = false, DateTime? due = null, bool hasTime = false,
        string[]? tags = null, string memo = "", MdSubtask[]? subs = null, string[]? files = null, bool flag = false, bool today = false) =>
        new(title, done, due, hasTime, tags ?? Array.Empty<string>(), memo, subs ?? Array.Empty<MdSubtask>(), files ?? Array.Empty<string>(), flag, today);

    private static MdGroup Group(params MdSection[] sections) => new("仕事", false, sections);
    private static MdSection Section(string name, params MdTask[] tasks) => new(name, tasks);

    [Fact]
    public void Headings_AndChecklist()
    {
        var md = MarkdownExporter.Write(Group(Section("設計", Task("A"), Task("B", done: true)), Section("実装", Task("C"))));
        Assert.Equal("# 仕事\n\n## 設計\n\n- [ ] A\n- [x] B\n\n## 実装\n\n- [ ] C\n", md);
    }

    [Fact]
    public void Due_WithAndWithoutTime_AndTags()
    {
        var md = MarkdownExporter.Write(Group(Section("S",
            Task("A", due: new DateTime(2026, 12, 1), tags: new[] { "重要", "my tag" }),
            Task("B", due: new DateTime(2026, 12, 1, 17, 5, 0), hasTime: true))));
        Assert.Contains("- [ ] A 📅 2026-12-01 #重要 #my-tag\n", md);
        Assert.Contains("- [ ] B 📅 2026-12-01 17:05\n", md);
    }

    [Fact]
    public void IncludeDueAndTags_False_OmitsThem()
    {
        var md = MarkdownExporter.Write(Group(Section("S", Task("A", due: new DateTime(2026, 12, 1), tags: new[] { "x" }))),
            new MarkdownOptions(IncludeDueAndTags: false));
        Assert.Contains("- [ ] A\n", md);
        Assert.DoesNotContain("📅", md);
        Assert.DoesNotContain("#x", md);
    }

    [Fact]
    public void Subtasks_AreNestedChecklists()
    {
        var md = MarkdownExporter.Write(Group(Section("S", Task("親", subs: new[] { new MdSubtask("子1", false), new MdSubtask("子2", true) }))));
        Assert.Contains("- [ ] 親\n  - [ ] 子1\n  - [x] 子2\n", md);
    }

    [Fact]
    public void Memo_IsAnIndentedQuote_WithBlankLinesKept()
    {
        var md = MarkdownExporter.Write(Group(Section("S", Task("A", memo: "1 行目\r\n\r\n3 行目\n"))));
        Assert.Contains("- [ ] A\n  > 1 行目\n  >\n  > 3 行目\n", md);
    }

    [Fact]
    public void IncludeMemo_False_OmitsTheMemo()
    {
        var md = MarkdownExporter.Write(Group(Section("S", Task("A", memo: "秘密"))), new MarkdownOptions(IncludeMemo: false));
        Assert.DoesNotContain("秘密", md);
    }

    [Fact]
    public void Attachments_AreListedByNameOnly()
    {
        var md = MarkdownExporter.Write(Group(Section("S", Task("A", files: new[] { "仕様書.pdf", "図.png" }))));
        Assert.Contains("  - 📎 仕様書.pdf\n  - 📎 図.png\n", md);
    }

    [Fact]
    public void FlagAndToday_AreMarked()
    {
        var md = MarkdownExporter.Write(Group(Section("S", Task("A", flag: true, today: true), Task("B", today: true))));
        Assert.Contains("- [ ] ⚑ ☀ A\n", md);
        Assert.Contains("- [ ] ☀ B\n", md);
    }

    [Fact]
    public void IncludeDone_False_DropsDoneTasks_ButKeepsTheirSectionHeading()
    {
        var md = MarkdownExporter.Write(Group(Section("S", Task("済", done: true), Task("未"))), new MarkdownOptions(IncludeDone: false));
        Assert.DoesNotContain("済", md);
        Assert.Contains("- [ ] 未\n", md);
        Assert.Contains("## S", md);
    }

    [Fact]
    public void Inbox_HasNoSectionHeading()
    {
        var md = MarkdownExporter.Write(new MdGroup("未分類", true, new[] { Section("未分類", Task("突発", today: true)) }));
        Assert.Equal("# 未分類\n\n- [ ] ☀ 突発\n", md);
    }

    [Fact]
    public void EmptySection_KeepsItsHeading() =>
        Assert.Equal("# 仕事\n\n## 空\n", MarkdownExporter.Write(Group(Section("空"))));

    [Theory]
    [InlineData("a*b*c", "a\\*b\\*c")]
    [InlineData("snake_case", "snake\\_case")]
    [InlineData("[link](x)", "\\[link\\](x)")]
    [InlineData("<b>", "\\<b\\>")]
    [InlineData("back\\slash", "back\\\\slash")]
    [InlineData("`code`", "\\`code\\`")]
    [InlineData("~~del~~", "\\~\\~del\\~\\~")]
    public void SpecialCharacters_AreEscaped(string input, string expected) =>
        Assert.Equal(expected, MarkdownExporter.Inline(input));

    [Fact]
    public void Title_NewlinesBecomeSpaces_AndLeadingHashIsHarmlessInsideTheItem()
    {
        var md = MarkdownExporter.Write(Group(Section("S", Task("# 見出し風\nの題名"))));
        Assert.Contains("- [ ] # 見出し風 の題名\n", md);
    }

    [Fact]
    public void Output_EndsWithExactlyOneNewline()
    {
        var md = MarkdownExporter.Write(Group(Section("S", Task("A"))));
        Assert.EndsWith("A\n", md);
        Assert.False(md.EndsWith("\n\n"));
    }

    [Fact]
    public void LargeGroup_IsFast()
    {
        var tasks = Enumerable.Range(1, 5000).Select(i => Task("T" + i, memo: "m\nm", subs: new[] { new MdSubtask("s", false) })).ToArray();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var md = MarkdownExporter.Write(Group(Section("S", tasks)));
        Assert.True(sw.ElapsedMilliseconds < 2000);
        Assert.Contains("T5000", md);
    }
}
