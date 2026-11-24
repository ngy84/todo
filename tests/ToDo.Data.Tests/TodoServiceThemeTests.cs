using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

/// <summary>v0.11.0: テーマの設定とグループの色(M12)。</summary>
public sealed class TodoServiceThemeTests : IDisposable
{
    private sealed class Factory : IDbContextFactory<TodoDbContext>
    {
        private readonly SqliteConnection _conn;
        public Factory(SqliteConnection conn) => _conn = conn;
        public TodoDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(_conn).Options);
    }

    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly TodoService _svc;

    public TodoServiceThemeTests()
    {
        _conn.Open();
        var factory = new Factory(_conn);
        using (var db = factory.CreateDbContext()) db.Database.Migrate();
        _svc = new TodoService(factory);
    }

    public void Dispose() => _conn.Dispose();

    [Fact]
    public async Task NewGroup_HasTheNeutralColor()
    {
        var g = await _svc.CreateGroupAsync("G");
        Assert.Equal(GroupColorRules.Neutral, g.Color);
    }

    [Fact]
    public async Task SetGroupColor_SavesNormalized_AndIsReturnedByGetGroups()
    {
        var g = await _svc.CreateGroupAsync("G");
        await _svc.SetGroupColorAsync(g.Id, "#d13438");
        Assert.Equal("#D13438", (await _svc.GetGroupsAsync()).Single().Color);
        await _svc.SetGroupColorAsync(g.Id, "2f7be0");
        Assert.Equal("#2F7BE0", (await _svc.GetGroupsAsync()).Single().Color);
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#12")]
    [InlineData("")]
    public async Task SetGroupColor_RejectsBadValues_AndKeepsTheOldColor(string bad)
    {
        var g = await _svc.CreateGroupAsync("G");
        await _svc.SetGroupColorAsync(g.Id, "#D13438");
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.SetGroupColorAsync(g.Id, bad));
        Assert.Equal("#D13438", (await _svc.GetGroupsAsync()).Single().Color);
    }

    [Fact]
    public async Task SetGroupColor_Inbox_IsRejected()
    {
        var inbox = await _svc.GetOrCreateInboxAsync();
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.SetGroupColorAsync(inbox.Id, "#D13438"));
        Assert.Equal(TodoService.InboxColor, (await _svc.GetGroupsAsync()).Single().Color);
    }

    [Fact]
    public async Task SetGroupColor_UnknownGroup_Throws() =>
        await Assert.ThrowsAsync<TodoRuleException>(() => _svc.SetGroupColorAsync(Guid.NewGuid(), "#D13438"));

    [Fact]
    public async Task ThemeSettings_DefaultToSystemAndWhite_AndRoundTrip()
    {
        Assert.Equal(ThemeMode.System, ThemeRules.ParseMode(await _svc.GetSettingAsync(SettingKeys.ThemeMode, "")));
        Assert.Equal(ThemePreset.White, ThemeRules.ParsePreset(await _svc.GetSettingAsync(SettingKeys.ThemePreset, "")));

        await _svc.SetSettingAsync(SettingKeys.ThemeMode, ThemeRules.ModeToString(ThemeMode.Dark));
        await _svc.SetSettingAsync(SettingKeys.ThemePreset, ThemeRules.PresetToString(ThemePreset.Lavender));
        Assert.Equal(ThemeMode.Dark, ThemeRules.ParseMode(await _svc.GetSettingAsync(SettingKeys.ThemeMode, "")));
        Assert.Equal(ThemePreset.Lavender, ThemeRules.ParsePreset(await _svc.GetSettingAsync(SettingKeys.ThemePreset, "")));
    }

    [Fact]
    public async Task BrokenThemeSettings_FallBackToDefaults()
    {
        await _svc.SetSettingAsync(SettingKeys.ThemeMode, "???");
        await _svc.SetSettingAsync(SettingKeys.ThemePreset, "???");
        Assert.Equal(ThemeMode.System, ThemeRules.ParseMode(await _svc.GetSettingAsync(SettingKeys.ThemeMode, "")));
        Assert.Equal(ThemePreset.White, ThemeRules.ParsePreset(await _svc.GetSettingAsync(SettingKeys.ThemePreset, "")));
    }

    // 週の開始曜日(M16-1。D-031)
    [Fact]
    public async Task WeekStart_DefaultsToSunday_AndRoundTripsAllSevenDays()
    {
        Assert.Equal(DayOfWeek.Sunday, WeekStartRules.Parse(await _svc.GetSettingAsync(SettingKeys.WeekStart, "")));
        foreach (var d in WeekStartRules.Choices)
        {
            await _svc.SetSettingAsync(SettingKeys.WeekStart, WeekStartRules.Serialize(d));
            Assert.Equal(d, WeekStartRules.Parse(await _svc.GetSettingAsync(SettingKeys.WeekStart, "")));
        }
    }

    [Fact]
    public async Task BrokenWeekStart_FallsBackToSunday()
    {
        await _svc.SetSettingAsync(SettingKeys.WeekStart, "9");
        Assert.Equal(DayOfWeek.Sunday, WeekStartRules.Parse(await _svc.GetSettingAsync(SettingKeys.WeekStart, "")));
    }
}
