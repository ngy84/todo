using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using ToDo.Core.Models;

namespace ToDo.Data.Tests;

public class MigrationTests
{
    /// <summary>実アプリと同じ Migrate() で空 DB からスキーマが作れ、基本の CRUD と FK カスケードが動くこと。</summary>
    [Fact]
    public async Task Migrate_CreatesWorkingSchema()
    {
        await using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        var options = new DbContextOptionsBuilder<TodoDbContext>().UseSqlite(conn).Options;

        await using var db = new TodoDbContext(options);
        await db.Database.MigrateAsync();
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());

        var status = new Status { Name = "未着手", Kind = StatusKind.NotStarted };
        var group = new Group { Name = "g", Statuses = { status } };
        var section = new Section { Name = "s", Tasks = { new TaskItem { Title = "t", Status = status } } };
        group.Sections.Add(section);
        db.Groups.Add(group);
        await db.SaveChangesAsync();

        await db.Groups.Where(g => g.Id == group.Id).ExecuteDeleteAsync();
        Assert.Empty(db.Sections);
        Assert.Empty(db.Tasks);
        Assert.Empty(db.Statuses);
    }
}
