using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ToDo.App.Native;
using ToDo.App.ViewModels;
using ToDo.Core;
using ToDo.Data;
using Windows.Storage.Pickers;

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

        var toastState = new TextBlock
        {
            Text = app.ToastAvailable
                ? "トースト通知: 利用できます。"
                : "トースト通知: 利用できません(この環境では通知の登録に失敗しました。ログを確認してください)。",
            TextWrapping = TextWrapping.Wrap,
        };
        var test = new Button { Content = "テスト通知を送る", IsEnabled = app.ToastAvailable };
        test.Click += (_, _) => app.SendTestToast();

        var shortcuts = Caption(
            "Ctrl+N: 新しいタスク(追加欄へ移動)\n"
          + "Ctrl+F: 検索\n"
          + "Ctrl+V: 添付(入力欄以外で、クリップボードのファイル・画像)\n"
          + "Delete: 選択中のタスクを削除(一覧にフォーカスがあるとき)\n"
          + "Space: 選択中のタスクの完了/未完了(一覧にフォーカスがあるとき)\n"
          + "Shift+F10 / メニューキー: 右クリックメニュー(移動・削除・ステータス変更など)");

        var backupHelp = Caption(
            "下のボタンで、すべてのデータ(タスク・設定・添付ファイル)を ZIP に保存、または ZIP から復元できます。"
          + "復元すると現在のデータはすべて置き換えられます(復元の直前の状態は自動でバックアップされます)。");

        var content = new StackPanel { Spacing = 12, MinWidth = 460 };
        content.Children.Add(resident);
        content.Children.Add(residentHelp);
        content.Children.Add(Separator());
        content.Children.Add(startup);
        content.Children.Add(Separator());
        content.Children.Add(toastState);
        content.Children.Add(test);
        content.Children.Add(Separator());
        content.Children.Add(new TextBlock { Text = "ショートカットキー", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        content.Children.Add(shortcuts);
        content.Children.Add(Separator());
        content.Children.Add(new TextBlock { Text = "バックアップ / 復元", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
        content.Children.Add(backupHelp);
        content.Children.Add(Caption($"ToDo v{AppInfo.VersionText}\nデータの保存先: {AppPaths.DataDirectory}"));

        var result = await new ContentDialog
        {
            Title = "設定",
            Content = new ScrollViewer { Content = content, MaxHeight = 560, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            PrimaryButtonText = "バックアップを作成…",
            SecondaryButtonText = "バックアップから復元…",
            CloseButtonText = "閉じる",
            XamlRoot = xamlRoot,
        }.ShowAsync();

        // 閉じたときに設定の変更を反映する
        if (startup.SelectedIndex >= 0 && startupModes[startup.SelectedIndex].Mode != currentMode)
            await settings.SetSettingAsync(SettingKeys.StartupView, StartupViewRules.ModeToString(startupModes[startup.SelectedIndex].Mode));
        if (resident.IsOn != app.ResidentEnabled) await app.SetResidentAsync(resident.IsOn);

        // ContentDialog は同時に 1 つしか開けないため、ダイアログを閉じてからバックアップ/復元の操作を始める
        if (result == ContentDialogResult.Primary) await ExportAsync(window, xamlRoot);
        else if (result == ContentDialogResult.Secondary) await RestoreAsync(window, xamlRoot);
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
            Title = title,
            Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
            CloseButtonText = "OK", XamlRoot = xamlRoot,
        }.ShowAsync();
}
