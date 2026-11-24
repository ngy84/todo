using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using ToDo.Core;

namespace ToDo.App;

/// <summary>
/// 今日の消化状況の部品(M13。D-030): 進捗リング(完了数 / 対象数)と直近 7 日の完了数の棒。
/// 「今日」ビューの見出しの下と「ふりかえり」ビューの両方に置く(M16。D-031)。自前描画。色はテーマのリソースを
/// <see cref="UiColors.ThemeBrush"/> で取り、テーマが変わったら <see cref="Redraw"/> で描き直す。
/// </summary>
public sealed class TodayProgressView : UserControl
{
    private const double BarAreaHeight = 36;
    private const double BarWidth = 26;

    private readonly Grid _root = new() { ColumnSpacing = 16, Padding = new Thickness(0, 4, 0, 2) };
    private readonly ProgressRing _ring = new() { IsIndeterminate = false, Minimum = 0, Maximum = 100, Value = 0, Width = 64, Height = 64 };
    private readonly TextBlock _ringText = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _caption = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _bars = new() { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Left };

    private TodayProgress _progress;
    private IReadOnlyList<DayCount> _daily = Array.Empty<DayCount>();
    private bool _hasData;

    public TodayProgressView()
    {
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var ringHost = new Grid { Width = 64, Height = 64, VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetAccessibilityView(_ring, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        AutomationProperties.SetAccessibilityView(_ringText, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        _ringText.Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"];
        _caption.Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"];
        ringHost.Children.Add(_ring);
        ringHost.Children.Add(_ringText);

        AutomationProperties.SetName(_bars, "直近 7 日の完了数");
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4 };
        right.Children.Add(_caption);
        right.Children.Add(_bars);
        Grid.SetColumn(right, 1);
        _root.Children.Add(ringHost);
        _root.Children.Add(right);
        AutomationProperties.SetName(_root, "今日の消化状況");
        Content = _root;
    }

    /// <summary>進捗と日別の完了数を受け取って描く。</summary>
    public void Render(TodayProgress progress, IReadOnlyList<DayCount> daily)
    {
        _progress = progress;
        _daily = daily;
        _hasData = true;
        Redraw();
    }

    /// <summary>最後に受け取った値で描き直す(テーマの変更時)。</summary>
    public void Redraw()
    {
        if (!_hasData) return;
        var p = _progress;
        var accent = UiColors.ThemeBrush("AccentFillColorDefaultBrush", _ring.Foreground);
        var track = UiColors.ThemeBrush("ControlStrongStrokeColorDefaultBrush", _ring.Background);
        var primary = UiColors.ThemeBrush("TextFillColorPrimaryBrush", _caption.Foreground);
        var secondary = UiColors.ThemeBrush("TextFillColorSecondaryBrush", _caption.Foreground);

        _ring.Value = p.Ratio * 100;
        _ring.Foreground = accent;
        _ring.Background = track;
        _ringText.Text = p.Label;
        _ringText.Foreground = primary;
        _caption.Text = p.Caption;
        _caption.Foreground = primary;
        AutomationProperties.SetName(_root, "今日の消化状況 " + p.Caption);

        var max = _daily.Count == 0 ? 0 : _daily.Max(d => d.Count);
        _bars.Children.Clear();
        for (var i = 0; i < _daily.Count; i++)
        {
            var d = _daily[i];
            var isToday = i == _daily.Count - 1;
            var height = TodayProgressRules.BarHeight(d.Count, max, BarAreaHeight);
            // 件数を棒の上(0 件は出さない)、曜日を下に小さく出す。0 件の日は細い線にする
            var count = new TextBlock
            {
                Text = d.Count > 0 ? d.Count.ToString() : " ", FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = secondary,
            };
            var bar = new Border
            {
                Height = height > 0 ? height : 2, Width = 14, CornerRadius = new CornerRadius(2),
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom,
                Background = d.Count > 0 ? accent : track, Opacity = d.Count > 0 ? (isToday ? 1.0 : 0.6) : 0.5,
            };
            var barArea = new Grid { Height = BarAreaHeight + 2 };
            barArea.Children.Add(bar);
            var label = new TextBlock
            {
                Text = WeekStartRules.ShortLabel(d.Date.DayOfWeek), FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center,
                Foreground = isToday ? primary : secondary,
                FontWeight = isToday ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal,
            };
            var col = new StackPanel { Width = BarWidth, Spacing = 0 };
            col.Children.Add(count);
            col.Children.Add(barArea);
            col.Children.Add(label);
            var tip = $"{d.Date:M/d}({WeekStartRules.ShortLabel(d.Date.DayOfWeek)}) 完了 {d.Count} 件" + (isToday ? "(今日)" : "");
            ToolTipService.SetToolTip(col, tip);
            AutomationProperties.SetName(col, tip);
            _bars.Children.Add(col);
        }
    }
}
