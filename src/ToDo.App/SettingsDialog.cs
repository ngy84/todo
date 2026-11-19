using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ToDo.App.Native;

namespace ToDo.App;

/// <summary>設定ダイアログ(常駐・通知の確認)。</summary>
public static class SettingsDialog
{
    public static async Task ShowAsync(XamlRoot xamlRoot)
    {
        var app = App.Current;

        var resident = new ToggleSwitch
        {
            Header = "常駐する",
            OnContent = "オン", OffContent = "オフ",
            IsOn = app.ResidentEnabled,
        };
        var residentHelp = new TextBlock
        {
            Text = "オンのとき: Windows にログインすると自動で起動してタスクトレイに常駐し、指定した日時にトースト通知を表示します。"
                 + "ウィンドウを閉じてもタスクトレイに残ります(終了はトレイのアイコンを右クリック → 終了)。\n"
                 + "オフのとき: 自動起動せず、ウィンドウを閉じるとアプリが終了します(アプリが起動していない間は通知されません)。",
            TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.8,
        };
        if (StartupRegistration.IsDevBuild)
        {
            residentHelp.Text += "\n\n※ 開発用ビルドのため、Windows 起動時の自動起動は登録されません。";
        }

        var toastState = new TextBlock
        {
            Text = app.ToastAvailable
                ? "トースト通知: 利用できます。"
                : "トースト通知: 利用できません(この環境では通知の登録に失敗しました。ログを確認してください)。",
            TextWrapping = TextWrapping.Wrap,
        };
        var test = new Button { Content = "テスト通知を送る", IsEnabled = app.ToastAvailable };
        test.Click += (_, _) => app.SendTestToast();

        var content = new StackPanel { Spacing = 12, MinWidth = 440 };
        content.Children.Add(resident);
        content.Children.Add(residentHelp);
        content.Children.Add(new Border { Height = 1, Opacity = 0.2, Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Gray) });
        content.Children.Add(toastState);
        content.Children.Add(test);
        content.Children.Add(new TextBlock
        {
            Text = $"データの保存先: {AppPaths.DataDirectory}", TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7,
        });

        await new ContentDialog
        {
            Title = "設定", Content = content, CloseButtonText = "閉じる", XamlRoot = xamlRoot,
        }.ShowAsync();

        // 閉じたときに変更を反映する
        if (resident.IsOn != app.ResidentEnabled) await app.SetResidentAsync(resident.IsOn);
    }
}
