using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using ToDo.Core;
using ToDo.Core.Models;
using ToDo.Data;

namespace ToDo.App.ViewModels;

/// <summary>メイン画面の状態と操作。ダイアログ等の UI 依存処理は View 側が担う。</summary>
public partial class MainViewModel : ObservableObject
{
    private readonly TodoService _svc;

    // 一覧の再読込が重なったとき、古い結果を捨てるための世代番号
    private int _reloadVersion;
    private readonly HashSet<Guid> _filterTagIds = new();

    public MainViewModel(TodoService svc)
    {
        _svc = svc;
        SmartViews = new ObservableCollection<SmartViewItem>
        {
            new(SmartView.Today, "今日"),
            new(SmartView.Overdue, "期限切れ"),
            new(SmartView.Flagged, "フラグ付き"),
            new(SmartView.All, "すべて"),
            new(SmartView.Review, "ふりかえり"),
        };
    }

    public ObservableCollection<NavNode> Nodes { get; } = new();
    public ObservableCollection<SmartViewItem> SmartViews { get; }
    public ObservableCollection<Tag> Tags { get; } = new();

    /// <summary>左ペインに表示するタグ(使用頻度順の上位 + 選択中。検索・「もっと見る」で変わる)。D-022。</summary>
    public BulkObservableCollection<TagVM> TagList { get; } = new();
    private Dictionary<Guid, int> _tagUsage = new();
    public BulkObservableCollection<TaskVM> Tasks { get; } = new();
    public ObservableCollection<SubtaskVM> Subtasks { get; } = new();
    public ObservableCollection<Status> GroupStatuses { get; } = new();
    public ObservableCollection<Tag> TaskTags { get; } = new();
    public ObservableCollection<AttachmentVM> Attachments { get; } = new();

    [ObservableProperty] private NavNode? _selectedNode;
    [ObservableProperty] private SmartViewItem? _selectedView;
    [ObservableProperty] private TaskVM? _selectedTask;
    [ObservableProperty] private bool _hideDone;
    [ObservableProperty] private string _keyword = "";
    [ObservableProperty] private bool _tagMatchAll;
    [ObservableProperty] private string _headerText = HeaderEmpty;
    [ObservableProperty] private bool _canQuickAdd;
    [ObservableProperty] private bool _showLocation;

    /// <summary>
    /// 「セクション別」: 一覧(グループ選択時)はセクションの見出しで分け、かんばんはセクションのレーンで分ける。
    /// 一覧とかんばんで状態を共有する(D-023)。OFF なら 1 つにまとめ、各行・カードにセクション名を表示する。
    /// </summary>
    [ObservableProperty] private bool _groupBySection = true;
    [ObservableProperty] private string _tagSearch = "";
    [ObservableProperty] private bool _showAllTags;
    [ObservableProperty] private int _hiddenTagCount;

    /// <summary>かんばん表示を選んでいるか(グループ文脈のときだけ実際に表示される)。</summary>
    [ObservableProperty] private bool _isKanban;

    /// <summary>ガントチャート表示を選んでいるか(かんばんとは同時に選べない。グループ文脈のときだけ実際に表示される。保存しない。D-033)。</summary>
    [ObservableProperty] private bool _isGantt;

    /// <summary>かんばん対象のグループ(グループ/セクション選択中)。スマートビュー選択中は null。</summary>
    public Guid? CurrentGroupId => SelectedView == null && SelectedNode != null ? SelectedNode.GroupId : null;
    public bool CanKanban => CurrentGroupId != null;

    /// <summary>ガントを使えるか(かんばんと同じ。グループまたはセクションを選択中。スマートビューでは使えない。D-033)。</summary>
    public bool CanGantt => CurrentGroupId != null;
    public bool ShowGantt => IsGantt && CanGantt;

    /// <summary>グループ(セクションではなく)を選択しているか。配下の全セクションのタスクを表示する。</summary>
    public NavNode? CurrentGroupNode => SelectedView == null && SelectedNode is { IsGroup: true } g ? g : null;

    /// <summary>グループ選択中の(かんばんでない)一覧か。</summary>
    public bool IsGroupList => CurrentGroupNode != null && !ShowKanban;

    /// <summary>未分類(システムグループ)の文脈か(一覧・かんばん)。セクションの見出し・レーン・所属表示は出さない(D-025)。</summary>
    public bool IsInboxContext => CurrentGroupId is { } gid && Nodes.FirstOrDefault(n => n.Id == gid)?.IsInbox == true;

    /// <summary>「セクション別」を実際に適用するか。未分類は内部セクションが 1 つなので、常に適用しない。</summary>
    public bool EffectiveGroupBySection => GroupBySection && !IsInboxContext;

    public bool ShowGroupedList => IsGroupList && EffectiveGroupBySection;

    /// <summary>「セクション別」トグルを出すか(グループ選択中の一覧、またはかんばん。未分類では出さない)。</summary>
    public bool ShowSectionToggle => (ShowKanban || IsGroupList || ShowGantt) && !IsInboxContext;
    public string QuickAddPlaceholder =>
        SelectedView?.View == SmartView.Today ? "未分類に追加して Enter(今日のタスクになります)"
        : SelectedView?.View == SmartView.All ? "未分類に追加して Enter"
        : IsInboxContext ? "未分類に追加して Enter"
        : CurrentGroupNode != null ? $"「{StatusRules.DefaultSectionName}」セクションに追加して Enter"
        : "タスクを追加して Enter";
    public bool ShowKanban => IsKanban && CanKanban && !IsGantt;

    /// <summary>「ふりかえり」(統計の画面)を開いているか(M16。D-031)。</summary>
    public bool IsReview => SelectedView?.View == SmartView.Review;
    public bool ShowReview => IsReview;

    /// <summary>検索・追加欄・ツールバー(一覧のための操作)を出すか。「ふりかえり」では隠す。</summary>
    public bool ShowTaskTools => !IsReview;
    public bool ShowList => !ShowKanban && !ShowGantt && !IsReview;

    /// <summary>かんばんの列(= グループのステータス、並び順どおり)。</summary>
    public ObservableCollection<Status> KanbanStatuses { get; } = new();
    public IReadOnlyList<(Guid Id, string Name)> KanbanSections =>
        CurrentGroupId is { } gid ? (Nodes.FirstOrDefault(n => n.Id == gid)?.Children.Select(c => (c.Id, c.Name)).ToList() ?? new()) : new();

    /// <summary>一覧を読み込み直した直後に通知する(かんばんの再構築用)。</summary>
    public event Action? TasksReloaded;

    /// <summary>一覧を読み直さずに、1 件だけ更新したとき(ガントがバーを描き直す)。</summary>
    public event Action? TaskUpdated;

