using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Core.Tests;

public class StatusRulesTests
{
    private static Status S(string name, StatusKind kind, int order) =>
        new() { Name = name, Kind = kind, SortOrder = order };

    [Fact]
    public void Defaults_HaveNotStartedInProgressDone()
    {
        Assert.Equal(new[] { StatusKind.NotStarted, StatusKind.InProgress, StatusKind.Done },
            StatusRules.Defaults.Select(d => d.Kind));
    }

    [Fact]
    public void IsValidSet_RequiresNotStartedAndDone()
    {
        Assert.True(StatusRules.IsValidSet(new[] { S("a", StatusKind.NotStarted, 0), S("b", StatusKind.Done, 1) }));
        Assert.False(StatusRules.IsValidSet(new[] { S("a", StatusKind.NotStarted, 0), S("b", StatusKind.InProgress, 1) }));
        Assert.False(StatusRules.IsValidSet(new[] { S("b", StatusKind.InProgress, 0), S("c", StatusKind.Done, 1) }));
        Assert.False(StatusRules.IsValidSet(Array.Empty<Status>()));
    }

    [Fact]
    public void FirstOfKind_ReturnsLowestSortOrder()
    {
        var list = new[] { S("late", StatusKind.Done, 5), S("early", StatusKind.Done, 1), S("x", StatusKind.NotStarted, 0) };
        Assert.Equal("early", StatusRules.FirstOfKind(list, StatusKind.Done)!.Name);
        Assert.Null(StatusRules.FirstOfKind(list, StatusKind.InProgress));
    }

    [Fact]
    public void MapToGroup_MatchesKind_ElseFallsBackToNotStarted()
    {
        var target = new[] { S("todo", StatusKind.NotStarted, 0), S("finished", StatusKind.Done, 1) };
        Assert.Equal("finished", StatusRules.MapToGroup(S("完了", StatusKind.Done, 0), target)!.Name);
        Assert.Equal("todo", StatusRules.MapToGroup(S("進行中", StatusKind.InProgress, 0), target)!.Name);
    }
}
