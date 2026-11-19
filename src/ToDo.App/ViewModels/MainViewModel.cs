using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ToDo.Core.Models;
using ToDo.Data;

namespace ToDo.App.ViewModels;

/// <summary>メイン画面の状態と操作。ダイアログ等の UI 依存処理は View 側が担う。</summary>
public partial class MainViewModel : ObservableObject
{
    private readonly TodoService _svc;

    public MainViewModel(TodoService svc) => _svc = svc;
    public ObservableCollection<NavNode> Nodes { get; } = new();
    public ObservableCollection<TaskVM> Tasks { get; } = new();
    public ObservableCollection<SubtaskVM> Subtasks { get; } = new();
    public ObservableCollection<Status> GroupStatuses { get; } = new();

    [ObservableProperty] private NavNode? _selectedNode;
    [ObservableProperty] private TaskVM? _selectedTask;
    [ObservableProperty] private string _hideDoneLabel = "";
    [ObservableProperty] private bool _hideDone;

    /// <summary>選択中のセクション(グループ選択時は null)。</summary>
    public NavNode? CurrentSection => SelectedNode is { IsGroup: false } n ? n : null;

    public TaskItem? CurrentTask { get; private set; }

    // ───────── 読み込み ─────────

    public async Task LoadAsync(Guid? selectSectionId = null)
    {
        var groups = await _svc.GetGroupsAsync();

        // TreeView はコレクションを作り直すと展開状態を失うため、既存ノードを再利用してその場で同期する
        SyncNodes(Nodes, groups.Select(g => (g.Id, g.Name)).ToList(),
            (id, name) => new NavNode { Id = id, GroupId = id, IsGroup = true, Name = name });
        foreach (var g in groups)
        {
            var gn = Nodes.First(n => n.Id == g.Id);
            SyncNodes(gn.Children, g.Sections.Select(s => (s.Id, s.Name)).ToList(),
                (id, name) => new NavNode { Id = id, GroupId = g.Id, IsGroup = false, Name = name });
        }

        NavNode? toSelect = selectSectionId is { } sid
            ? Nodes.SelectMany(g => g.Children).FirstOrDefault(s => s.Id == sid)
            : SelectedNode is { } cur ? FindNode(cur.Id) : null;
        if (toSelect != null) Nodes.First(g => g.Id == toSelect.GroupId).IsExpanded = true;

        var changed = !ReferenceEquals(SelectedNode, toSelect);
        SelectedNode = toSelect;
        if (!changed) await ReloadTasksAsync();
    }

    private NavNode? FindNode(Guid id) =>
        Nodes.FirstOrDefault(n => n.Id == id) ?? Nodes.SelectMany(n => n.Children).FirstOrDefault(n => n.Id == id);

    /// <summary>target を source の内容・順序に合わせる(既存ノードは再利用、無いものは追加/削除)。</summary>
    private static void SyncNodes(ObservableCollection<NavNode> target, IReadOnlyList<(Guid Id, string Name)> source,
        Func<Guid, string, NavNode> create)
    {
        for (var i = target.Count - 1; i >= 0; i--)
            if (!source.Any(s => s.Id == target[i].Id)) target.RemoveAt(i);

        for (var i = 0; i < source.Count; i++)
        {
            var (id, name) = source[i];
            var existing = target.FirstOrDefault(n => n.Id == id);
            if (existing == null) target.Insert(i, create(id, name));
            else
            {
                existing.Name = name;
                var cur = target.IndexOf(existing);
                // TreeView は Move を反映しないため、削除 → 挿入で並べ替える
                if (cur != i)
                {
                    target.RemoveAt(cur);
                    target.Insert(i, existing);
                }
            }
        }
    }

    public async Task ReloadTasksAsync()
    {
        var keep = SelectedTask?.Id;
        Tasks.Clear();
        if (CurrentSection is { } sec)
        {
            foreach (var t in await _svc.GetTasksAsync(sec.Id))
            {
                if (HideDone && t.Status?.Kind == StatusKind.Done && t.Id != keep) continue;
                Tasks.Add(new TaskVM(t));
            }
        }
        SelectedTask = Tasks.FirstOrDefault(t => t.Id == keep);
        if (SelectedTask == null) await LoadDetailAsync(null);
    }

    partial void OnSelectedNodeChanged(NavNode? value)
    {
        SelectedTask = null;
        _ = ReloadTasksAsync();
    }

    partial void OnSelectedTaskChanged(TaskVM? value) => _ = LoadDetailAsync(value?.Id);

    public async Task LoadDetailAsync(Guid? taskId)
    {
        Subtasks.Clear();
        GroupStatuses.Clear();
        CurrentTask = taskId == null ? null : await _svc.GetTaskAsync(taskId.Value);
        if (CurrentTask != null)
        {
            foreach (var s in CurrentTask.Subtasks) Subtasks.Add(new SubtaskVM(s));
            var groupId = SelectedNode?.GroupId ?? Guid.Empty;
            foreach (var st in await _svc.GetStatusesAsync(groupId)) GroupStatuses.Add(st);
        }
        OnPropertyChanged(nameof(CurrentTask));
    }

    // ───────── グループ/セクション ─────────

    public async Task AddGroupAsync(string name)
    {
        var g = await _svc.CreateGroupAsync(name);
        await LoadAsync(g.Sections[0].Id);
    }

    public async Task AddSectionAsync(Guid groupId, string name)
    {
        var s = await _svc.CreateSectionAsync(groupId, name);
        await LoadAsync(s.Id);
    }

    public async Task RenameAsync(NavNode node, string name)
    {
        if (node.IsGroup) await _svc.RenameGroupAsync(node.Id, name);
        else await _svc.RenameSectionAsync(node.Id, name);
        node.Name = name.Trim();
    }

