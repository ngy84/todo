using ToDo.Core;

namespace ToDo.Core.Tests;

public class TaskSubLineRulesTests
{
    private const string S = TaskSubLineRules.Separator;

    private static string Joined(TaskSubLine l) => l.Location + l.Today + l.Due + l.Overdue + l.StatusLead + l.Status + l.Rest;

    [Fact]
    public void Order_IsLocation_Due_Status_ThenTags()
    {
        var l = TaskSubLineRules.Compose("仕事 / 未分類", "11/20 09:00", false, "進行中", "", "#a #b", "🔔 11/19 18:00", "📎 2");
        Assert.Equal($"仕事 / 未分類{S}11/20 09:00{S}進行中{S}#a #b{S}🔔 11/19 18:00{S}📎 2", l.Full);
        Assert.Equal(l.Full, Joined(l));   // 要素をそのまま並べると全文になる
    }

    [Fact]
    public void Due_AndOverdue_AreMutuallyExclusive_SoOverdueCanBeHighlighted()
    {
        var normal = TaskSubLineRules.Compose("", "11/20", false, "未着手", "", "", "", "");
        Assert.Equal("11/20", normal.Due);
        Assert.Equal("", normal.Overdue);

        var late = TaskSubLineRules.Compose("", "11/01", true, "未着手", "", "", "", "");
        Assert.Equal("", late.Due);
        Assert.Equal("11/01", late.Overdue);
        Assert.Equal($"11/01{S}未着手", Joined(late));
    }

    [Fact]
    public void StatusLead_IsTheSeparator_OnlyWhenSomethingComesBefore()
    {
        Assert.Equal(S, TaskSubLineRules.Compose("", "11/20", false, "進行中", "", "", "", "").StatusLead);
        Assert.Equal(S, TaskSubLineRules.Compose("G / S", "", false, "進行中", "", "", "", "").StatusLead);
        Assert.Equal("", TaskSubLineRules.Compose("", "", false, "進行中", "", "", "", "").StatusLead);
        Assert.Equal("", TaskSubLineRules.Compose("G / S", "11/20", false, "", "", "", "", "").StatusLead);   // ステータスが無ければ区切りも無い
    }

    [Fact]
    public void Progress_FollowsTheStatus()
    {
        var l = TaskSubLineRules.Compose("", "", false, "進行中", "2/3", "", "", "");
        Assert.Equal("進行中 2/3", l.Status);
        Assert.Equal("進行中 2/3", l.Full);
    }

    [Fact]
    public void Progress_WithoutStatus_StandsAlone() =>
        Assert.Equal("1/4", TaskSubLineRules.Compose("", "", false, "", "1/4", "", "", "").Status);

    [Fact]
    public void EmptyParts_LeaveNoDanglingSeparators()
    {
        // 所属なし・期限なし: 先頭はステータスで、区切りを前置しない
        var l = TaskSubLineRules.Compose("", "", false, "未着手", "", "#x", "", "");
        Assert.Equal("未着手", l.Status);
        Assert.Equal("", l.StatusLead);                // 先頭なので区切りは付かない
        Assert.Equal($"{S}#x", l.Rest);
        Assert.Equal("", l.Location);
        Assert.Equal("", l.Due);
        Assert.Equal($"未着手{S}#x", l.Full);
        Assert.False(l.Full.StartsWith(S));
        Assert.False(l.Full.EndsWith(S));
    }

    [Fact]
    public void OnlyTheFirstNonEmptyPart_HasNoLeadingSeparator()
    {
        var l = TaskSubLineRules.Compose("G / S", "", false, "", "", "", "", "📎 1");
        Assert.Equal("G / S", l.Location);
        Assert.Equal($"{S}📎 1", l.Rest);
        Assert.Equal($"G / S{S}📎 1", l.Full);
    }

    [Fact]
    public void Everything_Empty_IsEmpty()
    {
        var l = TaskSubLineRules.Compose("", "", false, "", "", "", "", "");
        Assert.True(l.IsEmpty);
        Assert.Equal("", Joined(l));
    }

    [Fact]
    public void NullLocationAndDue_AreTreatedAsEmpty()
    {
        var l = TaskSubLineRules.Compose(null!, null!, false, "完了", "", "", "", "");
        Assert.Equal("完了", l.Full);
    }

    [Fact]
    public void TodayMark_SitsBetweenLocation_AndDue()
    {
        var l = TaskSubLineRules.Compose("G / S", "11/20", false, "進行中", "", "#a", "", "", today: "☀ 今日");
        Assert.Equal($"G / S{S}☀ 今日{S}11/20{S}進行中{S}#a", l.Full);
        Assert.Equal("☀ 今日", l.Today.Trim());
        Assert.Equal(l.Full, Joined(l));
    }

