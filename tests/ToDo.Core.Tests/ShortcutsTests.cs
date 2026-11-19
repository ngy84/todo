using ToDo.Core;

namespace ToDo.Core.Tests;

public class ShortcutsTests
{
    private static KeyChord Ctrl(char key) => new(key, Ctrl: true);

    // ───────── KeyChord の表記 ─────────

    [Theory]
    [InlineData('N', true, false, false, "Ctrl+N")]
    [InlineData('N', true, true, false, "Ctrl+Shift+N")]
    [InlineData('N', true, false, true, "Ctrl+Alt+N")]
    [InlineData(0x2E, false, false, false, "Delete")]
    [InlineData(0x20, false, false, false, "Space")]
    [InlineData(0x1B, false, false, false, "Esc")]
    [InlineData(0x70, false, true, false, "Shift+F1")]
    [InlineData(0x7B, false, false, false, "F12")]
    public void Format(int key, bool ctrl, bool shift, bool alt, string expected) =>
        Assert.Equal(expected, new KeyChord(key, ctrl, shift, alt).ToString());

    [Theory]
    [InlineData("Ctrl+N", 'N', true, false, false)]
    [InlineData("ctrl + shift + f", 'F', true, true, false)]
    [InlineData("Alt+F5", 0x74, false, false, true)]
    [InlineData("delete", 0x2E, false, false, false)]
    [InlineData("Esc", 0x1B, false, false, false)]
    [InlineData("Ctrl+9", '9', true, false, false)]
    public void Parse_Valid(string text, int key, bool ctrl, bool shift, bool alt)
    {
        Assert.True(KeyChord.TryParse(text, out var chord));
        Assert.Equal(new KeyChord(key, ctrl, shift, alt), chord);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("Ctrl+")]
    [InlineData("Ctrl+Nope")]
    [InlineData("Meta+N")]
    [InlineData("Ctrl+Ctrl")]
    [InlineData("0x41")]
    public void Parse_Invalid(string? text) => Assert.False(KeyChord.TryParse(text, out _));

    [Fact]
    public void EverySupportedKey_RoundTripsThroughItsName()
    {
        for (var key = 0; key < 256; key++)
        {
            if (!KeyNames.IsSupported(key)) continue;
            var chord = new KeyChord(key, Ctrl: true);
            Assert.True(KeyChord.TryParse(chord.ToString(), out var back), chord.ToString());
            Assert.Equal(chord, back);
        }
    }

    // ───────── 既定値 ─────────

    [Fact]
    public void Defaults_MatchTheDocumentedShortcuts_AndDoNotConflict()
    {
        var d = ShortcutRules.Defaults();
        Assert.Equal(Ctrl('N'), d[ShortcutCommand.NewTask]);
        Assert.Equal(Ctrl('F'), d[ShortcutCommand.Search]);
        Assert.Equal(Ctrl('V'), d[ShortcutCommand.PasteAttachment]);
        Assert.Equal(new KeyChord(0x2E), d[ShortcutCommand.DeleteTask]);
        Assert.Equal(new KeyChord(0x20), d[ShortcutCommand.ToggleDone]);
        Assert.Equal(new KeyChord(0x1B), d[ShortcutCommand.ClearSearch]);
        Assert.Equal(Enum.GetValues<ShortcutCommand>().Length, d.Count);
        Assert.Equal(d.Count, d.Values.Distinct().Count());
    }

    [Fact]
    public void Defaults_PassTheirOwnValidation()
    {
        var d = ShortcutRules.Defaults();
        foreach (var (command, chord) in d)
            Assert.Null(ShortcutRules.Validate(command, chord, d));
    }

    // ───────── 検証 ─────────