    public async Task DeleteAsync(NavNode node)
    {
        if (node.IsGroup) await _svc.DeleteGroupAsync(node.Id);
        else await _svc.DeleteSectionAsync(node.Id);
        await LoadAsync(null);
    }

    /// <summary>グループ/セクションを 1 つ上(-1)または下(+1)へ。</summary>
    public async Task MoveNodeAsync(NavNode node, int delta)
    {
        var siblings = node.IsGroup ? Nodes.ToList() : Nodes.First(g => g.Id == node.GroupId).Children.ToList();
        var i = siblings.FindIndex(n => n.Id == node.Id);
        var j = i + delta;
        if (i < 0 || j < 0 || j >= siblings.Count) return;
        (siblings[i], siblings[j]) = (siblings[j], siblings[i]);
        var ids = siblings.Select(n => n.Id).ToList();
        if (node.IsGroup) await _svc.ReorderGroupsAsync(ids);
        else await _svc.ReorderSectionsAsync(node.GroupId, ids);
        await LoadAsync(CurrentSection?.Id ?? (node.IsGroup ? null : node.Id));
    }

    /// <summary>全セクションを「グループ / セクション」形式で列挙(移動先選択用)。</summary>
    public IEnumerable<(Guid SectionId, string Label)> AllSections() =>
        Nodes.SelectMany(g => g.Children.Select(s => (s.Id, $"{g.Name} / {s.Name}")));

    // ───────── タスク ─────────

    public async Task AddTaskAsync(string title)
    {
        if (CurrentSection is not { } sec) return;
        var t = await _svc.CreateTaskAsync(sec.Id, title);
        await ReloadTasksAsync();
        SelectedTask = Tasks.FirstOrDefault(x => x.Id == t.Id);
    }

    public async Task SetDoneAsync(TaskVM vm, bool done)
    {
        if (done) await _svc.CompleteTaskAsync(vm.Id);
        else await _svc.ReopenTaskAsync(vm.Id);
        await RefreshTaskAsync(vm.Id);
    }

    public async Task SaveTaskAsync(string title, string description)
    {
        if (CurrentTask == null || string.IsNullOrWhiteSpace(title)) return;
        if (title.Trim() == CurrentTask.Title && description == CurrentTask.Description) return;
        await _svc.UpdateTaskAsync(CurrentTask.Id, title, description);
        await RefreshTaskAsync(CurrentTask.Id, reloadDetail: false);
    }

    public async Task SetStatusAsync(Guid taskId, Guid statusId)
    {
        await _svc.SetTaskStatusAsync(taskId, statusId);
        await RefreshTaskAsync(taskId);
    }

    public async Task DeleteTaskAsync(Guid taskId)
    {
        await _svc.DeleteTaskAsync(taskId);
        SelectedTask = null;
        await ReloadTasksAsync();
    }

    public async Task MoveTaskAsync(Guid taskId, Guid sectionId)
    {
        await _svc.MoveTaskAsync(taskId, sectionId, int.MaxValue);
        SelectedTask = null;
        await ReloadTasksAsync();
    }

    /// <summary>ドラッグ&ドロップ後の表示順を保存する。</summary>
    public Task SaveTaskOrderAsync() =>
        CurrentSection is { } sec ? _svc.ReorderTasksAsync(sec.Id, Tasks.Select(t => t.Id).ToList()) : Task.CompletedTask;

    private async Task RefreshTaskAsync(Guid taskId, bool reloadDetail = true)
    {
        if (HideDone) { await ReloadTasksAsync(); return; }
        var fresh = await _svc.GetTaskAsync(taskId);
        var vm = Tasks.FirstOrDefault(t => t.Id == taskId);
        if (fresh != null) vm?.Update(fresh);
        if (reloadDetail && SelectedTask?.Id == taskId) await LoadDetailAsync(taskId);
    }

    // ───────── サブタスク ─────────

    public async Task AddSubtaskAsync(string title)
    {
        if (CurrentTask == null) return;
        await _svc.AddSubtaskAsync(CurrentTask.Id, title);
        await AfterSubtaskChange();
    }

    /// <summary>サブタスクを全完了した場合に true(親の完了を提案するため)。</summary>
    public async Task<bool> SetSubtaskDoneAsync(SubtaskVM vm, bool done)
    {
        await _svc.SetSubtaskDoneAsync(vm.Id, done);
        vm.IsDone = done;
        var allDone = done && Subtasks.All(s => s.IsDone) && CurrentTask?.Status?.Kind != StatusKind.Done;
        await RefreshProgressOnly();
        return allDone;
    }

    public async Task RenameSubtaskAsync(SubtaskVM vm, string title)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim() == vm.Title) return;
        await _svc.UpdateSubtaskAsync(vm.Id, title, "");
        vm.Title = title.Trim();
    }

    public async Task DeleteSubtaskAsync(SubtaskVM vm)
    {
        await _svc.DeleteSubtaskAsync(vm.Id);
        await AfterSubtaskChange();
    }

    public async Task SaveSubtaskOrderAsync()
    {
        if (CurrentTask != null)
            await _svc.ReorderSubtasksAsync(CurrentTask.Id, Subtasks.Select(s => s.Id).ToList());
    }

    private async Task AfterSubtaskChange()
    {
        if (SelectedTask == null) return;
        await LoadDetailAsync(SelectedTask.Id);
        await RefreshProgressOnly();
    }

    private async Task RefreshProgressOnly()
    {
        if (SelectedTask == null) return;
        var fresh = await _svc.GetTaskAsync(SelectedTask.Id);
        if (fresh != null) SelectedTask.Update(fresh);
    }
}
