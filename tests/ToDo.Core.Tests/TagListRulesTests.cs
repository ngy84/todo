using ToDo.Core;

namespace ToDo.Core.Tests;

public class TagListRulesTests
{
    private static readonly IReadOnlySet<Guid> NoSelection = new HashSet<Guid>();

    private static List<TagListEntry> Tags(int n) =>
        Enumerable.Range(1, n).Select(i => new TagListEntry(Guid.NewGuid(), $"tag{i:00}", n - i)).ToList();   // tag01 が最多

    [Fact]
    public void FewTags_AreAllShown_OrderedByCountThenName()
    {
        var a = new TagListEntry(Guid.NewGuid(), "b", 1);
        var b = new TagListEntry(Guid.NewGuid(), "a", 1);
        var c = new TagListEntry(Guid.NewGuid(), "z", 5);
        var r = TagListRules.Select(new[] { a, b, c }, NoSelection, null, showAll: false);
        Assert.Equal(new[] { "z", "a", "b" }, r.Items.Select(t => t.Name));
        Assert.Equal(0, r.HiddenCount);
    }

    [Fact]
    public void ManyTags_ShowOnlyTheTopOnes_AndCountTheHidden()
    {
        var r = TagListRules.Select(Tags(20), NoSelection, null, showAll: false);
        Assert.Equal(TagListRules.DefaultTopCount, r.Items.Count);
        Assert.Equal(12, r.HiddenCount);
        Assert.Equal("tag01", r.Items[0].Name);
        Assert.Equal("tag08", r.Items[^1].Name);
    }

    [Fact]
    public void ShowAll_ReturnsEverything()
    {
        var r = TagListRules.Select(Tags(20), NoSelection, null, showAll: true);
        Assert.Equal(20, r.Items.Count);
        Assert.Equal(0, r.HiddenCount);
    }

    [Fact]
    public void SelectedTags_AreNeverHidden()
    {
        var tags = Tags(20);
        var low = tags[^1];   // 最も少ない
        var r = TagListRules.Select(tags, new HashSet<Guid> { low.Id }, null, showAll: false);
        Assert.Equal(TagListRules.DefaultTopCount + 1, r.Items.Count);
        Assert.Contains(r.Items, t => t.Id == low.Id);
        Assert.Equal(11, r.HiddenCount);
    }

    [Fact]
    public void Search_MatchesAnywhereInTheName_IgnoringCase_AndShowsAllHits()
    {
        var tags = Tags(30);
        tags.Add(new TagListEntry(Guid.NewGuid(), "Project-X", 0));
        tags.Add(new TagListEntry(Guid.NewGuid(), "my project", 0));
        var r = TagListRules.Select(tags, NoSelection, "  PROJECT ", showAll: false);
        Assert.Equal(2, r.Items.Count);
        Assert.Equal(0, r.HiddenCount);
    }

    [Fact]
    public void Search_WithNoHits_IsEmpty() =>
        Assert.Empty(TagListRules.Select(Tags(5), NoSelection, "zzz", showAll: false).Items);

    [Fact]
    public void WhitespaceSearch_IsTreatedAsNoSearch() =>
        Assert.Equal(TagListRules.DefaultTopCount, TagListRules.Select(Tags(20), NoSelection, "   ", showAll: false).Items.Count);

    [Fact]
    public void Empty_IsEmpty()
    {
        var r = TagListRules.Select(Array.Empty<TagListEntry>(), NoSelection, null, showAll: false);
        Assert.Empty(r.Items);
        Assert.Equal(0, r.HiddenCount);
    }

    [Fact]
    public void ExactlyTopCount_HidesNothing() =>
        Assert.Equal(0, TagListRules.Select(Tags(TagListRules.DefaultTopCount), NoSelection, null, showAll: false).HiddenCount);

    [Fact]
    public void HundredTags_Work()
    {
        var r = TagListRules.Select(Tags(100), NoSelection, null, showAll: false);
        Assert.Equal(TagListRules.DefaultTopCount, r.Items.Count);
        Assert.Equal(92, r.HiddenCount);
    }
}
