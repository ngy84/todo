using ToDo.Core;

namespace ToDo.Core.Tests;

public class DensityRulesTests
{
    [Theory]
    [InlineData("compact", UiDensity.Compact)]
    [InlineData(" Compact ", UiDensity.Compact)]
    [InlineData("standard", UiDensity.Standard)]
    [InlineData("", UiDensity.Standard)]
    [InlineData(null, UiDensity.Standard)]
    [InlineData("abc", UiDensity.Standard)]
    public void Parse_FallsBackToStandard(string? s, UiDensity expected) => Assert.Equal(expected, DensityRules.Parse(s));

    [Fact] public void Serialize_RoundTrips()
    {
        foreach (var d in DensityRules.Choices) Assert.Equal(d, DensityRules.Parse(DensityRules.Serialize(d)));
    }
}