    [Theory]
    [InlineData('C')]
    [InlineData('X')]
    [InlineData('A')]
    [InlineData('Z')]
    [InlineData('Y')]
    public void ReservedEditingKeys_AreRejected(char key) =>
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.NewTask, Ctrl(key)));

    [Fact]
    public void CtrlV_IsOnlyForThePasteCommand()
    {
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.PasteAttachment, Ctrl('V')));
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.NewTask, Ctrl('V')));
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.DeleteTask, Ctrl('V')));
    }

    [Fact]
    public void OsAndFocusKeys_AreRejected()
    {
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.NewTask, new KeyChord(0x73, Alt: true)));          // Alt+F4
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.DeleteTask, new KeyChord(0x09)));                  // Tab
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.NewTask, new KeyChord(0x09, Ctrl: true)));         // Ctrl+Tab
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.DeleteTask, new KeyChord(0x0D)));                  // Enter
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.DeleteTask, new KeyChord(0x0D, Ctrl: true)));         // Ctrl+Enter は可
    }

    [Fact]
    public void UnsupportedKey_IsRejected() =>
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.NewTask, new KeyChord(0xBA, Ctrl: true)));

    [Fact]
    public void GlobalCommands_NeedAModifierOrAFunctionKey()
    {
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.NewTask, new KeyChord('N')));
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.NewTask, new KeyChord('N', Shift: true)));
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.Search, new KeyChord(0x2E)));
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.NewTask, new KeyChord('N', Alt: true)));
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.NewTask, new KeyChord(0x71)));                        // F2
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.Search, new KeyChord('K', Ctrl: true, Shift: true)));
    }

    [Fact]
    public void TaskListCommands_AllowPlainDeleteSpaceAndFunctionKeys_ButNotTypingOrNavigationKeys()
    {
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.DeleteTask, new KeyChord(0x2E)));
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.ToggleDone, new KeyChord(0x20)));
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.ToggleDone, new KeyChord(0x7B)));                     // F12
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.DeleteTask, new KeyChord('D', Ctrl: true)));
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.ToggleDone, new KeyChord('X')));
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.ToggleDone, new KeyChord('5')));
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.DeleteTask, new KeyChord(0x26)));                  // ↑
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.DeleteTask, new KeyChord(0x08)));                  // Backspace
    }

    [Fact]
    public void SearchBoxCommand_AllowsEscAndFunctionKeys_ButNotTextEditingKeys()
    {
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.ClearSearch, new KeyChord(0x1B)));
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.ClearSearch, new KeyChord(0x75)));                    // F6
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.ClearSearch, new KeyChord('L', Ctrl: true)));
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.ClearSearch, new KeyChord('L')));
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.ClearSearch, new KeyChord(0x20)));                 // Space
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.ClearSearch, new KeyChord(0x2E)));                 // Delete
    }

    [Fact]
    public void Duplicates_AreRejected_WithTheNameOfTheCommandInUse()
    {
        var current = ShortcutRules.Defaults();
        var error = ShortcutRules.Validate(ShortcutCommand.NewTask, Ctrl('F'), current);
        Assert.NotNull(error);
        Assert.Contains("検索", error);
        // 自分自身の現在の割り当てと同じキーは重複ではない
        Assert.Null(ShortcutRules.Validate(ShortcutCommand.NewTask, Ctrl('N'), current));
        // 一覧(Delete)と検索欄(Esc)のように場所が違っても、同じキーは重複として扱う
        Assert.NotNull(ShortcutRules.Validate(ShortcutCommand.ClearSearch, new KeyChord(0x2E, Ctrl: false), current));
    }

    // ───────── 保存と復元 ─────────

    [Fact]
    public void Serialize_Defaults_IsEmpty() =>
        Assert.Equal("", ShortcutRules.Serialize(ShortcutRules.Defaults()));

    [Fact]
    public void Serialize_StoresOnlyTheCustomizedOnes_AndRoundTrips()
    {
        var map = ShortcutRules.Defaults();
        map[ShortcutCommand.NewTask] = new KeyChord('M', Ctrl: true, Shift: true);
        map[ShortcutCommand.ToggleDone] = new KeyChord(0x71);   // F2
        var json = ShortcutRules.Serialize(map);

        Assert.Contains("NewTask", json);
        Assert.Contains("ToggleDone", json);
        Assert.DoesNotContain("Search", json);
        Assert.Equal(map, ShortcutRules.Parse(json));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json")]
    [InlineData("[1,2,3]")]
    [InlineData("null")]
    [InlineData("{}")]
    public void Parse_EmptyOrBroken_GivesDefaults(string? json) =>
        Assert.Equal(ShortcutRules.Defaults(), ShortcutRules.Parse(json));

    [Fact]
    public void Parse_IgnoresUnknownCommandsAndInvalidChords()
    {
        var json = """{"Unknown":"Ctrl+Q","NewTask":"Ctrl+Nope","Search":"Ctrl+C","DeleteTask":"Ctrl+D"}""";
        var map = ShortcutRules.Parse(json);
        Assert.Equal(Ctrl('N'), map[ShortcutCommand.NewTask]);           // 解釈できない → 既定
        Assert.Equal(Ctrl('F'), map[ShortcutCommand.Search]);            // 予約キー → 既定
        Assert.Equal(Ctrl('D'), map[ShortcutCommand.DeleteTask]);        // 有効 → 採用
    }

    [Fact]
    public void Parse_KeepsASwap_ThatHasNoDuplicates()
    {
        var json = """{"NewTask":"Ctrl+F","Search":"Ctrl+N"}""";
        var map = ShortcutRules.Parse(json);
        Assert.Equal(Ctrl('F'), map[ShortcutCommand.NewTask]);
        Assert.Equal(Ctrl('N'), map[ShortcutCommand.Search]);
    }

    [Fact]
    public void Parse_RevertsCustomizedDuplicatesToDefaults_UntilNoDuplicatesRemain()
    {
        // NewTask と Search が Ctrl+G で重なる。さらに Paste が Ctrl+N(NewTask の既定)を使っている
        var json = """{"NewTask":"Ctrl+G","Search":"Ctrl+G","PasteAttachment":"Ctrl+N"}""";
        var map = ShortcutRules.Parse(json);
        Assert.Equal(map.Count, map.Values.Distinct().Count());
        Assert.Equal(ShortcutRules.Defaults(), map);
    }

    [Fact]
    public void Parse_CustomizedKeyThatCollidesWithADefault_IsReverted()
    {
        var map = ShortcutRules.Parse("""{"NewTask":"Ctrl+F"}""");   // Search の既定と重なる
        Assert.Equal(Ctrl('N'), map[ShortcutCommand.NewTask]);
        Assert.Equal(Ctrl('F'), map[ShortcutCommand.Search]);
    }

    [Fact]
    public void Parse_AlwaysReturnsAnEntryPerCommand()
    {
        var map = ShortcutRules.Parse("""{"Search":"Ctrl+K"}""");
        foreach (var command in Enum.GetValues<ShortcutCommand>()) Assert.True(map.ContainsKey(command));
    }
}
