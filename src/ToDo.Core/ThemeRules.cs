using System.Globalization;

namespace ToDo.Core;

/// <summary>テーマのモード(システムに従う / ライト / ダーク)。</summary>
public enum ThemeMode
{
    System = 0,
    Light = 1,
    Dark = 2,
}

/// <summary>配色のプリセット(M12。D-028)。アクセント色の自由選択は無く、プリセットだけ。</summary>
public enum ThemePreset
{
    White = 0,
    Warm = 1,
    Cool = 2,
    Mint = 3,
    Lavender = 4,
    Slate = 5,
}

/// <summary>
/// プリセットの、ライト / ダークそれぞれの色(<c>#RRGGBB</c>)。<see cref="Accent"/> が null のときは、Windows のアクセント色をそのまま使う(スタンダード)。
/// 行のホバーの色は、システムの半透明の強調(行の背景と「…」のフェードが必ず同じ色になる)をそのまま使うので、ここには含めない。
/// </summary>
/// <param name="Page">ウィンドウ(一覧・中央)の背景。</param>
/// <param name="Layer">左ペイン・詳細ペインの背景(不透明)。</param>
/// <param name="Accent">アクセント色(選択・ボタン)。null ならシステムの色。</param>
/// <param name="AccentText">アクセント色の上の文字(白または黒。コントラストが高い方)。</param>
/// <param name="Text">本文の文字。</param>
/// <param name="SecondaryText">補助の文字(キャプション・ヒント)。</param>
public sealed record ThemeColors(string Page, string Layer, string? Accent, string AccentText, string Text, string SecondaryText);

/// <summary>アクセント色から作る、システムのアクセントの 6 段階(Light1〜3 / Dark1〜3)。</summary>
public sealed record AccentShades(string Light1, string Light2, string Light3, string Dark1, string Dark2, string Dark3);

/// <summary>テーマの設定値の変換と、プリセットの色(純粋関数)。</summary>
public static class ThemeRules
{
    // WinUI の既定の文字色に合わせる(ライト: ほぼ黒、ダーク: 白)
    public const string TextLight = "#1A1A1A";
    public const string TextDark = "#FFFFFF";
    public const string SecondaryLight = "#5C5C5C";
    public const string SecondaryDark = "#C8C8C8";

    public static IReadOnlyList<ThemeMode> Modes { get; } = new[] { ThemeMode.System, ThemeMode.Light, ThemeMode.Dark };
    public static IReadOnlyList<ThemePreset> Presets { get; } = Enum.GetValues<ThemePreset>();

    public static string ModeToString(ThemeMode mode) => mode switch
    {
        ThemeMode.Light => "light",
        ThemeMode.Dark => "dark",
        _ => "system",
    };

    /// <summary>設定の値からモードへ。未設定・不正な値は「システムに従う」。</summary>
    public static ThemeMode ParseMode(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "light" => ThemeMode.Light,
        "dark" => ThemeMode.Dark,
        _ => ThemeMode.System,
    };

    public static string ModeLabel(ThemeMode mode) => mode switch
    {
        ThemeMode.Light => "ライト",
        ThemeMode.Dark => "ダーク",
        _ => "システムに従う",
    };

    public static string PresetToString(ThemePreset preset) => preset.ToString().ToLowerInvariant();

    /// <summary>設定の値からプリセットへ。未設定・不正な値は「スタンダード」。</summary>
    public static ThemePreset ParsePreset(string? value) =>
        Enum.TryParse<ThemePreset>((value ?? "").Trim(), ignoreCase: true, out var p) && Enum.IsDefined(p) ? p : ThemePreset.White;

    public static string PresetLabel(ThemePreset preset) => preset switch
    {
        ThemePreset.Warm => "ウォーム",
        ThemePreset.Cool => "クール",
        ThemePreset.Mint => "ミント",
        ThemePreset.Lavender => "ラベンダー",
        ThemePreset.Slate => "スレート",
        _ => "スタンダード",
    };

    /// <summary>暗い配色で表示するか(モードがシステムなら、システムの設定に従う)。</summary>
    public static bool IsDark(ThemeMode mode, bool systemIsDark) => mode switch
    {
        ThemeMode.Light => false,
        ThemeMode.Dark => true,
        _ => systemIsDark,
    };

    /// <summary>プリセットの、ライトまたはダークの色。</summary>
    public static ThemeColors Resolve(ThemePreset preset, bool dark)
    {
        var (page, layer, accent) = (preset, dark) switch
        {
            (ThemePreset.White, false) => ("#FFFFFF", "#F3F3F3", (string?)null),
            (ThemePreset.White, true) => ("#202020", "#2A2A2A", null),
            (ThemePreset.Warm, false) => ("#FBF6EE", "#F4EAD9", "#A94A12"),
            (ThemePreset.Warm, true) => ("#2A2420", "#352D26", "#F0A06A"),
            (ThemePreset.Cool, false) => ("#F1F6FB", "#E2EDF8", "#1565C0"),
            (ThemePreset.Cool, true) => ("#1B232C", "#232E39", "#78B6F4"),
            (ThemePreset.Mint, false) => ("#F0F8F4", "#DFF0E7", "#17704F"),
            (ThemePreset.Mint, true) => ("#1B2723", "#22312B", "#5CCB9F"),
            (ThemePreset.Lavender, false) => ("#F6F3FB", "#EAE3F6", "#6140B0"),
            (ThemePreset.Lavender, true) => ("#252030", "#2E2840", "#B9A4F2"),
            (ThemePreset.Slate, false) => ("#E8ECF0", "#D9E0E7", "#34536F"),
            _ => ("#1E242B", "#262E37", "#94B8DA"),   // Slate, ダーク
        };
        var text = dark ? TextDark : TextLight;
        var accentText = accent == null ? "#FFFFFF" : ContrastRules.Ratio(accent, "#FFFFFF") >= ContrastRules.Ratio(accent, "#1A1A1A") ? "#FFFFFF" : "#1A1A1A";
        return new ThemeColors(page, layer, accent, accentText, text, dark ? SecondaryDark : SecondaryLight);
    }

