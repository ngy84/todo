using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ToDo.Core;

namespace ToDo.App;

/// <summary>
/// 24 時間表記の「時 : 分」を選ぶ、幅を取らない時刻入力(コンボボックス 2 つ)。
/// 標準の <c>TimePicker</c> は既定で約 242 DIP の幅が必要で、詳細ペイン(幅 360)では分がはみ出して切れるため、これを使う(D-023)。
/// 分は 5 分刻みで選べる。5 分刻みでない時刻(例: 「期限の 10 分前」で 13:57 になった場合)は、その値も選択肢に加えて表示する。
/// </summary>
public sealed class CompactTimePicker : UserControl
{
    private readonly ComboBox _hour = new() { MinWidth = 0 };
    private readonly ComboBox _minute = new() { MinWidth = 0 };
    private TimeSpan _time;
    private bool _updating;

    public CompactTimePicker()
    {
        foreach (var h in TimeChoices.Hours()) _hour.Items.Add(h.ToString("00"));
        RebuildMinuteItems(0);

        var colon = new TextBlock { Text = ":", VerticalAlignment = VerticalAlignment.Center };
        var grid = new Grid { ColumnSpacing = 4 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(colon, 1);
        Grid.SetColumn(_minute, 2);
        grid.Children.Add(_hour);
        grid.Children.Add(colon);
        grid.Children.Add(_minute);
        Content = grid;

        _hour.SelectionChanged += (_, _) => OnUserChanged();
        _minute.SelectionChanged += (_, _) => OnUserChanged();
        Time = TimeSpan.Zero;
    }

    /// <summary>画面の操作で時刻が変わったときに発生する(コードから <see cref="Time"/> を設定したときは発生しない)。</summary>
    public event EventHandler? TimeChanged;

    /// <summary>選択中の時刻(時と分のみ。秒は無視する)。</summary>
    public TimeSpan Time
    {
        get => _time;
        set
        {
            var t = new TimeSpan(Math.Clamp(value.Hours, 0, 23), Math.Clamp(value.Minutes, 0, 59), 0);
            _updating = true;
            try
            {
                _time = t;
                _hour.SelectedIndex = t.Hours;
                RebuildMinuteItems(t.Minutes);
                _minute.SelectedItem = t.Minutes.ToString("00");
            }
            finally { _updating = false; }
        }
    }

    /// <summary>分の選択肢(0, 5, 10, … 55)を作り直す。5 分刻みでない現在値があれば、その値も加える。</summary>
    private void RebuildMinuteItems(int current)
    {
        _minute.Items.Clear();
        foreach (var m in TimeChoices.Minutes(current)) _minute.Items.Add(m.ToString("00"));
    }

    private void OnUserChanged()
    {
        if (_updating) return;
        if (_hour.SelectedItem is not string h || _minute.SelectedItem is not string m) return;
        var t = new TimeSpan(int.Parse(h), int.Parse(m), 0);
        if (t == _time) return;
        _time = t;
        TimeChanged?.Invoke(this, EventArgs.Empty);
    }
}
