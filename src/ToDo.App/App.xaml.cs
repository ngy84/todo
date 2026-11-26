using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.AppNotifications;
using ToDo.App.Native;
using ToDo.App.Notifications;
using ToDo.App.ViewModels;
using ToDo.Data;

namespace ToDo.App;

public partial class App : Application
{
    private MainWindow? _window;
    private DispatcherQueue? _dispatcher;
    private readonly ToastService _toast = new();
    private NotificationHost? _host;
    private TrayIcon? _tray;
    private bool _exiting;
    private bool _resident = true;

    public static IServiceProvider Services { get; private set; } = null!;

    private static App? s_current;

    /// <summary>実行中の App(他スレッドからの転送起動でも参照できるよう、コンストラクターで保持する)。</summary>
    public static new App Current => s_current ?? (App)Application.Current;

    /// <summary>トースト通知を使える状態か(登録に失敗した環境では false)。</summary>
    public bool ToastAvailable => _toast.IsAvailable;

    /// <summary>常駐設定(自動起動 + トレイ常駐 + 閉じてもトレイに残る)。</summary>
    public bool ResidentEnabled => _resident;

    public App()
    {
        InitializeComponent();
        s_current = this;
        // 常駐アプリが一時的なエラーで終了しないよう、記録したうえで処理を継続する
        UnhandledException += (_, e) =>
        {
            AppLog.Error("UnhandledException", e.Exception);
            e.Handled = true;
        };
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        Services = BuildServices();
        try { InitializeDatabase(); }
        catch (Exception ex)
        {
            // マイグレーションなどに失敗したら、クラッシュではなくメッセージを出して終了する(退避した todo.db.bak は残る)
            AppLog.Error("InitializeDatabase", ex);
            WindowNative.ShowFatalError("ToDo",
                "データベースを開けませんでした。\n\n" +
                "更新の前に退避したバックアップ(todo.db.bak)がデータフォルダにあれば、todo.db と置き換えると元に戻せます。\n" +
                $"データフォルダ: {AppPaths.DataDirectory}");
            Environment.Exit(1);
            return;
        }
        _dispatcher = DispatcherQueue.GetForCurrentThread();

        var svc = Services.GetRequiredService<TodoService>();
        var vm = Services.GetRequiredService<MainViewModel>();
        _resident = svc.GetBoolSettingAsync(SettingKeys.Resident, true).GetAwaiter().GetResult();

        // テーマ(M12): アクセント色はコントロールが作られる前に設定する。背景・モードはウィンドウの生成後に適用する
        var theme = vm.LoadThemeAsync().GetAwaiter().GetResult();
        ThemeManager.ApplyAccent(theme.Preset);
        ThemeManager.ApplyDensity(vm.LoadDensityAsync().GetAwaiter().GetResult());   // 画面の密度(D-034)

        UiSettings.WeekStart = vm.LoadWeekStartAsync().GetAwaiter().GetResult();   // 週の開始曜日(M16-1)
        UiSettings.HeatmapMonths = vm.LoadHeatmapMonthsAsync().GetAwaiter().GetResult();   // ヒートマップの表示期間(M16-3)

        _window = new MainWindow(vm);
        _window.ApplyTheme(theme.Mode, theme.Preset);
        _window.ApplyWeekStart();
        _window.AppWindow.Closing += OnWindowClosing;

        // 通知: トーストの操作を受け付け、スケジューラを開始する
        _toast.ActionInvoked += action => RunOnUi(() => HandleActionAsync(action));
        _toast.Initialize();
        _host = new NotificationHost(svc, _toast)
        {
            DataChanged = () => vm.LoadAsync(),
            OpenRequested = OpenAsync,
        };
        vm.NotifyScheduleChanged += () => _host.Wake();
        ApplyResident(_resident);
        _host.Start();

        var launchAction = GetLaunchToastAction();
        var background = IsStartupTaskLaunch() || Environment.GetCommandLineArgs()
            .Any(a => string.Equals(a, StartupRegistration.BackgroundArg, StringComparison.OrdinalIgnoreCase));

        if (launchAction != null)
            _ = HandleLaunchActionAsync(launchAction);           // トーストの操作で起動された
        else if (!background || !_resident)
            ShowWindow();                                        // 通常起動(トレイが無ければ背景起動でも表示する)
    }

    // ───────── ウィンドウ・常駐 ─────────

    public void ShowWindow()
    {
        if (_window != null) WindowNative.Bring(_window);
    }

    private void OnWindowClosing(Microsoft.UI.Windowing.AppWindow sender, Microsoft.UI.Windowing.AppWindowClosingEventArgs args)
    {
        // 常駐中は閉じるボタンでトレイへ格納する(終了はトレイのメニューから)
        if (_resident && !_exiting && _window != null)
        {
            args.Cancel = true;
            WindowNative.HideToTray(_window);
        }
    }

    /// <summary>常駐設定を変更して反映する(設定画面から)。</summary>
    public async Task SetResidentAsync(bool enabled)
    {
        await Services.GetRequiredService<TodoService>().SetBoolSettingAsync(SettingKeys.Resident, enabled);
        ApplyResident(enabled);
    }

