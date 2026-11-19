using Microsoft.EntityFrameworkCore;
using ToDo.Core.Models;

namespace ToDo.Data;

public class TodoDbContext : DbContext
{
    public TodoDbContext(DbContextOptions<TodoDbContext> options) : base(options) { }

    public DbSet<Group> Groups => Set<Group>();
    public DbSet<Section> Sections => Set<Section>();
    public DbSet<Status> Statuses => Set<Status>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<Subtask> Subtasks => Set<Subtask>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Recurrence> Recurrences => Set<Recurrence>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();
    public DbSet<Attachment> Attachments => Set<Attachment>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Group>(e =>
        {
            e.Property(x => x.IsSystem).HasDefaultValue(false);
            e.Property(x => x.Name).IsRequired();
            e.HasMany(x => x.Sections).WithOne(x => x.Group).HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Statuses).WithOne(x => x.Group).HasForeignKey(x => x.GroupId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Section>(e =>
        {
            e.Property(x => x.Name).IsRequired();
            e.HasIndex(x => new { x.GroupId, x.SortOrder });
            e.HasMany(x => x.Tasks).WithOne(x => x.Section).HasForeignKey(x => x.SectionId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Status>(e =>
        {
            e.Property(x => x.Name).IsRequired();
            e.Property(x => x.Kind).HasConversion<int>();
        });

        b.Entity<TaskItem>(e =>
        {
            e.ToTable("Tasks");
            e.Property(x => x.Title).IsRequired();
            e.HasIndex(x => new { x.SectionId, x.SortOrder });
            e.HasIndex(x => x.StatusId);
            e.HasIndex(x => x.DueDate);
            e.HasIndex(x => x.SeriesId);
            e.HasIndex(x => x.NotifyAt);
            e.HasIndex(x => x.TodayOn);
            e.HasOne(x => x.Recurrence).WithOne(x => x.Task).HasForeignKey<Recurrence>(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Tags).WithMany(x => x.Tasks).UsingEntity("TaskTag");
            // 同一ステートメント内のカスケード削除と両立させるため NO ACTION(遅延チェック)。
            e.HasOne(x => x.Status).WithMany().HasForeignKey(x => x.StatusId).OnDelete(DeleteBehavior.NoAction);
            e.HasMany(x => x.Subtasks).WithOne(x => x.Task).HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Attachments).WithOne(x => x.Task).HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<AppSetting>(e => e.HasKey(x => x.Key));

        b.Entity<Attachment>(e =>
        {
            e.Property(x => x.FileName).IsRequired();
            e.Property(x => x.StoredPath).IsRequired();
            e.HasIndex(x => x.TaskId);
        });

        b.Entity<Tag>(e =>
        {
            e.Property(x => x.Name).IsRequired().UseCollation("NOCASE");
            e.HasIndex(x => x.Name).IsUnique();
        });

        b.Entity<Subtask>(e =>
        {
            e.Property(x => x.Title).IsRequired();
            e.HasIndex(x => new { x.TaskId, x.SortOrder });
        });
    }
}
