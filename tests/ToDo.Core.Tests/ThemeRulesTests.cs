using ToDo.Core;

namespace ToDo.Core.Tests;

public class ThemeRulesTests
{
    public static IEnumerable<object[]> AllPresets() =>
        from p in ThemeRules.Presets from dark in new[] { false, true } select new object[] { p, dark };

    // ───────── 設定値の変換 ─────────

    [Theory]
    [InlineData(null, ThemeMode.System)]
    [InlineData("", ThemeMode.System)]
    [InlineData("system", ThemeMode.System)]
    [InlineData("light", ThemeMode.Light)]
    [InlineData("DARK", ThemeMode.Dark)]
    [InlineData(" dark ", ThemeMode.Dark)]
    [InlineData("nonsense", ThemeMode.System)]
    public void ParseMode(string? value, ThemeMode expected) => Assert.Equal(expected, ThemeRules.ParseMode(value));

    [Fact]
    public void Mode_RoundTrips()
    {
        foreach (var m in ThemeRules.Modes) Assert.Equal(m, ThemeRules.ParseMode(ThemeRules.ModeToString(m)));
    }

    [Fact]
    public void Preset_RoundTrips()
    {
        foreach (var p in ThemeRules.Presets) Assert.Equal(p, ThemeRules.ParsePreset(ThemeRules.PresetToString(p)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("rainbow")]
    [InlineData("99")]
    public void ParsePreset_UnknownFallsBackToWhite(string? value) => Assert.Equal(ThemePreset.White, ThemeRules.ParsePreset(value));

    [Fact]
    public void ThereAreSixPresets_WithDistinctJapaneseLabels()
    {
        Assert.Equal(6, ThemeRules.Presets.Count);
        Assert.Equal(6, ThemeRules.Presets.Select(ThemeRules.PresetLabel).Distinct().Count());
        Assert.Equal("スタンダード", ThemeRules.PresetLabel(ThemePreset.White));
        Assert.Equal(3, ThemeRules.Modes.Select(ThemeRules.ModeLabel).Distinct().Count());
    }

    [Theory]
    [InlineData(ThemeMode.System, false, false)]
    [InlineData(ThemeMode.System, true, true)]
    [InlineData(ThemeMode.Light, true, false)]
    [InlineData(ThemeMode.Dark, false, true)]
    public void IsDark(ThemeMode mode, bool system, bool expected) => Assert.Equal(expected, ThemeRules.IsDark(mode, system));

    // ───────── プリセットの色 ─────────

    [Fact]
    public void White_IsTheCurrentLook_WithTheSystemAccent()
    {
        var light = ThemeRules.Resolve(ThemePreset.White, false);
        Assert.Equal("#FFFFFF", light.Page);
        Assert.Equal("#F3F3F3", light.Layer);   // 左ペインは薄いグレーにして、中央との境が分かるようにする
        Assert.Null(light.Accent);
        Assert.Equal("#202020", ThemeRules.Resolve(ThemePreset.White, true).Page);
    }

    [Theory]
    [MemberData(nameof(AllPresets))]
    public void EveryColor_IsAValidHex(ThemePreset preset, bool dark)
    {
        var c = ThemeRules.Resolve(preset, dark);
        foreach (var hex in new[] { c.Page, c.Layer, c.AccentText, c.Text, c.SecondaryText }) Assert.True(GroupColorRules.IsValid(hex), hex);
        if (c.Accent != null) Assert.True(GroupColorRules.IsValid(c.Accent));
    }

    [Theory]
    [MemberData(nameof(AllPresets))]
    public void Text_MeetsWcagAA_OnPageAndLayer(ThemePreset preset, bool dark)
    {
        var c = ThemeRules.Resolve(preset, dark);
        Assert.True(ContrastRules.Ratio(c.Text, c.Page) >= ContrastRules.TextAA, $"本文/背景 {ContrastRules.Ratio(c.Text, c.Page):F2}");
        Assert.True(ContrastRules.Ratio(c.Text, c.Layer) >= ContrastRules.TextAA, $"本文/レイヤー {ContrastRules.Ratio(c.Text, c.Layer):F2}");
    }

    [Theory]
    [MemberData(nameof(AllPresets))]
    public void SecondaryText_MeetsWcagAA_OnPageAndLayer(ThemePreset preset, bool dark)
    {
        var c = ThemeRules.Resolve(preset, dark);
        Assert.True(ContrastRules.Ratio(c.SecondaryText, c.Page) >= ContrastRules.TextAA, $"補助/背景 {ContrastRules.Ratio(c.SecondaryText, c.Page):F2}");
        Assert.True(ContrastRules.Ratio(c.SecondaryText, c.Layer) >= ContrastRules.TextAA, $"補助/レイヤー {ContrastRules.Ratio(c.SecondaryText, c.Layer):F2}");
    }

    [Theory]
    [MemberData(nameof(AllPresets))]
    public void Text_StaysReadable_OnTheHoverOverlay(ThemePreset preset, bool dark)
    {
        // 行のホバー: システムの半透明の強調(ライト: 黒 3.7%、ダーク: 白 6%)を、背景の上に重ねる
        var c = ThemeRules.Resolve(preset, dark);
        var hover = dark ? ContrastRules.Blend(c.Layer, "#FFFFFF", 0.06) : ContrastRules.Blend(c.Layer, "#000000", 0.037);
        Assert.True(ContrastRules.Ratio(c.Text, hover) >= ContrastRules.TextAA);
        Assert.True(ContrastRules.Ratio(c.SecondaryText, hover) >= ContrastRules.TextAA);
    }

    [Theory]
    [MemberData(nameof(AllPresets))]
    public void Accent_IsDistinguishable_AndCarriesReadableText(ThemePreset preset, bool dark)
    {
        var c = ThemeRules.Resolve(preset, dark);
        if (c.Accent == null) return;       // スタンダードはシステムの色
        Assert.True(ContrastRules.Ratio(c.Accent, c.Page) >= ContrastRules.ComponentAA, $"アクセント/背景 {ContrastRules.Ratio(c.Accent, c.Page):F2}");
        Assert.True(ContrastRules.Ratio(c.Accent, c.Layer) >= ContrastRules.ComponentAA, $"アクセント/レイヤー {ContrastRules.Ratio(c.Accent, c.Layer):F2}");
        Assert.True(ContrastRules.Ratio(c.AccentText, c.Accent) >= ContrastRules.TextAA, $"アクセント上の文字 {ContrastRules.Ratio(c.AccentText, c.Accent):F2}");
    }

    [Fact]
    public void Presets_AreVisuallyDistinct_OnThePage()
    {
        foreach (var dark in new[] { false, true })
        {
            var pages = ThemeRules.Presets.Select(p => ThemeRules.Resolve(p, dark).Page).ToList();
            Assert.Equal(pages.Count, pages.Distinct().Count());
        }
    }

    [Fact]
    public void Layer_DiffersFromPage_ForAllPresets()
    {
        foreach (var p in ThemeRules.Presets)
            foreach (var dark in new[] { false, true })
            {
                var c = ThemeRules.Resolve(p, dark);
                Assert.NotEqual(c.Page, c.Layer);
            }
    }

    // ───────── アクセントの段階 ─────────

    [Fact]
    public void Shades_GoFromLightToDark()
    {
        var s = ThemeRules.Shades("#1565C0");
        var lights = new[] { "#1565C0", s.Light1, s.Light2, s.Light3 }.Select(ContrastRules.Luminance).ToArray();
        var darks = new[] { "#1565C0", s.Dark1, s.Dark2, s.Dark3 }.Select(ContrastRules.Luminance).ToArray();
        for (var i = 1; i < 4; i++)
        {
            Assert.True(lights[i] > lights[i - 1]);
            Assert.True(darks[i] < darks[i - 1]);
        }
    }

    // ───────── コントラスト計算 ─────────

    [Fact]
    public void Ratio_BlackOnWhite_Is21_AndSameColorIs1()
    {
        Assert.Equal(21.0, ContrastRules.Ratio("#000000", "#FFFFFF"), 3);
        Assert.Equal(1.0, ContrastRules.Ratio("#336699", "#336699"), 3);
    }

    [Fact]
    public void Ratio_IsSymmetric() =>
        Assert.Equal(ContrastRules.Ratio("#123456", "#ABCDEF"), ContrastRules.Ratio("#ABCDEF", "#123456"), 6);

    [Fact]
    public void Ratio_KnownValue_GrayOnWhite() =>
        Assert.Equal(4.54, ContrastRules.Ratio("#767676", "#FFFFFF"), 2);   // WCAG の有名な境界値

    [Fact]
    public void Mix_Endpoints_AndMidpoint()
    {
        Assert.Equal("#000000", ContrastRules.Mix("#000000", "#FFFFFF", 0));
        Assert.Equal("#FFFFFF", ContrastRules.Mix("#000000", "#FFFFFF", 1));
        Assert.Equal("#808080", ContrastRules.Mix("#000000", "#FFFFFF", 0.5));
    }

    [Theory]
    [InlineData("#12")]
    [InlineData("zzzzzz")]
    [InlineData("")]
    public void Parse_RejectsBadHex(string hex) => Assert.Throws<FormatException>(() => ContrastRules.Parse(hex));

    [Fact]
    public void Parse_AcceptsWithAndWithoutHash() =>
        Assert.Equal(ContrastRules.Parse("#AABBCC"), ContrastRules.Parse("aabbcc"));
}

public class GroupColorRulesTests
{
    [Fact]
    public void Palette_HasValidDistinctColors_StartingWithNeutral()
    {
        Assert.Equal(9, GroupColorRules.Palette.Count);
        Assert.Equal(GroupColorRules.Neutral, GroupColorRules.Palette[0].Hex);
        Assert.All(GroupColorRules.Palette, c => Assert.True(GroupColorRules.IsValid(c.Hex)));
        Assert.Equal(GroupColorRules.Palette.Count, GroupColorRules.Palette.Select(c => c.Hex).Distinct().Count());
        Assert.Equal(GroupColorRules.Palette.Count, GroupColorRules.Palette.Select(c => c.Name).Distinct().Count());
    }

    [Fact]
    public void Palette_ColorsAreVisibleOnLightAndDarkBackgrounds()
    {
        // 色丸(UI 部品)として、ライトの背景(白)にもダークの背景(#202020)にも、最低限のコントラストがある
        foreach (var (name, hex) in GroupColorRules.Palette)
        {
            Assert.True(ContrastRules.Ratio(hex, "#FFFFFF") >= 2.0, $"{name} / 白 {ContrastRules.Ratio(hex, "#FFFFFF"):F2}");
            Assert.True(ContrastRules.Ratio(hex, "#202020") >= 2.0, $"{name} / ダーク {ContrastRules.Ratio(hex, "#202020"):F2}");
        }
    }

    [Theory]
    [InlineData("#abcdef", "#ABCDEF")]
    [InlineData("abcdef", "#ABCDEF")]
    [InlineData(" #00ff00 ", "#00FF00")]
    [InlineData("nope", "#808080")]
    [InlineData(null, "#808080")]
    [InlineData("", "#808080")]
    public void Normalize(string? input, string expected) => Assert.Equal(expected, GroupColorRules.Normalize(input));

    [Theory]
    [InlineData("#808080", true)]
    [InlineData("808080", true)]
    [InlineData("#80808", false)]
    [InlineData("red", false)]
    [InlineData(null, false)]
    public void IsValid(string? hex, bool expected) => Assert.Equal(expected, GroupColorRules.IsValid(hex));
}
