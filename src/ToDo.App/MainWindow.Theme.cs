using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using ToDo.App.ViewModels;
using ToDo.Core;

namespace ToDo.App;

/// <summary>
/// テーマ(モード + 配色プリセット。M12。D-028)の適用。
/// モードは <c>Root.RequestedTheme</c>、背景・ペインの色はプリセットの色を直接設定する(スタンダードは元の見た目に戻す)。
/// アクセント色は Application のリソースで、起動時にだけ設定できる(<see cref="ThemeManager"/>)ので、変更は次回起動時に反映される。
/// 行のホバーの色はシステムの半透明の強調をそのまま使うため、「…」のフェードの色(<c>ConfigureFadeBrushes</c>)と必ず一致する。
/// </summary>
public sealed partial class MainWindow
{
    private ThemeMode _themeMode = ThemeMode.System;
    private ThemePreset _themePreset = ThemePreset.White;
    private ThemeColors? _theme;
    private Brush? _overlayBrush;                 // 全面オーバーレイ(狭い幅の左ナビ・詳細)の背景。スタンダード以外はプリセットの背景
    internal bool ThemeApplied { get; private set; }

    internal ThemeMode ThemeModeValue => _themeMode;
    internal ThemePreset ThemePresetValue => _themePreset;

    /// <summary>ライト / ダークのうち、いま使うほう(モードがシステムなら、システムの設定)。</summary>
    internal bool SystemIsDark() => Root.ActualTheme == ElementTheme.Dark;   // モードがシステムのとき、Root.RequestedTheme は Default で、ActualTheme がシステムの設定に従う

    /// <summary>テーマを適用する(設定画面の選択で即時、起動時にも呼ぶ)。保存は呼び出し側。</summary>
    internal void ApplyTheme(ThemeMode mode, ThemePreset preset)
    {
        _themeMode = mode;
        _themePreset = preset;
        Root.RequestedTheme = mode switch
        {
            ThemeMode.Light => ElementTheme.Light,
            ThemeMode.Dark => ElementTheme.Dark,
            _ => ElementTheme.Default,
        };

        var dark = ThemeRules.IsDark(mode, SystemIsDark());
        _theme = ThemeRules.Resolve(preset, dark);
        // コードで取るブラシ・ダイアログのテーマは、システムではなく、いまの(ライト/ダークの)テーマに合わせる
        UiColors.Theme = dark ? ElementTheme.Dark : ElementTheme.Light;

        // スタンダードも含め、すべてのプリセットで背景・ペインの色を明示する(ThemeResource のブラシは、ライトで解決されたものが残って、
        // ダークのモードで左ペインが灰色になる/背景を塗らないと下地の白が出て文字が読めなくなる)
        var page = UiColors.Brush(_theme.Page);
        var layer = UiColors.Brush(_theme.Layer);
        Root.Background = page;
        NavFull.Background = layer;
        NavRail.Background = layer;
        DetailScroll.Background = layer;
        _overlayBrush = page;
        ThemeApplied = true;

        // レイアウトが覚えている「元の背景」を、いまの色に合わせる(重ね表示から戻したときに使う)
        _navFullBackground = NavFull.Background;
        _detailBackground = DetailScroll.Background;

        ApplyTitleBarTheme();
        ConfigureFadeBrushes();
        ApplyPaneLayout();
        RebuildBoard();     // かんばんの見出し・カードの枠線は、作るときの色なので作り直す
        RedrawProgressForTheme();   // リング・棒・ヒートマップの色も、作るときのテーマの色なので描き直す
    }

    // ───────── 週の開始曜日(M16-1。D-031) ─────────

    /// <summary>週の開始曜日(<see cref="UiSettings.WeekStart"/>)を、詳細ペインの日付ピッカー(期限・通知日)に反映する。</summary>
    internal void ApplyWeekStart()
    {
        DuePicker.FirstDayOfWeek = UiSettings.WeekStartForPicker;
        StartPicker.FirstDayOfWeek = UiSettings.WeekStartForPicker;
        NotifyDatePicker.FirstDayOfWeek = UiSettings.WeekStartForPicker;
        GanttPanel.Redraw();       // ガントの週の目盛りも、週の開始曜日に合わせる
    }

    // ───────── グループの色 ─────────

    private async void GroupColor_Click(object sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { IsGroup: true, IsInbox: false } g) await Safe(() => ChangeGroupColorAsync(g));
    }

    /// <summary>グループの色を、選択肢(<see cref="GroupColorRules.Palette"/>)から選ぶ。左ペインのグループ行の色丸に使う。</summary>
    private async Task ChangeGroupColorAsync(NavNode group)
    {
        var palette = GroupColorRules.Palette;
        var grid = new GridView { SelectionMode = ListViewSelectionMode.Single, MaxWidth = 300 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(grid, "グループの色");
        foreach (var (name, hex) in palette)
        {
            var chip = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = UiColors.Brush(hex) };
            ToolTipService.SetToolTip(chip, name);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(chip, name);
            grid.Items.Add(chip);
        }
        grid.SelectedIndex = palette.ToList().FindIndex(p => string.Equals(p.Hex, group.Color, StringComparison.OrdinalIgnoreCase));

        var dlg = new ContentDialog
        {
            Title = $"「{group.Name}」の色", Content = grid, RequestedTheme = UiColors.Theme, PrimaryButtonText = "OK", CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = Root.XamlRoot,
        };
        if (await dlg.ShowAsync() != ContentDialogResult.Primary || grid.SelectedIndex < 0) return;
        await VM.SetGroupColorAsync(group.Id, palette[grid.SelectedIndex].Hex);
    }
}
