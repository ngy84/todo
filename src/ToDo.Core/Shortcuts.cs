using System.Text;
using System.Text.Json;

namespace ToDo.Core;

/// <summary>カスタマイズできるショートカットのコマンド(D-022)。</summary>
public enum ShortcutCommand
{
    /// <summary>新しいタスク(追加欄へ移動)。</summary>
    NewTask,
    /// <summary>検索欄へ移動。</summary>
    Search,
    /// <summary>添付の貼り付け(入力欄以外で、クリップボードのファイル・画像)。</summary>
    PasteAttachment,
    /// <summary>選択中のタスクを削除(一覧にフォーカスがあるとき)。</summary>
    DeleteTask,
    /// <summary>選択中のタスクの完了/未完了(一覧にフォーカスがあるとき)。</summary>
    ToggleDone,
    /// <summary>検索語の消去(検索欄にフォーカスがあるとき)。</summary>
    ClearSearch,
}

/// <summary>ショートカットが有効になる場所。</summary>
public enum ShortcutScope
{
    /// <summary>どこにフォーカスがあっても有効(修飾キー or ファンクションキーが必要)。</summary>
    Global,
    /// <summary>タスク一覧にフォーカスがあるときだけ有効。</summary>
    TaskList,
    /// <summary>検索欄にフォーカスがあるときだけ有効。</summary>
    SearchBox,
}

/// <summary>キーの組み合わせ。<see cref="Key"/> は Windows の仮想キーコード(<c>VirtualKey</c> と同じ値)。</summary>
public readonly record struct KeyChord(int Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    /// <summary>「Ctrl+Shift+N」「Delete」のような表記。サポート外のキーは「0x..」。</summary>
    public override string ToString()
    {
        var sb = new StringBuilder();
        if (Ctrl) sb.Append("Ctrl+");
        if (Alt) sb.Append("Alt+");
        if (Shift) sb.Append("Shift+");
        sb.Append(KeyNames.NameOf(Key));
        return sb.ToString();
    }

    /// <summary><see cref="ToString"/> の表記から読み取る。大文字小文字は区別しない。</summary>
    public static bool TryParse(string? text, out KeyChord chord)
    {
        chord = default;
        if (string.IsNullOrWhiteSpace(text)) return false;
        bool ctrl = false, shift = false, alt = false;
        var parts = text.Split('+', StringSplitOptions.TrimEntries);
        for (var i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl": ctrl = true; break;
                case "shift": shift = true; break;
                case "alt": alt = true; break;
                default: return false;
            }
        }
        if (!KeyNames.TryParse(parts[^1], out var key)) return false;
        chord = new KeyChord(key, ctrl, shift, alt);
        return true;
    }
}

/// <summary>サポートするキーの名前(仮想キーコード ↔ 表記)。</summary>
public static class KeyNames
{
    private static readonly Dictionary<int, string> Names = Build();

    private static Dictionary<int, string> Build()
    {
        var d = new Dictionary<int, string>
        {
            [0x08] = "Backspace", [0x09] = "Tab", [0x0D] = "Enter", [0x1B] = "Esc", [0x20] = "Space",
            [0x21] = "PageUp", [0x22] = "PageDown", [0x23] = "End", [0x24] = "Home",
            [0x25] = "Left", [0x26] = "Up", [0x27] = "Right", [0x28] = "Down",
            [0x2D] = "Insert", [0x2E] = "Delete",
        };
        for (var c = 'A'; c <= 'Z'; c++) d[c] = c.ToString();
        for (var c = '0'; c <= '9'; c++) d[c] = c.ToString();
        for (var i = 1; i <= 12; i++) d[0x6F + i] = "F" + i;
        return d;
    }

    public static bool IsSupported(int key) => Names.ContainsKey(key);

    public static string NameOf(int key) => Names.TryGetValue(key, out var n) ? n : $"0x{key:X2}";

    public static bool TryParse(string name, out int key)
    {
        foreach (var (k, n) in Names)
            if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) { key = k; return true; }
        key = 0;
        return false;
    }

    public static bool IsFunctionKey(int key) => key is >= 0x70 and <= 0x7B;
    public static bool IsLetterOrDigit(int key) => key is (>= 'A' and <= 'Z') or (>= '0' and <= '9');

    /// <summary>入力欄・一覧の操作に使われるキー(文字・数字・矢印・Home/End/PageUp/PageDown・Backspace)。</summary>
    public static bool IsTextOrNavigation(int key) =>
        IsLetterOrDigit(key) || key is (>= 0x21 and <= 0x28) or 0x08;
}

/// <summary>ショートカットの定義(表示名・有効な場所・既定のキー)。</summary>
public sealed record ShortcutDefinition(ShortcutCommand Command, string Label, ShortcutScope Scope, KeyChord Default);

/// <summary>ショートカットの検証・既定値・保存形式(D-022)。</summary>
public static class ShortcutRules
{
    public static readonly IReadOnlyList<ShortcutDefinition> Definitions = new[]
    {
        new ShortcutDefinition(ShortcutCommand.NewTask, "新しいタスク(追加欄へ移動)", ShortcutScope.Global, new KeyChord('N', Ctrl: true)),
        new ShortcutDefinition(ShortcutCommand.Search, "検索", ShortcutScope.Global, new KeyChord('F', Ctrl: true)),
        new ShortcutDefinition(ShortcutCommand.PasteAttachment, "添付の貼り付け(入力欄以外)", ShortcutScope.Global, new KeyChord('V', Ctrl: true)),
        new ShortcutDefinition(ShortcutCommand.DeleteTask, "タスクを削除(一覧にフォーカス)", ShortcutScope.TaskList, new KeyChord(0x2E)),
        new ShortcutDefinition(ShortcutCommand.ToggleDone, "完了/未完了の切替(一覧にフォーカス)", ShortcutScope.TaskList, new KeyChord(0x20)),
        new ShortcutDefinition(ShortcutCommand.ClearSearch, "検索語を消去(検索欄にフォーカス)", ShortcutScope.SearchBox, new KeyChord(0x1B)),
    };

