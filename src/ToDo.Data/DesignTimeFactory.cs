using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ToDo.Data;

/// <summary>dotnet ef(マイグレーション生成)用。実行時には使われない。</summary>
public class DesignTimeFactory : IDesignTimeDbContextFactory<TodoDbContext>
{
    public TodoDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<TodoDbContext>().UseSqlite("Data Source=design-time.db").Options);
}
