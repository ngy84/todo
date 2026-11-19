namespace ToDo.Core;

/// <summary>時刻入力(時・分のコンボボックス)の選択肢。</summary>
public static class TimeChoices
{
    public const int MinuteStep = 5;

    /// <summary>
    /// 分の選択肢(0, 5, 10, … 55)。<paramref name="current"/> が 5 分刻みでなければ、その値も加えて昇順にする
    /// (例: 「期限の 10 分前」で 13:57 になった通知時刻を、丸めずにそのまま表示するため)。
    /// </summary>
    public static IReadOnlyList<int> Minutes(int current)
    {
        var minutes = Enumerable.Range(0, 60 / MinuteStep).Select(i => i * MinuteStep).ToList();
        if (current is >= 0 and <= 59 && !minutes.Contains(current))
        {
            minutes.Add(current);
            minutes.Sort();
        }
        return minutes;
    }

    /// <summary>時(0〜23)の選択肢。</summary>
    public static IReadOnlyList<int> Hours() => Enumerable.Range(0, 24).ToList();
}
