using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ToDo.Core.Models;

namespace ToDo.App.ViewModels;

/// <summary>左ペインのツリー項目(グループ or セクション)。</summary>
public partial class NavNode : ObservableObject
{
    public Guid Id { get; init; }
    public Guid GroupId { get; init; }
    public bool IsGroup { get; init; }

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private bool _isExpanded = true;

    public ObservableCollection<NavNode> Children { get; } = new();
}

public partial class SubtaskVM : ObservableObject
{
    public SubtaskVM(Subtask s)
    {
        Id = s.Id;
        _title = s.Title;
        _isDone = s.IsDone;
    }

    public Guid Id { get; }
    [ObservableProperty] private string _title;
    [ObservableProperty] private bool _isDone;
}

public partial class TaskVM : ObservableObject
{
    public TaskVM(TaskItem t)
    {
        Id = t.Id;
        Update(t);
    }

    public Guid Id { get; }

    [ObservableProperty] private string _title = "";
    [ObservableProperty] private bool _isDone;
    [ObservableProperty] private string _statusName = "";
    [ObservableProperty] private string _progress = "";
    [ObservableProperty] private bool _hasSubtasks;
    [ObservableProperty] private Windows.UI.Text.TextDecorations _titleDecorations;
    [ObservableProperty] private double _titleOpacity = 1.0;

    public void Update(TaskItem t)
    {
        Title = t.Title;
        IsDone = t.Status?.Kind == StatusKind.Done;
        // 完了タスクは打ち消し線+薄く表示
        TitleDecorations = IsDone ? Windows.UI.Text.TextDecorations.Strikethrough : Windows.UI.Text.TextDecorations.None;
        TitleOpacity = IsDone ? 0.55 : 1.0;
        StatusName = t.Status?.Name ?? "";
        HasSubtasks = t.Subtasks.Count > 0;
        Progress = HasSubtasks ? $"{t.Subtasks.Count(s => s.IsDone)}/{t.Subtasks.Count}" : "";
    }
}
