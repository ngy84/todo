using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using ToDo.App.ViewModels;
using ToDo.Data;

namespace ToDo.App;

public partial class App : Application
{
    private Window? _window;

    public static IServiceProvider Services { get; private set; } = null!;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, e) => AppLog.Error("UnhandledException", e.Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        Services = BuildServices();
        InitializeDatabase();

        _window = new MainWindow(Services.GetRequiredService<MainViewModel>());
        _window.Activate();
    }

    private static IServiceProvider BuildServices()
    {
        var sc = new ServiceCollection();
        sc.AddDbContextFactory<TodoDbContext>(o => o.UseSqlite($"Data Source={AppPaths.DatabaseFile}"));
        sc.AddSingleton<TodoService>(p => new TodoService(p.GetRequiredService<IDbContextFactory<TodoDbContext>>()));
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
        if ((svc.GetGroupsAsync().GetAwaiter().GetResult()).Count == 0)
            svc.CreateGroupAsync("マイタスク").GetAwaiter().GetResult();
    }
}
