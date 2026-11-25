using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ToDo.App.Native;
using ToDo.App.ViewModels;
using ToDo.Core;
using ToDo.Data;
using Windows.Storage.Pickers;
using Windows.System;

namespace ToDo.App;

/// <summary>設定ダイアログ(常駐・通知の確認・ショートカット一覧・バックアップ/復元)。</summary>
public static class SettingsDialog
{
    public static async Task ShowAsync(Window window, XamlRoot xamlRoot)
    {
        var app = App.Current;

        var resident = new ToggleSwitch
        {
            Header = "常駐する",
            OnContent = "オン", OffContent = "オフ",
            IsOn = app.ResidentEnabled,
        };
        var residentHelp = Caption(
            "オンのとき: Windows にログインすると自動で起動してタスクトレイに常駐し、指定した日時にトースト通知を表示します。"
          + "ウィンドウを閉じてもタスクトレイに残ります(終了はトレイのアイコンを右クリック → 終了)。\n"
          + "オフのとき: 自動起動せず、ウィンドウを閉じるとアプリが終了します(アプリが起動していない間は通知されません)。");
        if (StartupRegistration.IsDevBuild)
            residentHelp.Text += "\n\n※ 開発用ビルドのため、Windows 起動時の自動起動は登録されません。";

        // 起動時に開く画面(D-022)
        var settings = App.Services.GetRequiredService<TodoService>();
        var startupModes = new (string Label, StartupMode Mode)[]
        {
            ("最後に開いていた画面", StartupMode.Last), ("今日", StartupMode.Today), ("すべて", StartupMode.All),
        };
        var currentMode = StartupViewRules.ParseMode(await settings.GetSettingAsync(SettingKeys.StartupView, "last"));
        var startup = new ComboBox
        {
            Header = "起動時に開く画面", MinWidth = 260,
            ItemsSource = startupModes.Select(m => m.Label).ToList(),
            SelectedIndex = Array.FindIndex(startupModes, m => m.Mode == currentMode),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(startup, "起動時に開く画面");

        // テーマ(M12。D-028): 選ぶとすぐに反映し、設定へ保存する。アクセント色は次回の起動から
        var main = window as MainWindow;
        var modeCombo = new ComboBox
        {
            Header = "テーマ", MinWidth = 260,
            ItemsSource = ThemeRules.Modes.Select(ThemeRules.ModeLabel).ToList(),
            SelectedIndex = main == null ? 0 : ThemeRules.Modes.ToList().IndexOf(main.ThemeModeValue),
        };
        var presetCombo = new ComboBox
        {
            Header = "配色", MinWidth = 260,
            ItemsSource = ThemeRules.Presets.Select(ThemeRules.PresetLabel).ToList(),
            SelectedIndex = main == null ? 0 : ThemeRules.Presets.ToList().IndexOf(main.ThemePresetValue),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(modeCombo, "テーマ");
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(presetCombo, "配色");
        var themeHelp = Caption("選ぶとすぐに反映されます。アクセント色(選択やボタンの色)は、次回の起動から変わります。");
        async void ThemeChanged()
        {
            if (main == null || modeCombo.SelectedIndex < 0 || presetCombo.SelectedIndex < 0) return;
            var mode = ThemeRules.Modes[modeCombo.SelectedIndex];
            var preset = ThemeRules.Presets[presetCombo.SelectedIndex];
            if (mode == main.ThemeModeValue && preset == main.ThemePresetValue) return;
            main.ApplyTheme(mode, preset);
            await main.VM.SaveThemeAsync(mode, preset);
        }
        modeCombo.SelectionChanged += (_, _) => ThemeChanged();
        presetCombo.SelectionChanged += (_, _) => ThemeChanged();

        // 画面の密度(D-034): 選ぶと保存する。コントロールの大きさは起動時に決まるため、反映は次回の起動から
        var densityNow = main == null ? DensityRules.Default : await main.VM.LoadDensityAsync();
        var densityCombo = new ComboBox
        {
            Header = "画面の密度", MinWidth = 260,
            ItemsSource = DensityRules.Choices.Select(DensityRules.Label).ToList(),
            SelectedIndex = DensityRules.Choices.ToList().IndexOf(densityNow),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(densityCombo, "画面の密度");
        var densityHelp = Caption("コンパクトにすると、ボタンや入力欄などの高さと余白が小さくなり、一度に多く表示できます。変更は、次回の起動から反映されます。");
        densityCombo.SelectionChanged += async (_, _) =>
        {
            if (main == null || densityCombo.SelectedIndex < 0) return;
            var density = DensityRules.Choices[densityCombo.SelectedIndex];
            if (density == densityNow) return;
            densityNow = density;
            await main.VM.SaveDensityAsync(density);
        };

        // 週の開始曜日(M16-1。D-031): 選ぶとすぐに反映し、設定へ保存する
        var weekStartCombo = new ComboBox
        {
            Header = "週の開始曜日", MinWidth = 260,
            ItemsSource = WeekStartRules.Choices.Select(WeekStartRules.Label).ToList(),
            SelectedIndex = WeekStartRules.Choices.ToList().IndexOf(UiSettings.WeekStart),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(weekStartCombo, "週の開始曜日");
        var weekStartHelp = Caption("日付の選択(期限・通知日・繰り返しの終了日)と、繰り返し(毎週)の曜日の並びに使います。繰り返しの日付の計算は変わりません。");
        weekStartCombo.SelectionChanged += async (_, _) =>
        {
            if (weekStartCombo.SelectedIndex < 0) return;
            var start = WeekStartRules.Choices[weekStartCombo.SelectedIndex];
            if (start == UiSettings.WeekStart) return;
            UiSettings.WeekStart = start;
            main?.ApplyWeekStart();
            if (main != null)
            {
                await main.VM.SaveWeekStartAsync(start);
                await main.VM.RefreshReviewAsync();      // 「ふりかえり」を開いていれば、行の並びを変える
            }
        };

        // ヒートマップの表示期間(M16-3。D-031): 選ぶとすぐに反映し、設定へ保存する
        var monthsCombo = new ComboBox
        {
            Header = "ヒートマップの表示期間", MinWidth = 260,
            ItemsSource = HeatmapRules.MonthChoices.Select(HeatmapRules.MonthsLabel).ToList(),
            SelectedIndex = HeatmapRules.MonthChoices.ToList().IndexOf(UiSettings.HeatmapMonths),
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(monthsCombo, "ヒートマップの表示期間");
        var monthsHelp = Caption("「ふりかえり」のヒートマップに表示する期間です(今日から過去へ。予定作業数は今日から先の 4 週間も表示します)。");
        monthsCombo.SelectionChanged += async (_, _) =>
        {
            if (monthsCombo.SelectedIndex < 0) return;
            var months = HeatmapRules.MonthChoices[monthsCombo.SelectedIndex];
            if (months == UiSettings.HeatmapMonths) return;
            UiSettings.HeatmapMonths = months;
            if (main != null)
            {
                await main.VM.SaveHeatmapMonthsAsync(months);
                await main.VM.RefreshReviewAsync();
            }
        };

        var toastState = new TextBlock
        {
            Text = app.ToastAvailable
                ? "トースト通知: 利用できます。"
                : "トースト通知: 利用できません(この環境では通知の登録に失敗しました。ログを確認してください)。",
            TextWrapping = TextWrapping.Wrap,
        };
        var test = new Button { Content = "テスト通知を送る", IsEnabled = app.ToastAvailable };
        test.Click += (_, _) => app.SendTestToast();

        var shortcuts = BuildShortcutsEditor(window as MainWindow);

        var backupHelp = Caption(
            "下のボタンで、すべてのデータ(タスク・設定・添付ファイル)を ZIP に保存、または ZIP から復元できます。"
          + "復元すると現在のデータはすべて置き換えられます(復元の直前の状態は自動でバックアップされます)。");

        var content = new StackPanel { Spacing = 12, Margin = new Thickness(0, 0, 16, 0) };   // 右の余白: スクロールバーと重ならないように。幅は固定しない(最小 360 DIP のウィンドウに収める)
        content.Children.Add(resident);
        content.Children.Add(residentHelp);
        content.Children.Add(Separator());
        content.Children.Add(startup);
        content.Children.Add(Separator());
        content.Children.Add(modeCombo);
        content.Children.Add(presetCombo);
        content.Children.Add(themeHelp);
        content.Children.Add(Separator());
        content.Children.Add(densityCombo);
        content.Children.Add(densityHelp);
        content.Children.Add(Separator());
        content.Children.Add(weekStartCombo);
        content.Children.Add(weekStartHelp);
        content.Children.Add(Separator());
        content.Children.Add(monthsCombo);
        content.Children.Add(monthsHelp);
        content.Children.Add(Separator());
        content.Children.Add(toastState);
        content.Children.Add(test);
        content.Children.Add(Separator());
        content.Children.Add(new TextBlock { Text = "ショートカットキー(クリックしてキーを押すと変更できます)", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        content.Children.Add(shortcuts);
        content.Children.Add(Separator());
        content.Children.Add(new TextBlock { Text = "バックアップ / 復元", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        content.Children.Add(backupHelp);

        // バックアップ / 復元のボタンは、ダイアログ下部のボタン(3 つ並ぶと狭い幅で文字が切れる)ではなく、本文に置く。
        // ContentDialog は同時に 1 つしか開けないため、押したらダイアログを閉じてから操作を始める(action に覚えておく)
        ContentDialog? dialog = null;
        string? action = null;
        Button BackupButton(string text, string name, string act)
        {
            var b = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Stretch };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(b, name);
            b.Click += (_, _) => { action = act; dialog?.Hide(); };
            return b;
        }
        content.Children.Add(BackupButton("バックアップを作成…", "バックアップを作成", "export"));
        content.Children.Add(BackupButton("バックアップから復元…", "バックアップから復元", "restore"));
        content.Children.Add(Caption($"ToDo v{AppInfo.VersionText}\nデータの保存先: {AppPaths.DataDirectory}"));

        dialog = new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = "設定",
            Content = new ScrollViewer { Content = content, MaxHeight = DialogLayout.MaxContentHeight(xamlRoot, 560), VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            CloseButtonText = "閉じる",
            XamlRoot = xamlRoot,
        };
        await dialog.ShowAsync();

        // 閉じたときに設定の変更を反映する
        if (startup.SelectedIndex >= 0 && startupModes[startup.SelectedIndex].Mode != currentMode)
            await settings.SetSettingAsync(SettingKeys.StartupView, StartupViewRules.ModeToString(startupModes[startup.SelectedIndex].Mode));
        if (resident.IsOn != app.ResidentEnabled) await app.SetResidentAsync(resident.IsOn);

        // ContentDialog は同時に 1 つしか開けないため、ダイアログを閉じてからバックアップ/復元の操作を始める
        if (action == "export") await ExportAsync(window, xamlRoot);
        else if (action == "restore") await RestoreAsync(window, xamlRoot);
    }

    // ───────── ショートカットの割り当て(D-022) ─────────

    private static readonly VirtualKey[] ModifierKeys =
    {
        VirtualKey.Control, VirtualKey.LeftControl, VirtualKey.RightControl, VirtualKey.Shift, VirtualKey.LeftShift,
        VirtualKey.RightShift, VirtualKey.Menu, VirtualKey.LeftMenu, VirtualKey.RightMenu, VirtualKey.LeftWindows, VirtualKey.RightWindows,
    };

    private static bool IsDown(VirtualKey k) =>
        Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    /// <summary>
    /// コマンドごとに「現在のキー」ボタンと「既定に戻す」ボタンを並べる。キーのボタンを押してから割り当てたいキーを押す。
    /// 変更は検証(予約キー・場所に合わない・重複)に通ったものだけを、その場で保存して反映する。
    /// </summary>
    private static UIElement BuildShortcutsEditor(MainWindow? main)
    {
        var panel = new StackPanel { Spacing = 6 };
        if (main == null) return panel;

        var working = new Dictionary<ShortcutCommand, KeyChord>(main.Shortcuts);
        // 拒否の理由は、キー一覧の一番下ではなく、そのキーの行のすぐ下に出す(一覧の途中の行だと、一番下は画面外になって見えないため)
        TextBlock NewErrorText() => new()
        {
            TextWrapping = TextWrapping.Wrap, FontSize = 12,
            Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.IndianRed),
            Visibility = Visibility.Collapsed,
        };
        var rowErrors = new Dictionary<ShortcutCommand, TextBlock>();
        var generalError = NewErrorText();   // 保存の失敗など、特定のキーに結び付かないもの
        var buttons = new Dictionary<ShortcutCommand, Button>();
        ShortcutCommand? capturing = null;

        void Refresh(ShortcutCommand command)
        {
            var isDefault = working[command] == ShortcutRules.DefinitionOf(command).Default;
            buttons[command].Content = capturing == command ? "キーを押してください…" : working[command].ToString();
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(buttons[command],
                $"{ShortcutRules.DefinitionOf(command).Label}のキー: {working[command]}");
            if (buttons[command].Tag is Button reset) reset.IsEnabled = !isDefault;
        }

        // command のキーの行に理由を出す(null なら、すべての理由を消す)
        void ShowError(ShortcutCommand? command, string? message)
        {
            foreach (var t in rowErrors.Values) t.Visibility = Visibility.Collapsed;
            generalError.Visibility = Visibility.Collapsed;
            if (message == null) return;
            var target = command is { } c && rowErrors.TryGetValue(c, out var rowText) ? rowText : generalError;
            target.Text = message;
            target.Visibility = Visibility.Visible;
            target.UpdateLayout();         // 表示にした直後はまだ大きさが決まっておらず、下で動かせないため、先にレイアウトを確定する
            target.StartBringIntoView();   // 一覧がスクロールされていても、理由が見える位置まで動かす
        }
        async Task Commit()
        {
            try { await main.SetShortcutsAsync(working); }
            catch (Exception ex) { AppLog.Error("Shortcuts.Save", ex); ShowError(null, "ショートカットを保存できませんでした。"); }
        }

        foreach (var def in ShortcutRules.Definitions)
        {
            var command = def.Command;
            var key = new Button { MinWidth = 150, HorizontalContentAlignment = HorizontalAlignment.Center };
            var reset = new Button { Content = "既定", Padding = new Thickness(8, 4, 8, 4) };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(reset, $"{def.Label}を既定のキーに戻す");
            key.Tag = reset;
            buttons[command] = key;

            key.Click += (_, _) =>
            {
                var previous = capturing;
                capturing = command;
                ShowError(null, null);
                if (previous is { } p && p != command) Refresh(p);
                Refresh(command);
                key.Focus(FocusState.Programmatic);
            };
            key.LostFocus += (_, _) =>
            {
                if (capturing != command) return;
                capturing = null;
                Refresh(command);
            };
            // Space/Enter でボタンが押された扱いになるのを防ぐ
            key.PreviewKeyUp += (_, e) => { if (capturing == command) e.Handled = true; };
            key.PreviewKeyDown += async (_, e) =>
            {
                if (capturing != command) return;
                e.Handled = true;
                if (ModifierKeys.Contains(e.Key)) return;                                    // 修飾キーだけでは確定しない
                if (e.Key == VirtualKey.Escape && !IsDown(VirtualKey.Control) && !IsDown(VirtualKey.Menu) && !IsDown(VirtualKey.Shift))
                {
                    capturing = null;                                                        // Esc は取り消し
                    Refresh(command);
                    return;
                }

                var chord = new KeyChord((int)e.Key, IsDown(VirtualKey.Control), IsDown(VirtualKey.Shift), IsDown(VirtualKey.Menu));
                capturing = null;
                if (ShortcutRules.Validate(command, chord, working) is { } problem)
                {
                    ShowError(command, problem);
                    Refresh(command);
                    return;
                }
                working[command] = chord;
                ShowError(null, null);
                Refresh(command);
                await Commit();
            };
            reset.Click += async (_, _) =>
            {
                var defaultChord = ShortcutRules.DefinitionOf(command).Default;
                if (ShortcutRules.Validate(command, defaultChord, working) is { } problem)
                {
                    ShowError(command, problem);   // 既定のキーを別のコマンドが使っている
                    return;
                }
                working[command] = defaultChord;
                ShowError(null, null);
                Refresh(command);
                await Commit();
            };

            var row = new Grid { ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.Children.Add(new TextBlock { Text = def.Label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(key, 1); row.Children.Add(key);
            Grid.SetColumn(reset, 2); row.Children.Add(reset);
            var errorText = NewErrorText();
            rowErrors[command] = errorText;
            var rowPanel = new StackPanel { Spacing = 2 };
            rowPanel.Children.Add(row);
            rowPanel.Children.Add(errorText);
            panel.Children.Add(rowPanel);
            Refresh(command);
        }

        var resetAll = new Button { Content = "すべて既定に戻す", HorizontalAlignment = HorizontalAlignment.Right };
        resetAll.Click += async (_, _) =>
        {
            capturing = null;
            foreach (var (c, chord) in ShortcutRules.Defaults()) working[c] = chord;
            ShowError(null, null);
            foreach (var c in buttons.Keys) Refresh(c);
            await Commit();
        };
        panel.Children.Add(generalError);
        panel.Children.Add(resetAll);
        panel.Children.Add(Caption("Shift+F10 / メニューキー: 右クリックメニュー(移動・削除・ステータス変更など。変更できません)\n"
          + "割り当てできないキー: Ctrl+C/X/A/Z/Y(入力欄の標準操作)・Alt+F4・Tab・Enter など。"));
        return panel;
    }

    // ───────── バックアップ / 復元 ─────────

    private static async Task ExportAsync(Window window, XamlRoot xamlRoot)
    {
        var picker = new FileSavePicker { SuggestedFileName = $"todo-backup-{DateTime.Now:yyyyMMdd-HHmmss}" };
        picker.FileTypeChoices.Add("ToDo バックアップ", new List<string> { ".zip" });
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));
        var file = await picker.PickSaveFileAsync();
        if (file == null) return;

        try
        {
            var info = await App.Services.GetRequiredService<BackupService>().ExportAsync(file.Path);
            await Message(xamlRoot, "バックアップを作成しました",
                $"{file.Path}\n\nタスク {info.TaskCount} 件、添付ファイル {info.AttachmentCount} 件");
        }
        catch (Exception ex) when (ex is BackupException or IOException or UnauthorizedAccessException)
        {
            AppLog.Error("Backup.Export", ex);
            await Message(xamlRoot, "バックアップを作成できませんでした", ex.Message);
        }
    }

    private static async Task RestoreAsync(Window window, XamlRoot xamlRoot)
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".zip");
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(window));
        var file = await picker.PickSingleFileAsync();
        if (file == null) return;

        var backup = App.Services.GetRequiredService<BackupService>();
        try
        {
            var info = backup.ReadInfo(file.Path);
            var created = info.CreatedUtc.ToLocalTime().ToString("yyyy/M/d HH:mm", CultureInfo.GetCultureInfo("ja-JP"));
            var confirm = await new ContentDialog
            {
                RequestedTheme = UiColors.Theme,
                Title = "バックアップから復元しますか?",
                Content = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Text = $"{file.Name}\n作成: {created}(ToDo v{info.AppVersion})\nタスク {info.TaskCount} 件、添付ファイル {info.AttachmentCount} 件\n\n"
                         + "現在のデータはすべて、このバックアップの内容に置き換えられます。\n"
                         + $"復元の直前の状態は自動でバックアップされます({AppPaths.BackupsDirectory})。",
                },
                PrimaryButtonText = "復元する",
                CloseButtonText = "キャンセル",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = xamlRoot,
            }.ShowAsync();
            if (confirm != ContentDialogResult.Primary) return;

            var restored = await backup.RestoreAsync(file.Path, AppPaths.BackupsDirectory);
            await App.Services.GetRequiredService<MainViewModel>().ReloadAfterRestoreAsync();
            await Message(xamlRoot, "復元しました", $"タスク {restored.TaskCount} 件、添付ファイル {restored.AttachmentCount} 件を復元しました。");
        }
        catch (Exception ex) when (ex is BackupException or IOException or UnauthorizedAccessException)
        {
            AppLog.Error("Backup.Restore", ex);
            await Message(xamlRoot, "復元できませんでした", ex.Message + "\n\n現在のデータは変更されていません(失敗が書き戻しの途中だった場合は、自動バックアップから復元できます)。");
        }
    }

    // ───────── 部品 ─────────

    private static TextBlock Caption(string text) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
    };

    private static Border Separator() => new()
    {
        Height = 1, Opacity = 0.2,
        Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Gray),
    };

    private static async Task Message(XamlRoot xamlRoot, string title, string text) =>
        await new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
            CloseButtonText = "OK", XamlRoot = xamlRoot,
        }.ShowAsync();
}
