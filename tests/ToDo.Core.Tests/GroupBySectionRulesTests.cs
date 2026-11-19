using ToDo.Core;

namespace ToDo.Core.Tests;

public class GroupBySectionRulesTests
{
    [Fact]
    public void Default_IsOn() => Assert.True(GroupBySectionRules.Default);

    [Theory]
    [InlineData(null, null, true)]          // 何も保存されていない → 既定 ON
    [InlineData("", "", true)]
    [InlineData("1", null, true)]
    [InlineData("0", null, false)]
    [InlineData(null, "grouped", true)]     // 旧設定: 見出し付き → ON
    [InlineData(null, "flat", false)]       // 旧設定: フラット → OFF(移行)
    [InlineData("1", "flat", true)]         // 新しい設定が優先
    [InlineData("0", "grouped", false)]
    [InlineData("garbage", "flat", false)]  // 新しい設定が不正なら旧設定へ
    [InlineData("garbage", "garbage", true)]
    public void Resolve(string? current, string? legacy, bool expected) =>
        Assert.Equal(expected, GroupBySectionRules.Resolve(current, legacy));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Serialize_RoundTrips(bool value) =>
        Assert.Equal(value, GroupBySectionRules.Resolve(GroupBySectionRules.Serialize(value), null));
}