    private void ApplyResident(bool enabled)
    {
        _resident = enabled;
        if (enabled)
        {
            if (_tray == null)
            {
                _tray = new TrayIcon("ToDo");
                _tray.OpenRequested += () => RunOnUi(() => { ShowWindow(); return Task.CompletedTask; });
                _tray.ExitRequested += () => RunOnUi(() => { ExitApplication(); return Task.CompletedTask; });
            }
            _tray.Show();
        }
        else
        {
            _tray?.Hide();
            // 非表示のまま常駐をやめるとウィンドウに到達できなくなるため、表示しておく
            ShowWindow();
        }
        StartupRegistration.Apply(enabled);
    }

    public void ExitApplication()
    {
        _exiting = true;
        _host?.Stop();
        _tray?.Dispose();
        _toast.Unregister();
        _window?.Close();
        Exit();
    }

    // ───────── 通知の操作 ─────────

    public void SendTestToast() => _toast.ShowTest();

    private async Task HandleActionAsync(ToastAction action)
    {
        if (_host == null) return;
        if (action.Action == ToastAction.Open) await OpenAsync(action.TaskId);
        else await _host.HandleActionAsync(action);
    }

    /// <summary>
    /// トーストの操作でアプリが起動された場合の処理。「開く」以外(完了・スヌーズ)は画面を出さずに処理し、
    /// 常駐しない設定なら処理後に終了する(目に見えないまま居座らないように)。
    /// </summary>
    private async Task HandleLaunchActionAsync(ToastAction action)
    {
        await HandleActionAsync(action);
        if (action.Action != ToastAction.Open && !_resident) ExitApplication();
    }


    /// <summary>ウィンドウを前面に出し、指定のタスクを開く。</summary>
    private async Task OpenAsync(Guid? taskId)
    {
        ShowWindow();
        if (taskId is { } id)
            await Services.GetRequiredService<MainViewModel>().OpenTaskAsync(id);
    }

    /// <summary>MSIX の StartupTask(Windows ログオン時の自動起動)による起動か。</summary>
    private static bool IsStartupTaskLaunch()
    {
        try { return AppInstance.GetCurrent().GetActivatedEventArgs().Kind == ExtendedActivationKind.StartupTask; }
        catch (Exception ex)
        {
            AppLog.Error("IsStartupTaskLaunch", ex);
            return false;
        }
    }

    private static ToastAction? GetLaunchToastAction()
    {
        try
        {
            var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
            return ToActionOrNull(activation);
        }
        catch (Exception ex)
        {
            AppLog.Error("GetLaunchToastAction", ex);
            return null;
        }
    }

    private static ToastAction? ToActionOrNull(AppActivationArguments activation) =>
        activation.Kind == ExtendedActivationKind.AppNotification && activation.Data is AppNotificationActivatedEventArgs n
            ? ToastService.Parse(n.Arguments, n.UserInput)
            : null;

    /// <summary>2 つ目のインスタンスの起動(またはトーストのクリック)が、実行中のインスタンスへ転送されて届く。</summary>
    public static void OnRedirectedActivation(AppActivationArguments activation)
    {
        var app = Current;
        var action = ToActionOrNull(activation);
        app.RunOnUi(() => action != null ? app.HandleActionAsync(action) : OpenWindowAsync(app));

        static Task OpenWindowAsync(App a)
        {
            a.ShowWindow();
            return Task.CompletedTask;
        }
    }

    private void RunOnUi(Func<Task> action)
    {
        if (_dispatcher == null) return;
        _dispatcher.TryEnqueue(async () =>
        {
            try { await action(); }
            catch (Exception ex) { AppLog.Error("RunOnUi", ex); }
        });
    }

    // ───────── 初期化 ─────────

    private static IServiceProvider BuildServices()
    {
        var sc = new ServiceCollection();
        sc.AddDbContextFactory<TodoDbContext>(o => o.UseSqlite($"Data Source={AppPaths.DatabaseFile}"));
        sc.AddSingleton<TodoService>(p => new TodoService(
            p.GetRequiredService<IDbContextFactory<TodoDbContext>>(),
            attachments: new AttachmentStore(AppPaths.AttachmentsDirectory)));
        sc.AddSingleton<BackupService>(p =>
        {
            var factory = p.GetRequiredService<IDbContextFactory<TodoDbContext>>();
            return new BackupService(AppPaths.DatabaseFile, new AttachmentStore(AppPaths.AttachmentsDirectory),
                () => factory.CreateDbContext(), AppInfo.VersionText);
        });
        sc.AddSingleton<MainViewModel>();
        return sc.BuildServiceProvider();
    }

    /// <summary>マイグレーションを適用し、初回起動時は最初のグループを作成する。</summary>
    private static void InitializeDatabase()
    {
        Directory.CreateDirectory(AppPaths.DataDirectory);
        var factory = Services.GetRequiredService<IDbContextFactory<TodoDbContext>>();
        using (var db = factory.CreateDbContext())
        {
            // 失敗に備え、既存 DB は適用前に退避しておく(design.md 6 章)
            if (File.Exists(AppPaths.DatabaseFile) && db.Database.GetPendingMigrations().Any())
                File.Copy(AppPaths.DatabaseFile, AppPaths.DatabaseFile + ".bak", overwrite: true);
            db.Database.Migrate();
        }

        var svc = Services.GetRequiredService<TodoService>();
        if (!svc.GetGroupsAsync().GetAwaiter().GetResult().Any(g => !g.IsSystem))
            svc.CreateGroupAsync("マイタスク").GetAwaiter().GetResult();

        // 起動時に、DB に登録されていない添付ファイル(削除の取りこぼしなど)を整理する
        svc.PurgeOrphanAttachmentsAsync().GetAwaiter().GetResult();
    }
}
