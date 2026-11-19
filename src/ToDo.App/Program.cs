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
    private const string InstanceKey = "ToDo.Main";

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