    /// <summary>アクセント色から、システムのアクセントの 6 段階を作る(白・黒との混色)。</summary>
    public static AccentShades Shades(string accentHex)
    {
        string Mix(string toward, double amount) => ContrastRules.Mix(accentHex, toward, amount);
        return new AccentShades(
            Light1: Mix("#FFFFFF", 0.15), Light2: Mix("#FFFFFF", 0.30), Light3: Mix("#FFFFFF", 0.45),
            Dark1: Mix("#000000", 0.15), Dark2: Mix("#000000", 0.30), Dark3: Mix("#000000", 0.45));
    }
}

/// <summary>色のコントラスト比(WCAG 2.x)と色の計算(純粋関数)。</summary>
public static class ContrastRules
{
    /// <summary>文字の最低コントラスト比(WCAG AA。通常の文字)。</summary>
    public const double TextAA = 4.5;

    /// <summary>UI 部品・大きな文字の最低コントラスト比(WCAG AA)。</summary>
    public const double ComponentAA = 3.0;

    public static (int R, int G, int B) Parse(string hex)
    {
        var s = (hex ?? "").Trim().TrimStart('#');
        if (s.Length != 6 || !int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v))
            throw new FormatException($"色は #RRGGBB で指定してください: {hex}");
        return ((v >> 16) & 0xFF, (v >> 8) & 0xFF, v & 0xFF);
    }

    public static string ToHex(int r, int g, int b) =>
        "#" + Math.Clamp(r, 0, 255).ToString("X2") + Math.Clamp(g, 0, 255).ToString("X2") + Math.Clamp(b, 0, 255).ToString("X2");

    /// <summary>相対輝度(0〜1)。</summary>
    public static double Luminance(string hex)
    {
        var (r, g, b) = Parse(hex);
        double Lin(int c)
        {
            var s = c / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(r) + 0.7152 * Lin(g) + 0.0722 * Lin(b);
    }

    /// <summary>2 色のコントラスト比(1〜21)。</summary>
    public static double Ratio(string a, string b)
    {
        var la = Luminance(a);
        var lb = Luminance(b);
        var (hi, lo) = la >= lb ? (la, lb) : (lb, la);
        return (hi + 0.05) / (lo + 0.05);
    }

    /// <summary><paramref name="from"/> から <paramref name="toward"/> へ <paramref name="amount"/>(0〜1)だけ寄せた色。</summary>
    public static string Mix(string from, string toward, double amount)
    {
        var (r1, g1, b1) = Parse(from);
        var (r2, g2, b2) = Parse(toward);
        int M(int a, int b) => (int)Math.Round(a + (b - a) * amount);
        return ToHex(M(r1, r2), M(g1, g2), M(b1, b2));
    }

    /// <summary>半透明の前景(<paramref name="alpha"/> 0〜1)を背景に重ねた色。</summary>
    public static string Blend(string background, string foreground, double alpha) => Mix(background, foreground, alpha);
}

/// <summary>グループの色(<c>Group.Color</c>)の選択肢と検証。左ペインのグループ行などの色丸に使う(M12)。</summary>
public static class GroupColorRules
{
    /// <summary>未設定・不正なときの色(中立のグレー。既定値と同じ)。</summary>
    public const string Neutral = "#808080";

    /// <summary>選択肢(名前, 色)。ライト・ダークのどちらの背景でも色丸として見分けがつく中間の濃さ。</summary>
    public static IReadOnlyList<(string Name, string Hex)> Palette { get; } = new (string, string)[]
    {
        ("グレー", "#808080"), ("レッド", "#D13438"), ("オレンジ", "#E8710A"), ("イエロー", "#C9A100"),
        ("グリーン", "#2E9E5B"), ("ティール", "#00A3A3"), ("ブルー", "#2F7BE0"), ("パープル", "#8E5BD9"), ("ピンク", "#D6428C"),
    };

    /// <summary><c>#RRGGBB</c> の形式か。</summary>
    public static bool IsValid(string? hex)
    {
        try { ContrastRules.Parse(hex ?? ""); return true; }
        catch (FormatException) { return false; }
    }

    /// <summary>大文字の <c>#RRGGBB</c> にそろえる。不正なら <see cref="Neutral"/>。</summary>
    public static string Normalize(string? hex) => IsValid(hex) ? "#" + (hex!.Trim().TrimStart('#')).ToUpperInvariant() : Neutral;
}