    [Fact]
    public void TodayMark_Alone_HasNoLeadingSeparator()
    {
        var l = TaskSubLineRules.Compose("", "", false, "", "", "", "", "", today: "☀ 持ち越し");
        Assert.Equal("☀ 持ち越し", l.Today);
        Assert.Equal("☀ 持ち越し", l.Full);
    }

    [Fact]
    public void NoTodayMark_LeavesOtherElementsUnchanged()
    {
        var l = TaskSubLineRules.Compose("", "11/20", false, "未着手", "", "", "", "");
        Assert.Equal("", l.Today);
        Assert.Equal($"11/20{S}未着手", l.Full);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Joined_AlwaysEqualsFull(bool overdue)
    {
        var l = TaskSubLineRules.Compose("G / S", "↻ 12/24", overdue, "進行中", "1/2", "#a", "🔔 12/23 09:00", "📎 3");
        Assert.Equal(l.Full, Joined(l));
    }
}

public class TaskSubLineTiersTests
{
    private static IReadOnlyList<TaskSubLine> Tiers(LayoutMode m) =>
        TaskSubLineRules.ComposeTiers(m, "セクション", "📅 11/20", false, "進行中", "", "#a", "🔔 11/19 18:00", "📎 2", "☀ 今日");

    [Fact] public void Wide_IsOneTier_SameAsCompose()
    {
        var t = Tiers(LayoutMode.Wide);
        var one = TaskSubLineRules.Compose("セクション", "📅 11/20", false, "進行中", "", "#a", "🔔 11/19 18:00", "📎 2", "☀ 今日");
        Assert.Equal(one, t[0]);
        Assert.True(t[1].IsEmpty && t[2].IsEmpty);
    }

    [Fact] public void Medium_TagsAndNotifyGoToSecondTier()
    {
        var t = Tiers(LayoutMode.Medium);
        Assert.Equal("セクション   ☀ 今日   📅 11/20   進行中", t[0].Full);
        Assert.Equal("#a   🔔 11/19 18:00   📎 2", t[1].Full);
        Assert.Equal("#a   🔔 11/19 18:00   📎 2", t[1].Rest);   // 先頭の要素には区切りを付けない
        Assert.True(t[2].IsEmpty);
    }

    [Fact] public void Narrow_SectionThenDueStatusThenTags()
    {
        var t = Tiers(LayoutMode.Narrow);
        Assert.Equal("セクション", t[0].Full);
        Assert.Equal("☀ 今日   📅 11/20   進行中", t[1].Full);
        Assert.Equal("#a   🔔 11/19 18:00   📎 2", t[2].Full);
    }

    [Fact] public void EmptyTiers_AreEmpty()
    {
        var t = TaskSubLineRules.ComposeTiers(LayoutMode.Narrow, "", "", false, "", "", "", "", "");
        Assert.All(t, x => Assert.True(x.IsEmpty));
    }

    [Fact] public void Overdue_StaysHighlightedInItsTier()
    {
        var t = TaskSubLineRules.ComposeTiers(LayoutMode.Narrow, "S", "📅 11/01", true, "未着手", "", "", "", "");
        Assert.Equal("📅 11/01", t[1].Overdue);
        Assert.Equal("", t[1].Due);
    }
}

/// <summary>かんばんのカードの補助行(v0.18.3)。</summary>
public class CardTextTests
{
    private const string S = TaskSubLineRules.Separator;

    [Fact] public void AllParts_InOrder_WithSeparator() =>
        Assert.Equal($"G / S{S}▶ 12/1(火) から{S}#a #b{S}🔔 11/26 09:00{S}📎 2",
            TaskSubLineRules.ComposeCardText("G / S", "▶ 12/1(火) から", "#a #b", "🔔 11/26 09:00", "📎 2"));

    [Fact] public void EmptyParts_AreSkipped_WithoutExtraSeparators() =>
        Assert.Equal($"▶ 12/1(火) から{S}📎 1", TaskSubLineRules.ComposeCardText("", "▶ 12/1(火) から", "", "", "📎 1"));

    [Fact] public void AllEmpty_IsEmpty() => Assert.Equal("", TaskSubLineRules.ComposeCardText("", "", "", "", ""));

    [Fact] public void WithoutStartMark_MatchesTheOldLayout() =>
        Assert.Equal($"S{S}#a{S}🔔 x{S}📎 1", TaskSubLineRules.ComposeCardText("S", "", "#a", "🔔 x", "📎 1"));
}
