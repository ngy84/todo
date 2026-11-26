using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Input;
using ToDo.App.ViewModels;
using ToDo.Core;
using ToDo.Core.Models;
using ToDo.Data;
using Windows.System;

namespace ToDo.App;

public sealed partial class MainWindow : Window
{
    public MainViewModel VM { get; }

    private bool _loadingDetail;
    private bool _syncingTree;
    private bool _syncingViews;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _searchTimer;
    private Native.WindowMinSize? _minSize;   // サブクラス化のコールバックを保持する

    public MainWindow(MainViewModel vm)
    {
        VM = vm;
        InitializeComponent();
        ConfigureTitleBar();                                             // 独自のタイトルバー(テーマに合わせる。D-029)
        ConfigureFadeBrushes();                                          // 「…」のフェードの色(テーマの背景色から)
        Root.ActualThemeChanged += (_, _) => ConfigureFadeBrushes();
        Title = "ToDo";
        SetWindowIcon();
        // 3 ペイン(260 + 320 + 360 DIP)が収まる最小サイズ。これより狭いとレイアウトが崩れる
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        _minSize = Native.WindowMinSize.Apply(hwnd, PaneLayoutRules.MinWindowWidth, PaneLayoutRules.MinWindowHeight);   // 最小 360 x 480 DIP(D-023)
        // 既定のウィンドウが狭いと左ナビが自動で折りたたまれるため、通常の幅(1280 x 800 DIP)を確保する
        Native.WindowMinSize.EnsureAtLeast(hwnd, 1280, 800);
        VM.PropertyChanged += VM_PropertyChanged;
        WireKanbanBoard();
        WireGantt();
        WireTodayProgress();                                             // 今日の消化状況(M13)
        VM.FiltersReset += VM_FiltersReset;
        DueTimePicker.TimeChanged += DueTimePicker_TimeChanged;
        NotifyTimePicker.TimeChanged += NotifyTimePicker_TimeChanged;
        Root.SizeChanged += (_, _) => ApplyPaneLayout();
        VM.TagListUpdating += () => _syncingTags = true;
        VM.TagListUpdated += RestoreTagSelection;
        RegisterPasteAccelerator();
        RegisterShortcuts();
        Root.Loaded += async (_, _) => await Safe(async () =>
        {
            _shortcuts = await VM.LoadShortcutsAsync();   // ユーザーのショートカット設定
            await LoadLayoutAsync();                      // ペインの開閉状態
            await VM.LoadAsync();
            await VM.RestoreStartupViewAsync();   // 設定に従って、最後の画面 / 今日 / すべて を開く
        });
    }

    // ───────── 共通ヘルパー ─────────