    /// <summary>通知日時が変わった(スケジューラの待機を再計算させる)。</summary>
    public event Action? NotifyScheduleChanged;

    /// <summary>タグ一覧(TagList)を入れ替える直前/直後。View 側が選択状態を保つために使う。</summary>
    public event Action? TagListUpdating;
    public event Action? TagListUpdated;

    /// <summary>タグが多い(「もっと見る」・検索ボックスを出す)か。</summary>
    public bool HasManyTags => Tags.Count > TagListRules.DefaultTopCount;
    public bool ShowMoreTagsButton => HasManyTags && string.IsNullOrWhiteSpace(TagSearch) && (ShowAllTags || HiddenTagCount > 0);
    public string MoreTagsText => ShowAllTags ? "上位のみ表示" : $"もっと見る({HiddenTagCount})";
    public IReadOnlySet<Guid> FilterTagIds => _filterTagIds;

    /// <summary>絞り込み(検索・タグ・完了非表示)を内部的に解除した。View 側の入力欄を初期状態へ戻す。</summary>
    public event Action? FiltersReset;

    private const string HeaderEmpty = "セクションまたはビューを選択してください";

    /// <summary>選択中のセクション(グループ選択時・ビュー選択時は null)。</summary>
    public NavNode? CurrentSection => SelectedView == null && SelectedNode is { IsGroup: false } n ? n : null;

    public TaskItem? CurrentTask { get; private set; }

    /// <summary>タグ・キーワードで絞り込み中か。</summary>
    private bool HasFilter => _filterTagIds.Count > 0 || !string.IsNullOrWhiteSpace(Keyword);

    // ───────── 読み込み ─────────