    public static ShortcutDefinition DefinitionOf(ShortcutCommand command) => Definitions.First(d => d.Command == command);

    public static Dictionary<ShortcutCommand, KeyChord> Defaults() => Definitions.ToDictionary(d => d.Command, d => d.Default);

    /// <summary>入力欄などの標準操作と、OS 側の操作に使われるため割り当てられないキー(貼り付けコマンド自身の Ctrl+V は除く)。</summary>
    private static bool IsReserved(KeyChord c, ShortcutCommand command)
    {
        if (c is { Ctrl: true, Shift: false, Alt: false } && c.Key is 'C' or 'X' or 'A' or 'Z' or 'Y') return true;
        if (c is { Ctrl: true, Shift: false, Alt: false, Key: 'V' } && command != ShortcutCommand.PasteAttachment) return true;
        if (c is { Alt: true, Key: 0x73 }) return true;                          // Alt+F4
        if (c.Key == 0x09) return true;                                          // Tab / Shift+Tab / Ctrl+Tab
        if (c is { Ctrl: false, Alt: false, Key: 0x0D }) return true;            // Enter(決定)
        return false;
    }

    /// <summary>
    /// 割り当てを検証する。問題があれば理由(画面にそのまま表示する日本語)、なければ null。
    /// <paramref name="current"/> は現在の割り当て(重複の検出用。<paramref name="command"/> 自身は無視する)。
    /// </summary>
    public static string? Validate(ShortcutCommand command, KeyChord chord, IReadOnlyDictionary<ShortcutCommand, KeyChord>? current = null)
    {
        var def = DefinitionOf(command);
        if (!KeyNames.IsSupported(chord.Key)) return "このキーは割り当てできません。";
        if (IsReserved(chord, command)) return $"「{chord}」は入力欄の標準操作などに使われるため割り当てできません。";

        var hasModifier = chord.Ctrl || chord.Alt;   // Shift だけでは文字入力と区別できない
        switch (def.Scope)
        {
            case ShortcutScope.Global:
                if (!hasModifier && !KeyNames.IsFunctionKey(chord.Key))
                    return "どこでも使えるショートカットには、Ctrl または Alt を含めるか、ファンクションキー(F1〜F12)を使ってください。";
                break;
            case ShortcutScope.TaskList:
                if (!hasModifier && KeyNames.IsTextOrNavigation(chord.Key))
                    return "一覧の操作(文字・数字・矢印キーなど)と重なるため、Ctrl または Alt を含めてください。";
                break;
            case ShortcutScope.SearchBox:
                if (!hasModifier && (KeyNames.IsTextOrNavigation(chord.Key) || chord.Key is 0x20 or 0x2E))
                    return "検索欄での入力と重なるため、Esc・ファンクションキー、または Ctrl / Alt を含めてください。";
                break;
        }

        if (current != null)
        {
            foreach (var (other, existing) in current)
            {
                if (other != command && existing == chord)
                    return $"「{DefinitionOf(other).Label}」で使われています。先にそちらを変更してください。";
            }
        }
        return null;
    }

    // ───────── 保存形式 ─────────

    /// <summary>既定と異なる割り当てだけを JSON(コマンド名 → 表記)にする。すべて既定なら空文字。</summary>
    public static string Serialize(IReadOnlyDictionary<ShortcutCommand, KeyChord> map)
    {
        var custom = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var def in Definitions)
            if (map.TryGetValue(def.Command, out var chord) && chord != def.Default)
                custom[def.Command.ToString()] = chord.ToString();
        return custom.Count == 0 ? "" : JsonSerializer.Serialize(custom);
    }

    /// <summary>
    /// 保存された JSON から割り当てを復元する。壊れた値・未知のコマンド・検証に通らない割り当て・重複は既定に戻す
    /// (入れ替えのような、重複の無い組み合わせは保たれる)。
    /// </summary>
    public static Dictionary<ShortcutCommand, KeyChord> Parse(string? json)
    {
        var map = Defaults();
        if (string.IsNullOrWhiteSpace(json)) return map;

        Dictionary<string, string>? saved;
        try { saved = JsonSerializer.Deserialize<Dictionary<string, string>>(json); }
        catch (JsonException) { return map; }
        if (saved == null) return map;

        foreach (var def in Definitions)
        {
            if (!saved.TryGetValue(def.Command.ToString(), out var text)) continue;
            if (KeyChord.TryParse(text, out var chord) && Validate(def.Command, chord) == null)
                map[def.Command] = chord;
        }

        // 重複: カスタマイズされた側を既定へ戻す。既定へ戻したことで別の割り当てと重なることがあるため、重複が無くなるまで繰り返す
        // (既定どうしは重ならないので、1 回ごとにカスタマイズの数が減り必ず終わる)
        while (true)
        {
            var dups = map.GroupBy(kv => kv.Value).Where(g => g.Count() > 1).SelectMany(g => g.Select(kv => kv.Key))
                .Where(c => map[c] != DefinitionOf(c).Default).ToList();
            if (dups.Count == 0) break;
            foreach (var c in dups) map[c] = DefinitionOf(c).Default;
        }
        return map;
    }
}
