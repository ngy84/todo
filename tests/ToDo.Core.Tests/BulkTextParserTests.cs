using ToDo.Core;

namespace ToDo.Core.Tests;

public class BulkTextParserTests
{
    private static string[] Titles(BulkTextResult r) => r.Tasks.Select(t => t.Title).ToArray();

    [Fact]
    public void OneLine_OneTask() =>
        Assert.Equal(new[] { "A", "B", "C" }, Titles(BulkTextParser.Parse("A\nB\nC")));

    [Fact]
    public void Null_AndEmpty_AndBlank_GiveNothing()
    {
        Assert.Empty(BulkTextParser.Parse(null).Tasks);
        Assert.Empty(BulkTextParser.Parse("").Tasks);
        Assert.Empty(BulkTextParser.Parse("  \n\t\n　\n").Tasks);
    }

    [Fact]
    public void BlankLines_AndSurroundingSpaces_AreRemoved() =>
        Assert.Equal(new[] { "A", "B" }, Titles(BulkTextParser.Parse("\n  A  \n\n\nB\t\n")));

    [Fact]
    public void AllLineBreakStyles_AreAccepted() =>
        Assert.Equal(new[] { "A", "B", "C" }, Titles(BulkTextParser.Parse("A\r\nB\rC")));

    [Theory]
    [InlineData("- 買い物", "買い物")]
    [InlineData("* 買い物", "買い物")]
    [InlineData("• 買い物", "買い物")]
    [InlineData("・買い物", "買い物")]   // 日本語の「・」「•」は空白なしでも記号
    [InlineData("•買い物", "買い物")]
    public void BulletMarkers_AreRemoved(string line, string expected) =>
        Assert.Equal(expected, Titles(BulkTextParser.Parse(line))[0]);

    [Theory]
    [InlineData("- [ ] 買い物")]
    [InlineData("- [x] 買い物")]
    [InlineData("* [X] 買い物")]
    public void CheckboxBullets_AreRemoved(string line) =>
        Assert.Equal("買い物", Titles(BulkTextParser.Parse(line))[0]);

    [Fact]
    public void MarkerWithoutSpace_IsKept()
    {
        Assert.Equal("-5度", Titles(BulkTextParser.Parse("-5度"))[0]);
        Assert.Equal("*注意", Titles(BulkTextParser.Parse("*注意"))[0]);
    }

    [Fact]
    public void MarkerOnly_LineIsDropped() =>
        Assert.Empty(BulkTextParser.Parse("- \n* ").Tasks);

    [Fact]
    public void IndentedLines_BecomeSubtasks_OfThePreviousTopLevelLine()
    {
        var r = BulkTextParser.Parse("親1\n  子1\n\t子2\n親2\n    子3");
        Assert.Equal(new[] { "親1", "親2" }, Titles(r));
        Assert.Equal(new[] { "子1", "子2" }, r.Tasks[0].Subtasks);
        Assert.Equal(new[] { "子3" }, r.Tasks[1].Subtasks);
        Assert.Equal(3, r.SubtaskCount);
    }

    [Fact]
    public void DeeperIndent_IsStillOneLevelOfSubtasks()
    {
        var r = BulkTextParser.Parse("親\n  子\n      孫");
        Assert.Single(r.Tasks);
        Assert.Equal(new[] { "子", "孫" }, r.Tasks[0].Subtasks);
    }

    [Fact]
    public void FirstLineIndented_IsATopLevelTask()
    {
        var r = BulkTextParser.Parse("  先頭\n次");
        Assert.Equal(new[] { "先頭", "次" }, Titles(r));
        Assert.Equal(0, r.SubtaskCount);
    }

    [Fact]
    public void IndentedBullets_AreSubtasksWithoutMarker()
    {
        var r = BulkTextParser.Parse("- 親\n  - 子A\n  - [ ] 子B");
        Assert.Equal(new[] { "親" }, Titles(r));
        Assert.Equal(new[] { "子A", "子B" }, r.Tasks[0].Subtasks);
    }

    [Fact]
    public void FullWidthIndent_CountsAsIndent()
    {
        var r = BulkTextParser.Parse("親\n　子");
        Assert.Equal(new[] { "子" }, r.Tasks[0].Subtasks);
    }

    [Fact]
    public void ExactlyMax_IsNotTruncated()
    {
        var text = string.Join("\n", Enumerable.Range(1, BulkTextParser.MaxTasks).Select(i => "T" + i));
        var r = BulkTextParser.Parse(text);
        Assert.Equal(BulkTextParser.MaxTasks, r.Tasks.Count);
        Assert.False(r.Truncated);
    }

    [Fact]
    public void OverMax_IsTruncated_AndOmittedIsCounted()
    {
        var text = string.Join("\n", Enumerable.Range(1, BulkTextParser.MaxTasks + 7).Select(i => "T" + i));
        var r = BulkTextParser.Parse(text);
        Assert.Equal(BulkTextParser.MaxTasks, r.Tasks.Count);
        Assert.True(r.Truncated);
        Assert.Equal(7, r.OmittedCount);
        Assert.Equal("T" + BulkTextParser.MaxTasks, r.Tasks[^1].Title);
    }

    [Fact]
    public void SubtasksOfOmittedTasks_AreDiscarded_NotAttachedToTheLastKeptTask()
    {
        var lines = Enumerable.Range(1, BulkTextParser.MaxTasks).Select(i => "T" + i).ToList();
        lines.Add("溢れた親");
        lines.Add("  溢れた子");
        var r = BulkTextParser.Parse(string.Join("\n", lines));
        Assert.Equal(1, r.OmittedCount);
        Assert.Empty(r.Tasks[^1].Subtasks);
        Assert.Equal(0, r.SubtaskCount);
    }

    [Fact]
    public void Titles_KeepInnerSpacesAndSymbols() =>
        Assert.Equal("A  B - C", Titles(BulkTextParser.Parse("A  B - C"))[0]);
}
