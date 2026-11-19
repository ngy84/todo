using Microsoft.UI.Xaml;

namespace ToDo.App;

/// <summary>ウィンドウ(タイトルバー・タスクバー)のアイコン。</summary>
public sealed partial class MainWindow
{
    private void SetWindowIcon()
    {
        try
        {
            var icon = Path.Combine(AppContext.BaseDirectory, "Assets", "todo-icon.ico");
            if (File.Exists(icon)) AppWindow.SetIcon(icon);
        }
        catch (Exception ex)
        {
            // アイコンが設定できなくても動作に影響しない
            AppLog.Error("SetWindowIcon", ex);
        }
    }
}