    public async Task LoadAsync(Guid? selectSectionId = null)
    {
        await _svc.GetOrCreateInboxAsync();   // 未分類(システムグループ)は常に存在させる(D-025)
        var groups = await _svc.GetGroupsAsync();

        // TreeView はコレクションを作り直すと展開状態を失うため、既存ノードを再利用してその場で同期する
        SyncNodes(Nodes, groups.Select(g => (g.Id, g.Name)).ToList(),
            (id, name) =>
            {
                var grp = groups.First(x => x.Id == id);
                return new NavNode
                {
                    Id = id, GroupId = id, IsGroup = true, Name = name, IsInbox = grp.IsSystem,
                    InboxSectionId = grp.IsSystem ? grp.Sections.FirstOrDefault()?.Id ?? Guid.Empty : Guid.Empty,
                };
            });
        foreach (var g in groups)
        {
            var gn = Nodes.First(n => n.Id == g.Id);
            gn.Color = g.Color;                                  // グループの色(左ペインの色丸)
            // 未分類の内部セクションは左ペインに出さない(「未分類」グループと「未分類」セクションの混同を避ける)
            if (g.IsSystem) continue;
            SyncNodes(gn.Children, g.Sections.Select(s => (s.Id, s.Name)).ToList(),
                (id, name) => new NavNode { Id = id, GroupId = g.Id, IsGroup = false, Name = name });
        }

        NavNode? toSelect = selectSectionId is { } sid
            ? Nodes.FirstOrDefault(n => n.IsInbox && n.InboxSectionId == sid) ?? Nodes.SelectMany(g => g.Children).FirstOrDefault(s => s.Id == sid)
            : SelectedNode is { } cur ? FindNode(cur.Id) : null;
        if (toSelect != null) Nodes.First(g => g.Id == toSelect.GroupId).IsExpanded = true;

        await ReloadTagsAsync();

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

    /// <summary>現在の選択(ビュー or セクション)と絞り込み条件から一覧用フィルターを作る。表示対象が無ければ null。</summary>
    private TaskFilter? BuildFilter()
    {
        if (IsReview) return null;     // ふりかえり: タスクの一覧は出さない(統計の画面)
        var f = new TaskFilter
        {
            TagIds = _filterTagIds.ToList(),
            TagMode = TagMatchAll ? TagMatchMode.All : TagMatchMode.Any,
            Keyword = Keyword,
            HideDone = HideDone,
        };
        if (_activeDay is { } day)
        {
            // 日付での絞り込み(D-032): 「すべて」の範囲で、その日に完了した / その日が予定のタスクだけ(完了を隠す設定は使わない)
            f.View = SmartView.All;
            f.HideDone = false;
            if (day.Kind == DayFilterKind.Completed) f.CompletedOn = day.Date; else f.PlannedOn = day.Date;
            return f;
        }
        if (ShowKanban && CurrentGroupId is { } gid)
        {
            // かんばん: グループの全セクションのタスクを列内の並び順で取得する
            f.GroupId = gid;
            f.OrderForKanban = true;
        }
        else if (SelectedView is { } v) f.View = v.View;
        else if (CurrentSection is { } s) f.SectionId = s.Id;
        else if (CurrentGroupNode is { } gn) f.GroupId = gn.Id;     // グループ: 配下の全セクション
        else if (HasFilter) f.View = SmartView.All;       // 選択なしでも検索・タグ絞り込みは全体が対象
        else return null;
        return f;
    }

    private LayoutMode _layout = LayoutMode.Wide;

    /// <summary>
    /// ウィンドウ幅のレイアウトを知らせる。狭いときは、見出しと一覧の行からグループ名を外してセクション名だけにし、
    /// 行のタイトルの下の段の分け方も変える(広い: 1 段 / 中: 2 段 / 狭い: 3 段)。変わったときだけ組み直す。
    /// </summary>
    public void SetLayoutMode(LayoutMode layout)
    {
        if (_layout == layout) return;
        _layout = layout;
        foreach (var t in Tasks) t.ApplyLayout(layout);
        HeaderText = BuildHeader();
    }

    private string BuildHeader()
    {
        if (_activeDay is { } day) return DayFilterRules.Title(day.Kind, day.Date);
        if (ShowKanban && Nodes.FirstOrDefault(x => x.Id == CurrentGroupId) is { } kg) return kg.Name + " — かんばん";
        if (ShowGantt && Nodes.FirstOrDefault(x => x.Id == CurrentGroupId) is { } gg) return gg.Name + " — ガント";
        if (SelectedView is { } v) return v.Name;
        if (CurrentSection is { } s)
        {
            var g = Nodes.FirstOrDefault(x => x.Id == s.GroupId);
            return g == null || _layout == LayoutMode.Narrow ? s.Name : $"{g.Name} / {s.Name}";   // 狭いときはセクション名だけ
        }
        if (SelectedNode is { IsGroup: true } grp) return grp.Name;
        return HasFilter ? "検索結果" : HeaderEmpty;
    }

    public async Task ReloadTasksAsync()
    {
        var version = ++_reloadVersion;
        var keep = SelectedTask?.Id;
        var filter = BuildFilter();
        var items = filter == null ? new List<TaskItem>() : await _svc.QueryTasksAsync(filter);
        if (version != _reloadVersion) return;   // より新しい再読込が始まっている

        // 横断ビュー(ビュー選択・検索)では各行に所属(グループ / セクション)を表示する。
        // かんばんはセクション別レーンでなければ、カードに所属セクションを表示する
        // グループの一覧はセクション名だけを表示する(見出し付きなら見出しに出るため行には出さない)
        var showLocation = IsInboxContext ? false
            : ShowKanban ? !GroupBySection
            : IsGroupList ? !GroupBySection
            : SelectedView != null || CurrentSection == null;

        // かんばんの列(ステータス)は一覧と同じタイミングで読み直す
        List<Status>? statuses = null;
        if (ShowKanban && CurrentGroupId is { } gid) statuses = await _svc.GetStatusesAsync(gid);
        if (version != _reloadVersion) return;

        // 10,000 件でも変更通知を 1 回にまとめて入れ替える
        Tasks.ReplaceAll(items.Select(t => new TaskVM(t, showLocation, sectionOnly: ShowKanban || IsGroupList, layout: _layout)).ToList());
        KanbanStatuses.Clear();
        if (statuses != null) foreach (var s in statuses) KanbanStatuses.Add(s);
        ShowLocation = showLocation;
        HeaderText = BuildHeader();
        // 「今日」「すべて」からも追加できる(未分類へ。D-025)。期限切れ・フラグ付きでは追加できない
        CanQuickAdd = _activeDay == null && (CurrentSection != null || CurrentGroupNode != null || SelectedView?.View is SmartView.Today or SmartView.All);

        SelectedTask = Tasks.FirstOrDefault(t => t.Id == keep);
        if (SelectedTask == null) await LoadDetailAsync(null);
        TasksReloaded?.Invoke();
        await RefreshCountsAsync();
    }

    private void NotifyKanbanState()
    {
        OnPropertyChanged(nameof(CurrentGroupId));
        OnPropertyChanged(nameof(CanKanban));
        OnPropertyChanged(nameof(CanGantt));
        OnPropertyChanged(nameof(ShowGantt));
        OnPropertyChanged(nameof(ShowKanban));
        OnPropertyChanged(nameof(ShowList));
        OnPropertyChanged(nameof(IsReview));
        OnPropertyChanged(nameof(ShowReview));
        OnPropertyChanged(nameof(ShowTaskTools));
        OnPropertyChanged(nameof(KanbanSections));
        OnPropertyChanged(nameof(CurrentGroupNode));
        OnPropertyChanged(nameof(IsGroupList));
        OnPropertyChanged(nameof(ShowGroupedList));
        OnPropertyChanged(nameof(ShowSectionToggle));
        OnPropertyChanged(nameof(IsInboxContext));
        OnPropertyChanged(nameof(EffectiveGroupBySection));
        OnPropertyChanged(nameof(QuickAddPlaceholder));
    }

    partial void OnGroupBySectionChanged(bool value)
    {
        OnPropertyChanged(nameof(EffectiveGroupBySection));
        OnPropertyChanged(nameof(ShowGroupedList));
        if (_startupRestored) _ = SaveGroupBySectionAsync(value);
        _ = ReloadTasksAsync();
    }

    private async Task SaveGroupBySectionAsync(bool value)
    {
        try { await _svc.SetSettingAsync(SettingKeys.GroupBySection, GroupBySectionRules.Serialize(value)); }
        catch (Exception ex) { AppLog.Error("GroupBySection.Save", ex); }
    }

    partial void OnIsKanbanChanged(bool value)
    {
        if (value && IsGantt) { IsGantt = false; return; }     // かんばんとガントは同時に選べない(IsGantt の変更が読み直す)
        NotifyKanbanState();
        _ = ReloadTasksAsync();
    }

    partial void OnIsGanttChanged(bool value)
    {
        if (value && IsKanban) IsKanban = false;               // 同上(かんばんを外す)
        NotifyKanbanState();
        _ = ReloadTasksAsync();
    }


    public async Task RefreshCountsAsync()
    {
        foreach (var item in SmartViews)
            if (item.View != SmartView.Review) item.Count = await _svc.CountAsync(item.View);     // ふりかえりは件数を持たない
        await RefreshTodayProgressAsync();
        await RefreshReviewAsync();
    }

    // ───────── 今日の消化状況(M13。D-030) ─────────

    private int _progressVersion;

    /// <summary>「今日」ビューを開いているときだけ、進捗リング + 直近 7 日の棒を出す。</summary>
    [ObservableProperty] private bool _showTodayProgress;

    public TodayProgress CurrentTodayProgress { get; private set; }
    public IReadOnlyList<DayCount> DailyCounts { get; private set; } = Array.Empty<DayCount>();

    /// <summary>進捗・日別の完了数を表示用に更新した(ウィンドウが描き直す)。</summary>
    public event Action? TodayProgressUpdated;

    // ───────── 日付での絞り込み(M13・M16 のクリック。D-032) ─────────

    private sealed record DayFilter(DayFilterKind Kind, DateTime Date, SmartView ReturnView);

    private DayFilter? _activeDay;
    private bool _keepDayFilter;

    /// <summary>日付で絞り込み中か(一覧の上にバナー「解除」を出し、完了を隠す・追加欄は使えない)。</summary>
    public bool HasDayFilter => _activeDay != null;
    public bool NoDayFilter => _activeDay == null;
    public string DayFilterBanner => _activeDay == null ? "" : DayFilterRules.Banner(_activeDay.ReturnView);

    private void NotifyDayFilter()
    {
        OnPropertyChanged(nameof(HasDayFilter));
        OnPropertyChanged(nameof(NoDayFilter));
        OnPropertyChanged(nameof(DayFilterBanner));
    }

    /// <summary>
    /// 指定した日の、完了した / 予定のタスクだけに絞って、「すべて」の一覧に表示する。戻る先は、開いたビュー
    /// (「ふりかえり」か「今日」。他のビューからは「今日」)。ほかのビュー・グループを選ぶと絞り込みは外れる。
    /// </summary>
    public async Task ShowDayAsync(DayFilterKind kind, DateTime date)
    {
        _activeDay = new DayFilter(kind, date.Date, DayFilterRules.ReturnViewFor(SelectedView?.View));
        NotifyDayFilter();
        var all = SmartViews.First(v => v.View == SmartView.All);
        if (ReferenceEquals(SelectedView, all)) await ReloadTasksAsync();
        else
        {
            _keepDayFilter = true;      // ビューの切り替え(OnSelectedViewChanged)で絞り込みを外さない
            SelectedView = all;
        }
    }

    /// <summary>日付での絞り込みを外して、戻る先のビュー(「ふりかえり」/「今日」)を開く。</summary>
    public async Task ClearDayFilterAsync()
    {
        if (_activeDay is not { } day) return;
        _activeDay = null;
        NotifyDayFilter();
        var target = SmartViews.First(v => v.View == day.ReturnView);
        if (ReferenceEquals(SelectedView, target)) await ReloadTasksAsync();
        else SelectedView = target;
    }

    // ───────── 「ふりかえり」ビュー(M16。D-031) ─────────

    private int _reviewVersion;

    /// <summary>「ふりかえり」に表示するデータ(今日の消化状況・ヒートマップ)。</summary>
    public ReviewData? Review { get; private set; }

    /// <summary>「ふりかえり」のデータを更新した(ウィンドウが描き直す)。</summary>
    public event Action? ReviewUpdated;

    /// <summary>
    /// 「ふりかえり」を開いているときだけ、設定(表示期間・週の開始曜日。<see cref="UiSettings"/>)に従って集計する。
    /// 一覧を読み直すたびと、設定を変えたときに呼ぶ。
    /// </summary>
    public async Task RefreshReviewAsync()
    {
        var version = ++_reviewVersion;
        if (!IsReview) return;
        var today = DateTime.Now.Date;
        var layout = HeatmapRules.Layout(today, UiSettings.HeatmapMonths, UiSettings.WeekStart);
        var from = layout.RangeStart;
        var lastDay = layout.Weeks[^1].Cells[6].Date;      // 表示する最後の日(今日から 4 週先を含む週の最後)
        var progress = await _svc.GetTodayProgressAsync();
        var daily = await _svc.GetDailyCompletedAsync();
        var completed = await _svc.GetCompletedCountsAsync(from, today);
        var planned = await _svc.GetPlannedCountsAsync(from, lastDay);
        if (version != _reviewVersion || !IsReview) return;   // より新しい更新が始まっている / 別の画面へ移った
        Review = new ReviewData(progress, daily, layout, UiSettings.WeekStart,
            completed, HeatmapRules.Max(completed, from, today), planned, HeatmapRules.Max(planned, from, lastDay));
        ReviewUpdated?.Invoke();
    }

    /// <summary>完了・未完了・追加・削除・日付の変更など、一覧を読み直すたびに呼ばれる(<see cref="RefreshCountsAsync"/> から)。</summary>
    public async Task RefreshTodayProgressAsync()
    {
        var version = ++_progressVersion;
        if (SelectedView?.View != SmartView.Today)
        {
            ShowTodayProgress = false;
            return;
        }
        var progress = await _svc.GetTodayProgressAsync();
        var daily = await _svc.GetDailyCompletedAsync();
        if (version != _progressVersion) return;   // より新しい更新が始まっている
        CurrentTodayProgress = progress;
        DailyCounts = daily;
        ShowTodayProgress = true;
        TodayProgressUpdated?.Invoke();
    }

    // ───────── ペインの開閉(D-022) ─────────

    public async Task<(bool NavCollapsed, bool DetailOpen)> LoadLayoutAsync() =>
        (await _svc.GetBoolSettingAsync(SettingKeys.NavCollapsed, false),
         await _svc.GetBoolSettingAsync(SettingKeys.DetailOpen, true));

    public async Task SaveLayoutAsync(bool navCollapsed, bool detailOpen)
    {
        try
        {
            await _svc.SetBoolSettingAsync(SettingKeys.NavCollapsed, navCollapsed);
            await _svc.SetBoolSettingAsync(SettingKeys.DetailOpen, detailOpen);
        }
        catch (Exception ex) { AppLog.Error("Layout.Save", ex); }   // 保存に失敗しても操作は続ける
    }

    // ───────── ショートカット(D-022) ─────────

    public async Task<Dictionary<ShortcutCommand, KeyChord>> LoadShortcutsAsync() =>
        ShortcutRules.Parse(await _svc.GetSettingAsync(SettingKeys.Shortcuts, ""));

    public Task SaveShortcutsAsync(IReadOnlyDictionary<ShortcutCommand, KeyChord> map) =>
        _svc.SetSettingAsync(SettingKeys.Shortcuts, ShortcutRules.Serialize(map));

    // ───────── 起動時の画面(D-022) ─────────

    private bool _startupRestored;

    /// <summary>設定に従って、起動時に開く画面(最後の画面 / 今日 / すべて)を選択する。LoadAsync の後に 1 回呼ぶ。</summary>
    public async Task RestoreStartupViewAsync()
    {
        var mode = StartupViewRules.ParseMode(await _svc.GetSettingAsync(SettingKeys.StartupView, "last"));
        var last = await _svc.GetSettingAsync(SettingKeys.LastView, "");
        // 一覧とかんばんで共有する「セクション別」。新しい設定が無ければ旧設定(group_list_mode)から移行する
        GroupBySection = GroupBySectionRules.Resolve(
            await _svc.GetSettingAsync(SettingKeys.GroupBySection, ""),
            await _svc.GetSettingAsync(SettingKeys.GroupListMode, ""));
        var target = StartupViewRules.Resolve(mode, last, id => FindNode(id) != null);

        if (target.NodeId is { } nodeId && FindNode(nodeId) is { } node)
        {
            Nodes.First(g => g.Id == node.GroupId).IsExpanded = true;
            SelectedNode = node;
        }
        else SelectedView = SmartViews.First(v => v.View == (target.View ?? SmartView.Today));

        _startupRestored = true;   // 復元が済むまでは、途中の選択変更を「最後の画面」として保存しない
    }

    /// <summary>今開いている画面を「最後の画面」として保存する(失敗しても操作は続ける)。</summary>
    private void SaveLastView()
    {
        if (!_startupRestored) return;
        string? value = SelectedView != null ? StartupViewRules.EncodeView(SelectedView.View)
            : SelectedNode != null ? StartupViewRules.EncodeNode(SelectedNode.Id) : null;
        if (value == null) return;
        _ = SaveLastViewAsync(value);
    }

    private async Task SaveLastViewAsync(string value)
    {
        try { await _svc.SetSettingAsync(SettingKeys.LastView, value); }
        catch (Exception ex) { AppLog.Error("LastView.Save", ex); }
    }

    partial void OnSelectedNodeChanged(NavNode? value)
    {
        if (_activeDay != null) { _activeDay = null; NotifyDayFilter(); }
        // ツリーとスマートビューは排他的に選択する
        if (value != null && SelectedView != null) SelectedView = null;
        if (value != null) SaveLastView();
        NotifyKanbanState();
        SelectedTask = null;
        _ = ReloadTasksAsync();
    }

    partial void OnSelectedViewChanged(SmartViewItem? value)
    {
        if (_keepDayFilter) _keepDayFilter = false;
        else if (_activeDay != null) { _activeDay = null; NotifyDayFilter(); }
        if (value != null && SelectedNode != null) SelectedNode = null;
        if (value != null) SaveLastView();
        NotifyKanbanState();
        SelectedTask = null;
        _ = ReloadTasksAsync();
    }

    partial void OnSelectedTaskChanged(TaskVM? value) => _ = LoadDetailAsync(value?.Id);

    public async Task LoadDetailAsync(Guid? taskId)
    {
        Subtasks.Clear();
        GroupStatuses.Clear();
        TaskTags.Clear();
        Attachments.Clear();
        CurrentTask = taskId == null ? null : await _svc.GetTaskAsync(taskId.Value);
        if (CurrentTask != null)
        {
            foreach (var s in CurrentTask.Subtasks) Subtasks.Add(new SubtaskVM(s));
            foreach (var g in CurrentTask.Tags.OrderBy(g => g.Name)) TaskTags.Add(g);
            foreach (var a in CurrentTask.Attachments.OrderBy(a => a.CreatedAt))
                Attachments.Add(new AttachmentVM(a, _svc.GetAttachmentFullPath(a)));
            var groupId = CurrentTask.Section?.GroupId ?? Guid.Empty;
            foreach (var st in await _svc.GetStatusesAsync(groupId)) GroupStatuses.Add(st);
        }
        OnPropertyChanged(nameof(CurrentTask));
    }

    // ───────── 絞り込み(タグ・キーワード) ─────────

    public async Task SetKeywordAsync(string keyword)
    {
        keyword = (keyword ?? "").Trim();
        if (keyword == Keyword) return;
        Keyword = keyword;
        await ReloadTasksAsync();
    }

    public async Task SetTagFilterAsync(IEnumerable<Guid> tagIds, bool matchAll)
    {
        _filterTagIds.Clear();
        foreach (var id in tagIds) _filterTagIds.Add(id);
        TagMatchAll = matchAll;
        await ReloadTasksAsync();
    }

    public async Task ReloadTagsAsync()
    {
        var tags = await _svc.GetTagsAsync();
        _tagUsage = await _svc.GetTagUsageAsync();
        // 名前変更・削除・追加を反映する(Tags は入力補完用。左ペインの一覧は TagList)
        Tags.Clear();
        foreach (var t in tags) Tags.Add(t);
        _filterTagIds.RemoveWhere(id => tags.All(t => t.Id != id));
        RebuildTagList();
    }

    partial void OnTagSearchChanged(string value) => RebuildTagList();
    partial void OnShowAllTagsChanged(bool value) => RebuildTagList();

    /// <summary>検索語・全件表示・使用件数・選択中のタグから、左ペインに出すタグを決め直す。</summary>
    public void RebuildTagList()
    {
        var entries = Tags.Select(t => new TagListEntry(t.Id, t.Name, _tagUsage.GetValueOrDefault(t.Id))).ToList();
        var result = TagListRules.Select(entries, _filterTagIds, TagSearch, ShowAllTags);
        var byId = Tags.ToDictionary(t => t.Id);

        TagListUpdating?.Invoke();
        TagList.ReplaceAll(result.Items.Select(e => new TagVM(byId[e.Id], e.Count)));
        HiddenTagCount = result.HiddenCount;
        TagListUpdated?.Invoke();

        OnPropertyChanged(nameof(HasManyTags));
        OnPropertyChanged(nameof(ShowMoreTagsButton));
        OnPropertyChanged(nameof(MoreTagsText));
    }

    /// <summary>タグが付いているタスクの数(削除の確認表示用)。</summary>
    public int TagUsageCount(Guid tagId) => _tagUsage.GetValueOrDefault(tagId);

    /// <summary>タグの名前を変更する。付いているすべてのタスクに反映される。</summary>
    public async Task RenameTagAsync(Guid tagId, string name)
    {
        await _svc.RenameTagAsync(tagId, name);
        await AfterTagChangedAsync();
    }

    /// <summary>タグを削除する。付いているすべてのタスクから外れる(絞り込み中なら条件からも外れる)。</summary>
    public async Task DeleteTagAsync(Guid tagId)
    {
        await _svc.DeleteTagAsync(tagId);
        await AfterTagChangedAsync();
    }

    private async Task AfterTagChangedAsync()
    {
        await ReloadTagsAsync();
        await ReloadTasksAsync();   // 一覧の行のタグ表示・絞り込み結果を更新
        if (CurrentTask != null) await LoadDetailAsync(CurrentTask.Id);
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
        HeaderText = BuildHeader();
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
        if (siblings[i].IsInbox || siblings[j].IsInbox) return;   // 未分類は先頭に固定
        (siblings[i], siblings[j]) = (siblings[j], siblings[i]);
        var ids = siblings.Select(n => n.Id).ToList();
        if (node.IsGroup) await _svc.ReorderGroupsAsync(ids);
        else await _svc.ReorderSectionsAsync(node.GroupId, ids);
        await LoadAsync(CurrentSection?.Id ?? (node.IsGroup ? null : node.Id));
    }

    /// <summary>全セクションを「グループ / セクション」形式で列挙(移動先選択用)。</summary>
    public IEnumerable<(Guid SectionId, string Label)> AllSections() =>
        Nodes.Where(g => g.IsInbox && g.InboxSectionId != Guid.Empty).Select(g => (g.InboxSectionId, g.Name))   // 未分類は「未分類」だけ(「未分類 / 未分類」としない)
            .Concat(Nodes.SelectMany(g => g.Children.Select(s => (s.Id, $"{g.Name} / {s.Name}"))));

    // ───────── タスク ─────────

    public async Task AddTaskAsync(string title)
    {
        // 「今日」「すべて」: 未分類に追加する。「今日」で追加したものは今日のタスクにも設定する(D-025)
        if (SelectedView is { View: SmartView.Today or SmartView.All } view)
        {
            var added = await _svc.CreateInboxTaskAsync(title, today: view.View == SmartView.Today);
            await ReloadTasksAsync();
            SelectedTask = Tasks.FirstOrDefault(x => x.Id == added.Id);
            return;
        }

        Guid sectionId;
        if (CurrentSection is { } sec) sectionId = sec.Id;
        else if (CurrentGroupNode is { } group)
        {
            // グループ上から追加したタスクは「未分類」セクションへ(無ければ作る。D-022)
            var uncategorized = await _svc.GetOrCreateDefaultSectionAsync(group.Id);
            if (!group.Children.Any(c => c.Id == uncategorized.Id)) await LoadAsync();   // 新しいセクションをツリーへ反映
            sectionId = uncategorized.Id;
        }
        else return;
        var t = await _svc.CreateTaskAsync(sectionId, title);
        await ReloadTasksAsync();
        SelectedTask = Tasks.FirstOrDefault(x => x.Id == t.Id);
    }

    /// <summary>
    /// 貼り付けた複数行のテキストから、複数のタスクを追加する(M10-3)。追加先は <see cref="AddTaskAsync"/> と同じ
    /// (「今日」「すべて」は未分類、グループ・セクションはその中)。追加した件数を返す。
    /// </summary>
    public async Task<int> AddTasksAsync(IReadOnlyList<ParsedTask> items)
    {
        if (items.Count == 0) return 0;
        List<Guid> created;
        if (SelectedView is { View: SmartView.Today or SmartView.All } view)
            created = await _svc.CreateInboxTasksAsync(items, today: view.View == SmartView.Today);
        else if (CurrentSection is { } sec)
            created = await _svc.CreateTasksAsync(sec.Id, items);
        else if (CurrentGroupNode is { } group)
        {
            var uncategorized = await _svc.GetOrCreateDefaultSectionAsync(group.Id);
            if (!group.Children.Any(c => c.Id == uncategorized.Id)) await LoadAsync();
            created = await _svc.CreateTasksAsync(uncategorized.Id, items);
        }
        else return 0;
        await ReloadTasksAsync();
        return created.Count;
    }

    /// <summary>グループの色を変える(左ペインの色丸)。</summary>
    public async Task SetGroupColorAsync(Guid groupId, string hex)
    {
        await _svc.SetGroupColorAsync(groupId, hex);
        if (Nodes.FirstOrDefault(n => n.Id == groupId) is { } node) node.Color = GroupColorRules.Normalize(hex);
    }

    // ───────── テーマ(M12。D-028) ─────────

    public async Task<(ThemeMode Mode, ThemePreset Preset)> LoadThemeAsync() =>
        (ThemeRules.ParseMode(await _svc.GetSettingAsync(SettingKeys.ThemeMode, "")),
         ThemeRules.ParsePreset(await _svc.GetSettingAsync(SettingKeys.ThemePreset, "")));

    public async Task SaveThemeAsync(ThemeMode mode, ThemePreset preset)
    {
        try
        {
            await _svc.SetSettingAsync(SettingKeys.ThemeMode, ThemeRules.ModeToString(mode));
            await _svc.SetSettingAsync(SettingKeys.ThemePreset, ThemeRules.PresetToString(preset));
        }
        catch (Exception ex) { AppLog.Error("Theme.Save", ex); }   // 保存に失敗しても表示は変えたまま続ける
    }

    // ───────── 週の開始曜日(M16-1。D-031) ─────────

    public async Task<DayOfWeek> LoadWeekStartAsync() =>
        WeekStartRules.Parse(await _svc.GetSettingAsync(SettingKeys.WeekStart, ""));

    public async Task SaveWeekStartAsync(DayOfWeek start)
    {
        try { await _svc.SetSettingAsync(SettingKeys.WeekStart, WeekStartRules.Serialize(start)); }
        catch (Exception ex) { AppLog.Error("WeekStart.Save", ex); }   // 保存に失敗しても表示は変えたまま続ける
    }

    // ───────── 画面の密度(D-034) ─────────

    public async Task<UiDensity> LoadDensityAsync() =>
        DensityRules.Parse(await _svc.GetSettingAsync(SettingKeys.UiDensity, ""));

    public async Task SaveDensityAsync(UiDensity density)
    {
        try { await _svc.SetSettingAsync(SettingKeys.UiDensity, DensityRules.Serialize(density)); }
        catch (Exception ex) { AppLog.Error("Density.Save", ex); }
    }

    // ───────── ヒートマップの表示期間(M16。D-031) ─────────

    public async Task<int> LoadHeatmapMonthsAsync() =>
        HeatmapRules.ParseMonths(await _svc.GetSettingAsync(SettingKeys.HeatmapMonths, ""));

    public async Task SaveHeatmapMonthsAsync(int months)
    {
        try { await _svc.SetSettingAsync(SettingKeys.HeatmapMonths, HeatmapRules.SerializeMonths(months)); }
        catch (Exception ex) { AppLog.Error("HeatmapMonths.Save", ex); }   // 保存に失敗しても表示は変えたまま続ける
    }

    // ───────── CSV・Markdown(M10-4・M11。D-024) ─────────

    /// <summary>CSV の行を、グループへタスクとして追加する。ツリー(新しいセクション)と一覧を読み直す。</summary>
    public async Task<CsvImportResult> ImportCsvAsync(Guid groupId, IReadOnlyList<CsvImportRow> rows)
    {
        var result = await _svc.ImportCsvAsync(groupId, rows);
        await LoadAsync();
        return result;
    }

    public Task<List<CsvTask>> GetCsvTasksAsync(Guid groupId, Guid? sectionId) => _svc.GetCsvTasksAsync(groupId, sectionId);

    public Task<MdGroup> GetMarkdownGroupAsync(Guid groupId, Guid? sectionId) => _svc.GetMarkdownGroupAsync(groupId, sectionId);

    // ───────── 複数選択・一括操作(M10。D-024) ─────────

    private readonly List<TaskVM> _selectedTasks = new();

    /// <summary>一覧で選択中のタスク(複数選択)。</summary>
    public IReadOnlyList<TaskVM> SelectedTasks => _selectedTasks;

    [ObservableProperty] private int _selectedCount;

    /// <summary>2 件以上を選択している(個別の詳細ではなく、一括操作を出す)。</summary>
    public bool IsBulk => SelectedCount > 1;
    public string BulkText => $"{SelectedCount} 件を選択中";

    partial void OnSelectedCountChanged(int value)
    {
        OnPropertyChanged(nameof(IsBulk));
        OnPropertyChanged(nameof(BulkText));
    }

    /// <summary>一覧の選択が変わった。1 件なら通常の詳細、2 件以上なら詳細を空にして一括操作を出す。</summary>
    public void SetSelection(IReadOnlyList<TaskVM> items)
    {
        _selectedTasks.Clear();
        _selectedTasks.AddRange(items);
        SelectedCount = items.Count;
        if (items.Count == 1) SelectedTask = items[0];
        else if (items.Count > 1) SelectedTask = null;
    }

    /// <summary>一覧の再読込などで選択が外れたことを反映する(SelectedTask は変えない)。</summary>
    public void ClearSelectionState()
    {
        _selectedTasks.Clear();
        SelectedCount = 0;
    }

    public bool IsInSelection(TaskVM t) => _selectedTasks.Contains(t);

    private List<Guid> SelectedIds() => _selectedTasks.Select(t => t.Id).ToList();

    private async Task<BulkResult> AfterBulkAsync(BulkResult result, bool tagsChanged = false)
    {
        await ReloadTasksAsync();
        if (tagsChanged) await ReloadTagsAsync();
        NotifyScheduleChanged?.Invoke();
        return result;
    }

    public async Task<BulkResult> BulkCompleteAsync() => await AfterBulkAsync(await _svc.CompleteTasksAsync(SelectedIds()));
    public async Task<BulkResult> BulkReopenAsync() => await AfterBulkAsync(await _svc.ReopenTasksAsync(SelectedIds()));
    public async Task<BulkResult> BulkDeleteAsync() => await AfterBulkAsync(await _svc.DeleteTasksAsync(SelectedIds()), tagsChanged: true);
    public async Task<BulkResult> BulkMoveAsync(Guid sectionId) => await AfterBulkAsync(await _svc.MoveTasksAsync(SelectedIds(), sectionId));
    public async Task<BulkResult> BulkFlagAsync(bool flag) => await AfterBulkAsync(await _svc.SetTasksFlagAsync(SelectedIds(), flag));
    public async Task<BulkResult> BulkDueAsync(DateTime? due, bool hasTime) => await AfterBulkAsync(await _svc.SetTasksDueAsync(SelectedIds(), due, hasTime));
    public async Task<BulkResult> BulkTodayAsync(bool on) => await AfterBulkAsync(await _svc.SetTasksTodayAsync(SelectedIds(), on));

    /// <summary>選択全体の完了 / 未完了の切り替え(Space)。すべて完了済みなら未完了へ、そうでなければ完了にする。</summary>
    public Task<BulkResult> BulkToggleDoneAsync() =>
        _selectedTasks.All(t => t.IsDone) ? BulkReopenAsync() : BulkCompleteAsync();

    /// <summary>
    /// 完了/未完了を切り替える。繰り返しタスクを未完了へ戻す場合、生成済みの次回タスクが既にあれば true を返す
    /// (次回タスクは自動では削除しないため、View 側で注意を表示する)。
    /// </summary>
    public async Task<bool> SetDoneAsync(TaskVM vm, bool done)
    {
        var hadSuccessor = false;
        if (done) await _svc.CompleteTaskAsync(vm.Id);
        else
        {
            hadSuccessor = await _svc.HasSuccessorAsync(vm.Id);
            await _svc.ReopenTaskAsync(vm.Id);
        }
        await RefreshTaskAsync(vm.Id);
        return hadSuccessor;
    }

    /// <summary>繰り返しを設定する(null で解除)。詳細ペインと一覧を更新する。</summary>
    public async Task SetRecurrenceAsync(Recurrence? rule)
    {
        if (CurrentTask == null) return;
        var id = CurrentTask.Id;
        await _svc.SetRecurrenceAsync(id, rule);
        await RefreshTaskAsync(id);
    }

    /// <summary>「今日のタスク」に設定する / 外す。</summary>
    public async Task ToggleTodayAsync(TaskVM vm)
    {
        await _svc.SetTaskTodayAsync(vm.Id, !vm.IsToday);
        await RefreshTaskAsync(vm.Id);
    }

    public async Task ToggleFlagAsync(TaskVM vm)
    {
        await _svc.SetFlagAsync(vm.Id, !vm.Flag);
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

    /// <summary>期限を設定する(date が null で解除)。time が null なら日付のみ。開始日を期限の日に揃えたかどうかを返す(D-033)。</summary>
    public async Task<DateAdjustment> SetDueAsync(DateTime? date, TimeSpan? time)
    {
        if (CurrentTask == null) return DateAdjustment.None;
        var id = CurrentTask.Id;
        DateTime? due = date is { } d ? d.Date + (time ?? TimeSpan.Zero) : null;
        var adjusted = await _svc.SetDueAsync(id, due, hasTime: time != null && due != null);
        await RefreshTaskAsync(id);
        return adjusted;
    }

    /// <summary>開始日を設定する(date が null で解除)。期限を開始日の日に揃えたかどうかを返す(D-033)。</summary>
    public async Task<DateAdjustment> SetStartAsync(DateTime? date)
    {
        if (CurrentTask == null) return DateAdjustment.None;
        var id = CurrentTask.Id;
        var adjusted = await _svc.SetStartAsync(id, date?.Date);
        await RefreshTaskAsync(id);
        return adjusted;
    }

    /// <summary>ガントの編集(ドラッグ・キーボード)で、開始日と期限を一度に保存する。直前の値を返す(Undo 用。M14 G4)。</summary>
    public async Task<TaskDates> SetDatesAsync(Guid taskId, DateTime? start, DateTime? due)
    {
        var previous = await _svc.SetTaskDatesAsync(taskId, start, due);
        await RefreshTaskAsync(taskId);
        return previous;
    }

    /// <summary>直前の開始日・期限へ戻す(ガントの Undo)。</summary>
    public async Task RestoreDatesAsync(Guid taskId, TaskDates dates)
    {
        await _svc.SetTaskDatesAsync(taskId, dates);
        await RefreshTaskAsync(taskId);
    }

    public async Task AddTagAsync(string name)
    {
        if (CurrentTask == null || string.IsNullOrWhiteSpace(name)) return;
        var id = CurrentTask.Id;
        await _svc.AddTagToTaskAsync(id, name);
        await ReloadTagsAsync();
        await RefreshTaskAsync(id);
    }

    public async Task RemoveTagAsync(Tag tag)
    {
        if (CurrentTask == null) return;
        var id = CurrentTask.Id;
        await _svc.RemoveTagFromTaskAsync(id, tag.Id);
        await ReloadTagsAsync();
        await RefreshTaskAsync(id);
    }

    public async Task DeleteTaskAsync(Guid taskId)
    {
        await _svc.DeleteTaskAsync(taskId);
        SelectedTask = null;
        await ReloadTasksAsync();
        await ReloadTagsAsync();
    }

    public async Task MoveTaskAsync(Guid taskId, Guid sectionId)
    {
        await _svc.MoveTaskAsync(taskId, sectionId, int.MaxValue);
        SelectedTask = null;
        await ReloadTasksAsync();
    }

    // ───────── 添付ファイル ─────────

    /// <summary>ファイルを添付する。失敗したファイルのメッセージを返す(成功したものは追加される)。</summary>
    public async Task<List<string>> AddAttachmentsAsync(IEnumerable<string> paths)
    {
        var errors = new List<string>();
        if (CurrentTask == null) return errors;
        var id = CurrentTask.Id;
        foreach (var path in paths)
        {
            try { await _svc.AddAttachmentAsync(id, path); }
            catch (TodoRuleException ex) { errors.Add(ex.Message); }
            catch (IOException ex) { errors.Add($"「{Path.GetFileName(path)}」を読み込めませんでした: {ex.Message}"); }
            catch (UnauthorizedAccessException) { errors.Add($"「{Path.GetFileName(path)}」へのアクセスが拒否されました。"); }
        }
        await RefreshTaskAsync(id);
        return errors;
    }

    /// <summary>ストリーム(クリップボードの画像など)を添付する。失敗時はメッセージ、成功時は null。</summary>
    public async Task<string?> AddAttachmentStreamAsync(Stream stream, string fileName)
    {
        if (CurrentTask == null) return null;
        var id = CurrentTask.Id;
        try
        {
            await _svc.AddAttachmentAsync(id, stream, fileName);
            await RefreshTaskAsync(id);
            return null;
        }
        catch (TodoRuleException ex) { return ex.Message; }
    }

    public async Task RemoveAttachmentAsync(AttachmentVM a)
    {
        if (CurrentTask == null) return;
        var id = CurrentTask.Id;
        await _svc.RemoveAttachmentAsync(a.Id);
        await RefreshTaskAsync(id);
    }

    /// <summary>バックアップの復元後に、画面の状態(絞り込み・選択)を初期化して全体を読み直す。</summary>
    public async Task ReloadAfterRestoreAsync()
    {
        _filterTagIds.Clear();
        Keyword = "";
        HideDone = false;
        TagMatchAll = false;
        SelectedTask = null;
        FiltersReset?.Invoke();
        await LoadAsync(null);
        NotifyScheduleChanged?.Invoke();
    }

    // ───────── 通知 ─────────

    /// <summary>通知日時(ローカル時刻)を設定する(null で解除)。</summary>
    public async Task SetNotifyAsync(DateTime? local)
    {
        if (CurrentTask == null) return;
        var id = CurrentTask.Id;
        await _svc.SetNotifyAtAsync(id, local is { } l ? NotifyRules.ToUtc(l) : null);
        NotifyScheduleChanged?.Invoke();
        await RefreshTaskAsync(id);
    }

    /// <summary>クイック設定(1 時間後・今日の夕方・明日の朝・期限の N 前)。</summary>
    public async Task SetQuickNotifyAsync(QuickNotify kind)
    {
        if (CurrentTask == null) return;
        var local = NotifyRules.Quick(kind, DateTime.Now, CurrentTask.DueDate, CurrentTask.DueHasTime)
            ?? throw new TodoRuleException("この設定には期限が必要です。先に期限を設定してください。");
        await SetNotifyAsync(local);
    }

    /// <summary>指定のタスクを選択して詳細を開く(トーストの「開く」から)。絞り込みで隠れていれば解除する。</summary>
    public async Task OpenTaskAsync(Guid taskId)
    {
        var t = await _svc.GetTaskAsync(taskId);
        if (t == null) return;

        await LoadAsync(t.SectionId);
        await ReloadTasksAsync();
        if (Tasks.All(x => x.Id != taskId))
        {
            _filterTagIds.Clear();
            Keyword = "";
            HideDone = false;
            TagMatchAll = false;
            FiltersReset?.Invoke();
            await ReloadTasksAsync();
        }
        SelectedTask = Tasks.FirstOrDefault(x => x.Id == taskId);
    }

    // ───────── かんばん・ステータス編集 ─────────

    /// <summary>カードを列へ移動する(同じ列なら並べ替え)。beforeTaskId の手前に挿入、null なら末尾。</summary>
    public async Task MoveKanbanAsync(Guid taskId, Guid statusId, Guid? beforeTaskId)
    {
        await _svc.MoveTaskInKanbanAsync(taskId, statusId, beforeTaskId);
        await ReloadTasksAsync();
        if (SelectedTask?.Id == taskId) await LoadDetailAsync(taskId);
    }

    public Task<List<Status>> GetCurrentStatusesAsync() =>
        CurrentGroupId is { } gid ? _svc.GetStatusesAsync(gid) : Task.FromResult(new List<Status>());

    public async Task AddStatusAsync(string name, StatusKind kind, string? color = null)
    {
        if (CurrentGroupId is not { } gid) return;
        await _svc.AddStatusAsync(gid, name, kind, color);
        await AfterStatusChangeAsync();
    }

    public async Task UpdateStatusAsync(Status s, string name, StatusKind kind, string color)
    {
        await _svc.UpdateStatusAsync(s.Id, name, kind, color);
        await AfterStatusChangeAsync();
    }

    public async Task ReorderStatusesAsync(IReadOnlyList<Guid> orderedIds)
    {
        if (CurrentGroupId is not { } gid) return;
        await _svc.ReorderStatusesAsync(gid, orderedIds);
        await AfterStatusChangeAsync();
    }

    public async Task DeleteStatusAsync(Guid id, Guid migrateToId)
    {
        await _svc.DeleteStatusAsync(id, migrateToId);
        await AfterStatusChangeAsync();
    }

    /// <summary>ステータス編集後、一覧(かんばんの列)と詳細ペインのステータス欄を更新する。</summary>
    private async Task AfterStatusChangeAsync()
    {
        await ReloadTasksAsync();
        if (SelectedTask != null) await LoadDetailAsync(SelectedTask.Id);
    }

    /// <summary>手動の並べ替え(ドラッグ&ドロップ)が有効か。絞り込み・完了非表示中は無効。</summary>
    public bool CanReorder => CurrentSection != null && !HasFilter && !HideDone;

    /// <summary>ドラッグ&ドロップ後の表示順を保存する。</summary>
    public Task SaveTaskOrderAsync() =>
        CurrentSection is { } sec && CanReorder
            ? _svc.ReorderTasksAsync(sec.Id, Tasks.Select(t => t.Id).ToList())
            : Task.CompletedTask;

    /// <summary>1 件の変更を一覧へ反映する。ビュー/絞り込み中は所属が変わりうるため全体を再読込する。</summary>
    private async Task RefreshTaskAsync(Guid taskId, bool reloadDetail = true)
    {
        // 繰り返しタスクは完了時に次回タスクが増えるため、一覧全体を読み直す
        var recurring = Tasks.FirstOrDefault(t => t.Id == taskId)?.HasRecurrence == true;
        if (HideDone || SelectedView != null || HasFilter || ShowKanban || recurring)
        {
            await ReloadTasksAsync();
            if (reloadDetail && SelectedTask?.Id == taskId) await LoadDetailAsync(taskId);
            return;
        }
        var fresh = await _svc.GetTaskAsync(taskId);
        if (fresh != null)
        {
            // GetTaskAsync は所属グループ名を含まないが、TaskVM.Update は取得できない場合に既存の Location を維持する
            Tasks.FirstOrDefault(t => t.Id == taskId)?.Update(fresh);
            TaskUpdated?.Invoke();
        }
        if (reloadDetail && SelectedTask?.Id == taskId) await LoadDetailAsync(taskId);
        await RefreshCountsAsync();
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
