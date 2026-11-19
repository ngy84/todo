using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace ToDo.App;

/// <summary>
/// アプリのエントリポイント(XAML 生成の Main を無効化して自前で用意している)。
/// 単一インスタンス: 2 つ目の起動(自動起動後の手動起動、トーストのクリックなど)は実行中のインスタンスへ転送して終了する。
/// </summary>
public static class Program
{
    /// <summary>
    /// 単一インスタンスのキー。データフォルダを環境変数 TODO_DATA_DIR で変えている場合(検証用)は、
    /// そのフォルダごとに別のインスタンスとして扱い、通常の ToDo と互いに干渉しないようにする。
    /// </summary>
    private static readonly string InstanceKey = BuildInstanceKey();

    private static string BuildInstanceKey()
    {
        var dir = Environment.GetEnvironmentVariable("TODO_DATA_DIR");
        if (string.IsNullOrEmpty(dir)) return "ToDo.Main";
        var hash = System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(dir).ToLowerInvariant()));
        return "ToDo.Main." + Convert.ToHexString(hash, 0, 6);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        var instance = AppInstance.FindOrRegisterForKey(InstanceKey);
        if (!instance.IsCurrent)
        {
            Redirect(instance);
            return 0;
        }

        instance.Activated += (_, activation) => App.OnRedirectedActivation(activation);

        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
        return 0;
    }

    /// <summary>実行中のインスタンスへ起動情報を渡す(STA スレッドをブロックしないよう別スレッドで待つ)。</summary>
    private static void Redirect(AppInstance instance)
    {
        var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
        using var done = new ManualResetEventSlim(false);
        Task.Run(() =>
        {
            try { instance.RedirectActivationToAsync(activation).AsTask().Wait(); }
            finally { done.Set(); }
        });
        done.Wait();
    }
}