    /// <summary>業務ルール違反はダイアログで通知する。</summary>
    private async Task<bool> Safe(Func<Task> action)
    {
        try { await action(); return true; }
        catch (TodoRuleException ex) { await ShowMessageAsync(ex.Message); return false; }
        // ファイル・クリップボード・ドロップの読み取りで起きる例外(ドラッグ元が先に閉じた、ファイルが使用中 など)で、アプリが異常終了しないようにする
        catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException or IOException or UnauthorizedAccessException)
        {
            AppLog.Error("操作を完了できませんでした", ex);
            await ShowMessageAsync("ファイルを読み取れなかったため、操作を完了できませんでした。もう一度お試しください。");
            return false;
        }
    }

    private async Task ShowMessageAsync(string message)
    {
        await new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = "ToDo", Content = message, CloseButtonText = "OK", XamlRoot = Root.XamlRoot,
        }.ShowAsync();
    }

    private async Task<bool> ConfirmAsync(string message, string primary = "削除")
    {
        var r = await new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = "確認", Content = message, PrimaryButtonText = primary, CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Close, XamlRoot = Root.XamlRoot,
        }.ShowAsync();
        return r == ContentDialogResult.Primary;
    }

    private async Task<string?> PromptAsync(string title, string initial = "")
    {
        var box = new TextBox { Text = initial, SelectionStart = initial.Length, MinWidth = 280 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(box, title);
        var dlg = new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = title, Content = box, PrimaryButtonText = "OK", CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = Root.XamlRoot,
        };
        var accepted = false;
        // 開いた直後から入力できるよう、入力欄にフォーカスして既存の文字を選択状態にする
        dlg.Opened += (_, _) => { box.Focus(FocusState.Programmatic); box.SelectAll(); };
        box.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Enter) return;
            accepted = true;
            dlg.Hide();
        };
        var r = await dlg.ShowAsync();
        var text = box.Text.Trim();
        return (r == ContentDialogResult.Primary || accepted) && text.Length > 0 ? text : null;
    }

    private static NavNode? NodeOf(object sender) => (sender as FrameworkElement)?.Tag as NavNode;

    // ───────── VM 変更の反映 ─────────

    private void VM_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.SelectedNode):
                SyncTreeSelection();
                CloseNavOverlay();
                break;
            case nameof(MainViewModel.SelectedView):
                UpdateRailSelection();
                CloseNavOverlay();
                // ツリーとスマートビューは排他。VM 側の選択解除をリストへ反映する
                if (!ReferenceEquals(SmartViewList.SelectedItem, VM.SelectedView))
                {
                    _syncingViews = true;
                    try { SmartViewList.SelectedItem = VM.SelectedView; }
                    finally { _syncingViews = false; }
                }
                break;
            case nameof(MainViewModel.CurrentTask):
                FillDetail();
                ApplyPaneLayout();
                break;
            case nameof(MainViewModel.SelectedTask):
                Board.Select(VM.SelectedTask?.Id);
                GanttPanel.Select(VM.SelectedTask?.Id);
                // 複数選択中は、一覧の選択を VM から上書きしない(詳細が空なだけで、選択は残す)
                if (!VM.IsBulk && !ReferenceEquals(TaskList.SelectedItem, VM.SelectedTask))
                    TaskList.SelectedItem = VM.SelectedTask;
                break;
            case nameof(MainViewModel.SelectedCount):
                UpdateBulkPanel();
                ApplyPaneLayout();
                break;
        }
    }

    private void SyncTreeSelection()
    {
        if (ReferenceEquals(NavTree.SelectedItem, VM.SelectedNode)) return;
        _syncingTree = true;
        try
        {
            NavTree.SelectedItem = VM.SelectedNode;
        }
        finally { _syncingTree = false; }
    }

    private void FillDetail()
    {
        var t = VM.CurrentTask;
        _loadingDetail = true;
        try
        {
            DetailPanel.Visibility = t == null ? Visibility.Collapsed : Visibility.Visible;
            if (t == null) return;
            TitleBox.Text = t.Title;
            DescBox.Text = t.Description;
            StatusCombo.SelectedItem = VM.GroupStatuses.FirstOrDefault(s => s.Id == t.StatusId);
            FlagToggle.IsChecked = t.Flag;
            TodayToggle.IsChecked = t.TodayOn != null;
            if (t.NotifyAt is { } notifyUtc)
            {
                var nl = NotifyRules.ToLocal(notifyUtc);
                NotifyDatePicker.Date = new DateTimeOffset(nl.Date, TimeZoneInfo.Local.GetUtcOffset(nl.Date));
                NotifyTimePicker.Time = nl.TimeOfDay;
            }
            else
            {
                NotifyDatePicker.Date = null;
                NotifyTimePicker.Time = new TimeSpan(9, 0, 0);
            }
            RecurrenceSummary.Text = t.Recurrence is { } rec ? RecurrenceDescriber.Describe(rec) : "なし";
            RecurrenceClearButton.IsEnabled = t.Recurrence != null;

            if (t.DueDate is { } due)
            {
                DuePicker.Date = new DateTimeOffset(due.Date, TimeZoneInfo.Local.GetUtcOffset(due.Date));
                DueTimeCheck.IsChecked = t.DueHasTime;
                DueTimePicker.Time = t.DueHasTime ? due.TimeOfDay : new TimeSpan(9, 0, 0);
            }
            else
            {
                DuePicker.Date = null;
                DueTimeCheck.IsChecked = false;
                DueTimePicker.Time = new TimeSpan(9, 0, 0);
            }
            DueTimeCheck.IsEnabled = DuePicker.Date != null;
            DueTimePicker.Visibility = DueTimeCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

            var todayNote = TaskDateRules.TodayNote(t.StartDate, DateTime.Now);       // 開始日が未来なら、「今日」に出ない理由を示す
            TodayStartNote.Text = todayNote;
            TodayStartNote.Visibility = todayNote.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            StartPicker.Date = t.StartDate is { } start ? new DateTimeOffset(start.Date, TimeZoneInfo.Local.GetUtcOffset(start.Date)) : null;
            if (_noticeTaskId != t.Id) SetDateNotice(DateAdjustment.None);      // 別のタスクに移ったら、日付の調整の通知は消す
        }
        finally { _loadingDetail = false; }
    }

    // ───────── グループ / セクション ─────────

    private void NavTree_SelectionChanged(TreeView sender, TreeViewSelectionChangedEventArgs args)
    {
        if (_syncingTree || args.AddedItems.Count == 0) return;
        if (args.AddedItems[0] is NavNode node) VM.SelectedNode = node;
    }

    private async void AddGroupButton_Click(object sender, RoutedEventArgs e)
    {
        var name = await PromptAsync("グループ名");
        if (name != null) await Safe(() => VM.AddGroupAsync(name));
    }

    private async void AddSection_Click(object sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is not { IsGroup: true } g) return;
        var name = await PromptAsync("セクション名");
        if (name != null) await Safe(() => VM.AddSectionAsync(g.Id, name));
    }

    private async void RenameNode_Click(object sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is not { } n) return;
        var name = await PromptAsync("名前を変更", n.Name);
        if (name != null) await Safe(() => VM.RenameAsync(n, name));
    }

    private async void DeleteNode_Click(object sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is not { } n) return;
        var msg = n.IsGroup
            ? $"グループ「{n.Name}」と、配下のすべてのセクション・タスク・サブタスクを削除します。"
            : $"セクション「{n.Name}」と、配下のすべてのタスク・サブタスクを削除します。";
        if (await ConfirmAsync(msg)) await Safe(() => VM.DeleteAsync(n));
    }

    private async void MoveNodeUp_Click(object sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { } n) await Safe(() => VM.MoveNodeAsync(n, -1));
    }

    private async void MoveNodeDown_Click(object sender, RoutedEventArgs e)
    {
        if (NodeOf(sender) is { } n) await Safe(() => VM.MoveNodeAsync(n, +1));
    }

    // ───────── タスク一覧 ─────────

    private async void QuickAddBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        var title = QuickAddBox.Text.Trim();
        if (title.Length == 0) return;
        QuickAddBox.Text = "";
        await Safe(() => VM.AddTaskAsync(title));
    }

    private async void HideDoneToggle_Click(object sender, RoutedEventArgs e)
    {
        VM.HideDone = HideDoneToggle.IsChecked == true;
        await Safe(() => VM.ReloadTasksAsync());
    }

    private CollectionViewSource? _groupedTasks;

    /// <summary>
    /// タスク一覧の表示元を切り替える。グループ選択時(見出し付き)はセクションごとにグループ化し、
    /// それ以外は通常の一覧(並べ替えドラッグ可)。
    /// </summary>
    private void ApplyTaskListSource()
    {
        VM.ClearSelectionState();   // 一覧を作り直すと選択は外れる(複数選択の一括操作パネルも閉じる)
        // 表示元を入れ替える間に起きる選択の変化(下記)は、ユーザーの操作ではないので無視する
        _applyingListSource = true;
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _applyingListSource = false);

        if (VM.ShowGroupedList)
        {
            var groups = VM.Tasks.GroupBy(t => t.SectionId)
                .Select(g => new TaskGroup(g.First().SectionName, g)).ToList();
            _groupedTasks = new CollectionViewSource { IsSourceGrouped = true, Source = groups };
            TaskList.CanReorderItems = false;   // 見出し付きの一覧は並べ替えない
            TaskList.CanDragItems = false;
            // グループ化したビュー(ICollectionView)は先頭の項目を「現在の項目」に持ち、一覧がそれを自動で選択してしまう。
            // 選択されたことになると、詳細が閉じているときに「詳細を開く」が出る・詳細が開くため、現在の項目を無しにして同期もしない
            TaskList.IsSynchronizedWithCurrentItem = false;
            TaskList.ItemsSource = _groupedTasks.View;
            _groupedTasks.View.MoveCurrentTo(null);
        }
        else if (!ReferenceEquals(TaskList.ItemsSource, VM.Tasks))
        {
            TaskList.ItemsSource = VM.Tasks;
            TaskList.CanReorderItems = true;
            TaskList.CanDragItems = true;
        }
        if (VM.SelectedTask != null && !ReferenceEquals(TaskList.SelectedItem, VM.SelectedTask))
            TaskList.SelectedItem = VM.SelectedTask;
    }

    // 一覧の表示元を入れ替えている間(ApplyTaskListSource)は true。この間の選択の変化はユーザーの操作ではない
    private bool _applyingListSource;

    private void TaskList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_applyingListSource) return;
        // 一覧から削除・再読込される際は null になるため、ユーザー操作時のみ反映
        // 複数選択(Ctrl / Shift + クリック、Ctrl+A)に対応: 1 件なら詳細、2 件以上なら一括操作(M10)
        VM.SetSelection(TaskList.SelectedItems.OfType<TaskVM>().ToList());
    }

    private async void TaskList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        // 絞り込み・完了非表示・ビュー表示中は手動順を保存できない。見た目を元に戻す
        if (!VM.CanReorder) { await Safe(() => VM.ReloadTasksAsync()); return; }
        await Safe(() => VM.SaveTaskOrderAsync());
    }

    private async void TaskFlag_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: TaskVM t }) await Safe(() => VM.ToggleFlagAsync(t));
    }

    // ───────── スマートビュー・タグ絞り込み・検索 ─────────

    private void SmartViewList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingViews || e.AddedItems.Count == 0) return;
        if (e.AddedItems[0] is SmartViewItem item) VM.SelectedView = item;
    }

    // タグ一覧を入れ替えている間(選択が一時的に外れる)は、絞り込みを変更しない
    private bool _syncingTags;

    private async void TagFilterList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncingTags) return;
        await ApplyTagFilter();
    }

    private async void TagMatchAllCheck_Click(object sender, RoutedEventArgs e) => await ApplyTagFilter();

    /// <summary>一覧の入れ替え後、絞り込み中のタグを選択状態に戻す。</summary>
    private void RestoreTagSelection()
    {
        try
        {
            TagFilterList.SelectedItems.Clear();
            foreach (var item in VM.TagList)
                if (VM.FilterTagIds.Contains(item.Id)) TagFilterList.SelectedItems.Add(item);
        }
        finally
        {
            // 選択変更の通知が後から届くことがあるため、イベントの処理が終わってから解除する
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => _syncingTags = false);
        }
    }

    private void MoreTags_Click(object sender, RoutedEventArgs e) => VM.ShowAllTags = !VM.ShowAllTags;

    private async void RenameTag_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: TagVM tag }) return;
        var name = await PromptAsync("タグの名前を変更", tag.Name);
        if (string.IsNullOrWhiteSpace(name) || name.Trim() == tag.Name) return;
        await Safe(() => VM.RenameTagAsync(tag.Id, name));
    }

    private async void DeleteTag_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: TagVM tag }) return;
        var count = VM.TagUsageCount(tag.Id);
        var message = count > 0
            ? $"タグ「{tag.Name}」を削除しますか?\n付いている {count} 件のタスクからも外れます(タスクは削除されません)。"
            : $"タグ「{tag.Name}」を削除しますか?";
        if (!await ConfirmAsync(message)) return;
        await Safe(() => VM.DeleteTagAsync(tag.Id));
    }

    private async Task ApplyTagFilter()
    {
        var ids = TagFilterList.SelectedItems.OfType<TagVM>().Select(t => t.Id).ToList();
        var all = TagMatchAllCheck.IsChecked == true;
        await Safe(() => VM.SetTagFilterAsync(ids, all));
    }

    /// <summary>入力のたびに検索せず、入力が止まってから(300ms)実行する。</summary>
    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _searchTimer ??= DispatcherQueue.CreateTimer();
        _searchTimer.Stop();
        _searchTimer.Interval = TimeSpan.FromMilliseconds(300);
        _searchTimer.IsRepeating = false;
        _searchTimer.Tick -= SearchTimer_Tick;
        _searchTimer.Tick += SearchTimer_Tick;
        _searchTimer.Start();
    }

    private async void SearchTimer_Tick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
    {
        sender.Stop();
        await Safe(() => VM.SetKeywordAsync(SearchBox.Text));
    }

    private async void TaskCheck_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: TaskVM t } cb) return;
        var hadSuccessor = false;
        var ok = await Safe(async () => hadSuccessor = await VM.SetDoneAsync(t, cb.IsChecked == true));
        // 一覧へ戻す(再読込)ため、失敗時もチェック状態を実際の状態に合わせる
        if (!ok) await Safe(() => VM.ReloadTasksAsync());
        else if (hadSuccessor)
            await ShowMessageAsync("このタスクの次回分は既に作成されています。次回タスクは自動では削除されないため、重複する場合は手動で削除してください。");
    }

    private async void DeleteTask_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: TaskVM t }) await DeleteTaskWithConfirmAsync(t);
    }

    private async void MoveTask_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: TaskVM t }) await MoveTaskDialogAsync(t);
    }

    private async Task DeleteTaskWithConfirmAsync(TaskVM t)
    {
        if (await ConfirmAsync($"タスク「{t.Title}」とそのサブタスクを削除します。"))
            await Safe(() => VM.DeleteTaskAsync(t.Id));
    }

    private async Task MoveTaskDialogAsync(TaskVM t)
    {
        var items = VM.AllSections().Where(s => s.SectionId != t.SectionId).ToList();
        if (items.Count == 0) { await ShowMessageAsync("移動先のセクションがありません。"); return; }

        var combo = new ComboBox { ItemsSource = items.Select(i => i.Label).ToList(), SelectedIndex = 0, MinWidth = 280 };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(combo, "移動先のセクション");
        var dlg = new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = "移動先のセクション", Content = combo, PrimaryButtonText = "移動", CloseButtonText = "キャンセル",
            DefaultButton = ContentDialogButton.Primary, XamlRoot = Root.XamlRoot,
        };
        if (await dlg.ShowAsync() != ContentDialogResult.Primary || combo.SelectedIndex < 0) return;
        var target = items[combo.SelectedIndex].SectionId;
        await Safe(() => VM.MoveTaskAsync(t.Id, target));
    }

    // ───────── かんばん ─────────

    private void WireKanbanBoard()
    {
        VM.TasksReloaded += RebuildBoard;
        VM.TasksReloaded += ApplyTaskListSource;
        Board.CardSelected += Board_CardSelected;
        Board.CardMoved += async (taskId, statusId, before) =>
            await Safe(() => VM.MoveKanbanAsync(taskId, statusId, before));
        Board.CardFlagClicked += async t => await Safe(() => VM.ToggleFlagAsync(t));
        Board.CardTodayRequested += async t => await Safe(() => VM.ToggleTodayAsync(t));
        Board.CardMoveSectionRequested += async t => await MoveTaskDialogAsync(t);
        Board.CardDeleteRequested += async t => await DeleteTaskWithConfirmAsync(t);
        Board.ManageStatusesRequested += async () => await StatusEditor.ShowAsync(VM, Root.XamlRoot);
        Board.AddStatusRequested += async () =>
        {
            var name = await PromptAsync("新しいステータス名");
            if (name != null) await Safe(() => VM.AddStatusAsync(name, StatusKind.InProgress));
        };
    }

    private void RebuildBoard()
    {
        if (!VM.ShowKanban) return;
        Board.Rebuild(VM.KanbanStatuses.ToList(), VM.Tasks.ToList(), VM.EffectiveGroupBySection, VM.KanbanSections, VM.SelectedTask?.Id);
    }

    private void KanbanToggle_Click(object sender, RoutedEventArgs e)
    {
        if (KanbanToggle.IsChecked == true) GanttToggle.IsChecked = false;      // かんばんとガントは同時に選べない
        VM.IsKanban = KanbanToggle.IsChecked == true;
    }

    // ───────── ガントチャート(M14 G2。D-033) ─────────

    private Guid? _ganttKey;       // 前回描いたときのグループ / セクション(変わったら今日の位置から見せる)

    private void WireGantt()
    {
        VM.TasksReloaded += RebuildGantt;
        VM.TaskUpdated += RebuildGantt;
        GanttPanel.DatesEdited += GanttDatesEdited;
        GanttPanel.TaskSelected += id =>
        {
            if (VM.Tasks.FirstOrDefault(t => t.Id == id) is not { } t) return;
            VM.SelectedTask = t;
            if (_mode == LayoutMode.Narrow) OpenDetail();      // 狭いときは詳細を全面に重ねる(かんばんのカードと同じ)
        };
        GanttPanel.TaskOpened += id =>
        {
            if (VM.Tasks.FirstOrDefault(t => t.Id == id) is { } t) VM.SelectedTask = t;
            if (VM.SelectedTask != null && _detailPlacement == DetailPlacement.Hidden) OpenDetail();
        };
    }

    // ガントの日付の編集(M14 G4)と Undo(直前の値を積む。ガントを切り替えても残るが、タスクが無ければ無視する)
    private readonly Stack<(Guid Id, TaskDates Previous)> _ganttUndo = new();

    /// <summary>編集・Undo したバーのタスクを選ぶ(詳細ペインに、変わった開始日・期限を出すため。詳細を開くことはしない)。</summary>
    private void SelectGanttTask(Guid id)
    {
        if (VM.SelectedTask?.Id != id && VM.Tasks.FirstOrDefault(t => t.Id == id) is { } t) VM.SelectedTask = t;
    }

    private async void GanttDatesEdited(Guid id, DateTime? start, DateTime? due)
    {
        SelectGanttTask(id);
        try { _ganttUndo.Push((id, await VM.SetDatesAsync(id, start, due))); }
        catch (TodoRuleException ex) { await ShowMessageAsync(ex.Message); await VM.ReloadTasksAsync(); }
        catch (Exception) { await VM.ReloadTasksAsync(); }
    }

    /// <summary>ガントの表示中の Ctrl + Z(入力欄にフォーカスがあるときは、その欄の元に戻す)で、直前の日付の編集を元に戻す。</summary>
    private bool TryGanttUndo(KeyRoutedEventArgs e)
    {
        if (e.Handled || e.Key != VirtualKey.Z || !VM.ShowGantt || _ganttUndo.Count == 0) return false;
        if (!ChordIs(e.Key, ctrl: true)) return false;
        if (Microsoft.UI.Xaml.Input.FocusManager.GetFocusedElement(Root.XamlRoot) is TextBox or CalendarDatePicker) return false;
        GanttUndoRequested();
        return true;
    }

    private async void GanttUndoRequested()
    {
        if (_ganttUndo.Count == 0) return;
        var (id, previous) = _ganttUndo.Pop();
        SelectGanttTask(id);
        try { await VM.RestoreDatesAsync(id, previous); }
        catch (TodoRuleException ex) { await ShowMessageAsync(ex.Message); await VM.ReloadTasksAsync(); }
        catch (Exception) { await VM.ReloadTasksAsync(); }
    }

    private void RebuildGantt()
    {
        if (!VM.ShowGantt) { _ganttKey = null; return; }
        var key = VM.SelectedNode?.Id;
        var first = _ganttKey != key;
        _ganttKey = key;
        GanttPanel.Rebuild(VM.Tasks.Select(t => t.GanttItem).ToList(), VM.EffectiveGroupBySection, VM.SelectedTask?.Id, scrollToToday: first);
    }

    private void GanttToggle_Click(object sender, RoutedEventArgs e)
    {
        if (GanttToggle.IsChecked == true) KanbanToggle.IsChecked = false;      // かんばんとガントは同時に選べない
        VM.IsGantt = GanttToggle.IsChecked == true;
    }


    private async void ManageStatusButton_Click(object sender, RoutedEventArgs e) =>
        await StatusEditor.ShowAsync(VM, Root.XamlRoot);

    // ───────── 詳細ペイン ─────────

    private async void DetailBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loadingDetail || VM.CurrentTask == null) return;
        if (string.IsNullOrWhiteSpace(TitleBox.Text)) { TitleBox.Text = VM.CurrentTask.Title; return; }
        await Safe(() => VM.SaveTaskAsync(TitleBox.Text, DescBox.Text));
    }

    private async void StatusCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingDetail || VM.CurrentTask == null || e.AddedItems.Count == 0) return;
        if (e.AddedItems[0] is not Status st || st.Id == VM.CurrentTask.StatusId) return;
        var id = VM.CurrentTask.Id;
        await Safe(() => VM.SetStatusAsync(id, st.Id));
    }

    private async void SubtaskAddBox_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key != VirtualKey.Enter) return;
        var title = SubtaskAddBox.Text.Trim();
        if (title.Length == 0) return;
        SubtaskAddBox.Text = "";
        await Safe(() => VM.AddSubtaskAsync(title));
    }

    private async void SubtaskCheck_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not CheckBox { Tag: SubtaskVM s } cb) return;
        var allDone = false;
        await Safe(async () => allDone = await VM.SetSubtaskDoneAsync(s, cb.IsChecked == true));
        // 親は自動完了しない。提案のみ(仕様 3)
        if (allDone && VM.SelectedTask is { } parent &&
            await ConfirmAsync("すべてのサブタスクが完了しました。タスクも完了にしますか?", "完了にする"))
            await Safe(() => VM.SetDoneAsync(parent, true));
    }

    private async void SubtaskTitle_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is TextBox { Tag: SubtaskVM s } box)
        {
            if (string.IsNullOrWhiteSpace(box.Text)) { box.Text = s.Title; return; }
            await Safe(() => VM.RenameSubtaskAsync(s, box.Text));
        }
    }

    private async void SubtaskDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SubtaskVM s }) await Safe(() => VM.DeleteSubtaskAsync(s));
    }

    private async void SubtaskList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args) =>
        await Safe(() => VM.SaveSubtaskOrderAsync());

    // ───────── 詳細: フラグ・期限・タグ ─────────

    private async void FlagToggle_Click(object sender, RoutedEventArgs e)
    {
        if (VM.SelectedTask is { } t) await Safe(() => VM.ToggleFlagAsync(t));
    }

    private async void TodayToggle_Click(object sender, RoutedEventArgs e)
    {
        if (VM.SelectedTask is { } t) await Safe(() => VM.ToggleTodayAsync(t));
    }

    private Guid? _noticeTaskId;

    /// <summary>開始日と期限をそろえたとき、詳細ペインに短く知らせる(確認は出さない。D-033)。None なら消す。</summary>
    private void SetDateNotice(DateAdjustment adjusted)
    {
        var text = TaskDateRules.Notice(adjusted);
        DateNoticeText.Text = text;
        DateNoticeText.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        _noticeTaskId = text.Length > 0 ? VM.CurrentTask?.Id : null;
    }

    /// <summary>期限ピッカーの現在値を反映する(日付が未設定なら解除)。時刻は「時刻を指定」時のみ。</summary>
    private async Task ApplyDueAsync()
    {
        if (_loadingDetail || VM.CurrentTask == null) return;
        DateTime? date = DuePicker.Date is { } d ? d.Date : null;
        TimeSpan? time = DueTimeCheck.IsChecked == true && date != null ? DueTimePicker.Time : null;
        var adjusted = DateAdjustment.None;
        if (!await Safe(async () => adjusted = await VM.SetDueAsync(date, time)))
            await VM.LoadDetailAsync(VM.CurrentTask.Id);   // 拒否された変更を画面から取り消す
        SetDateNotice(adjusted);
    }

    private async void StartPicker_DateChanged(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args)
    {
        if (_loadingDetail || VM.CurrentTask == null) return;
        DateTime? date = args.NewDate is { } d ? d.Date : null;
        var adjusted = DateAdjustment.None;
        if (!await Safe(async () => adjusted = await VM.SetStartAsync(date)))
            await VM.LoadDetailAsync(VM.CurrentTask.Id);
        SetDateNotice(adjusted);
    }

    private async void StartClear_Click(object sender, RoutedEventArgs e)
    {
        if (VM.CurrentTask == null) return;
        var adjusted = DateAdjustment.None;
        if (!await Safe(async () => adjusted = await VM.SetStartAsync(null)))
            await VM.LoadDetailAsync(VM.CurrentTask.Id);
        SetDateNotice(adjusted);
    }

    private async void DuePicker_DateChanged(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args)
    {
        if (_loadingDetail) return;
        DueTimeCheck.IsEnabled = args.NewDate != null;
        await ApplyDueAsync();
    }

    private async void DueTimeCheck_Click(object sender, RoutedEventArgs e)
    {
        DueTimePicker.Visibility = DueTimeCheck.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        await ApplyDueAsync();
    }

    private async void DueTimePicker_TimeChanged(object? sender, EventArgs e) =>
        await ApplyDueAsync();

    private async void DueClear_Click(object sender, RoutedEventArgs e)
    {
        if (VM.CurrentTask == null) return;
        if (!await Safe(() => VM.SetDueAsync(null, null)))
            await VM.LoadDetailAsync(VM.CurrentTask.Id);
    }

    private void TagBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        var text = sender.Text.Trim();
        sender.ItemsSource = text.Length == 0
            ? null
            : VM.Tags.Where(t => t.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase))
                .Where(t => VM.TaskTags.All(x => x.Id != t.Id))
                .Select(t => t.Name).ToList();
    }

    private async void TagBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        var name = (args.ChosenSuggestion as string ?? args.QueryText ?? "").Trim();
        if (name.Length == 0) return;
        sender.Text = "";
        await Safe(() => VM.AddTagAsync(name));
    }

    private async void TagRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Tag tag }) await Safe(() => VM.RemoveTagAsync(tag));
    }

    // ───────── 詳細: 繰り返し ─────────

    private async void RecurrenceEdit_Click(object sender, RoutedEventArgs e)
    {
        var task = VM.CurrentTask;
        if (task == null) return;
        if (task.DueDate is not { } due)
        {
            await ShowMessageAsync("繰り返しには期限が必要です。先に期限を設定してください。");
            return;
        }

        var result = await RecurrenceEditor.ShowAsync(Root.XamlRoot, task.Recurrence, due);
        switch (result.Outcome)
        {
            case RecurrenceEditor.Outcome.Save:
                await Safe(() => VM.SetRecurrenceAsync(result.Rule));
                break;
            case RecurrenceEditor.Outcome.Remove:
                await Safe(() => VM.SetRecurrenceAsync(null));
                break;
        }
    }

    private async void RecurrenceClear_Click(object sender, RoutedEventArgs e)
    {
        if (VM.CurrentTask?.Recurrence == null) return;
        if (await ConfirmAsync("繰り返しを解除します。以後、完了しても次回のタスクは作成されません。", "解除"))
            await Safe(() => VM.SetRecurrenceAsync(null));
    }

    // ───────── 詳細: 通知 ─────────

    /// <summary>通知ピッカーの現在値を反映する(日付が未設定なら解除)。</summary>
    private async Task ApplyNotifyAsync()
    {
        if (_loadingDetail || VM.CurrentTask == null) return;
        DateTime? local = NotifyDatePicker.Date is { } d ? d.Date + NotifyTimePicker.Time : null;
        if (!await Safe(() => VM.SetNotifyAsync(local)))
            await VM.LoadDetailAsync(VM.CurrentTask.Id);
    }

    private async void NotifyDatePicker_DateChanged(CalendarDatePicker sender, CalendarDatePickerDateChangedEventArgs args) =>
        await ApplyNotifyAsync();

    private async void NotifyTimePicker_TimeChanged(object? sender, EventArgs e) =>
        await ApplyNotifyAsync();

    private async void QuickNotify_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: string tag } && Enum.TryParse<QuickNotify>(tag, out var kind))
            await Safe(() => VM.SetQuickNotifyAsync(kind));
    }

    private async void NotifyClear_Click(object sender, RoutedEventArgs e)
    {
        if (VM.CurrentTask?.NotifyAt == null) return;
        await Safe(() => VM.SetNotifyAsync(null));
    }

    // ───────── 設定 ─────────

    private async void SettingsButton_Click(object sender, RoutedEventArgs e)
    {
        CloseNavOverlay();   // オーバーレイの左ナビから開いた場合は、ダイアログの前に閉じる
        await SettingsDialog.ShowAsync(this, Root.XamlRoot);
    }

    /// <summary>通知の「開く」で絞り込みを内部的に解除したとき、入力欄を初期状態へ戻す。</summary>
    private void VM_FiltersReset()
    {
        SearchBox.Text = "";
        HideDoneToggle.IsChecked = false;
        TagMatchAllCheck.IsChecked = false;
        TagFilterList.SelectedItems.Clear();
    }
}
