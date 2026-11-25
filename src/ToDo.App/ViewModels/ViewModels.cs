using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using ToDo.Core;
using ToDo.Core.Models;

namespace ToDo.App.ViewModels;

/// <summary>左ペインのツリー項目(グループ or セクション)。</summary>
public partial class NavNode : ObservableObject
{
    public Guid Id { get; init; }
    public Guid GroupId { get; init; }
    public bool IsGroup { get; init; }

    /// <summary>システムグループ「未分類」(D-025)。子(セクション)は左ペインに出さない。名前の変更・削除・並べ替えはできない。</summary>
    public bool IsInbox { get; init; }

    /// <summary>未分類グループの唯一のセクション(移動先・追加先に使う)。未分類以外は Guid.Empty。</summary>
    public Guid InboxSectionId { get; init; }

    /// <summary>左ペインの表示名。未分類は受信箱のアイコンを付けて、各グループ内の「未分類」セクションと見分ける。</summary>
    public string Display => IsInbox ? "📥 " + Name : Name;

    /// <summary>ツールチップ(未分類は説明を付ける)。</summary>
    public string Tip => IsInbox ? Name + "(どのグループにも属さないタスク)" : Name;

    [ObservableProperty] private string _name = "";
    [ObservableProperty] private bool _isExpanded = true;

    /// <summary>グループの色(<c>#RRGGBB</c>。<c>Group.Color</c>)。セクション・未分類は使わない。</summary>
    [ObservableProperty] private string _color = GroupColorRules.Neutral;

    /// <summary>左ペインのグループ行の頭に付ける色丸(セクションと未分類〔📥 で見分ける〕には付けない)。</summary>
    public string DotText => IsGroup && !IsInbox ? "● " : "";

    public Microsoft.UI.Xaml.Media.Brush ColorBrush => UiColors.Brush(Color) ?? new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Gray);

    partial void OnNameChanged(string value) { OnPropertyChanged(nameof(Display)); OnPropertyChanged(nameof(Tip)); }
    partial void OnColorChanged(string value) => OnPropertyChanged(nameof(ColorBrush));

    public ObservableCollection<NavNode> Children { get; } = new();
}

/// <summary>左ペインのスマートビュー(今日 / 期限切れ / フラグ付き / すべて)。</summary>
public partial class SmartViewItem : ObservableObject
{
    public SmartViewItem(SmartView view, string name)
    {
        View = view;
        Name = name;
    }

    public SmartView View { get; }
    public string Name { get; }

    /// <summary>項目のアイコン(Segoe Fluent Icons)。展開時はテキストの左、折りたたみ時のレールにも同じものを使う。</summary>
    public string Glyph => View switch
    {
        SmartView.Today => "",     // カレンダー
        SmartView.Overdue => "",   // 警告
        SmartView.Flagged => "",   // フラグ
        SmartView.Review => "",    // グラフ
        _ => "",                   // 一覧
    };

    [ObservableProperty] private int _count;

    public string Label => Count > 0 ? $"{Name}  ({Count})" : Name;

    partial void OnCountChanged(int value) => OnPropertyChanged(nameof(Label));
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
    private static readonly CultureInfo Ja = new("ja-JP");

    private readonly bool _showLocation;
    private readonly bool _sectionOnly;
    private LayoutMode _layout;
    private string _todayMark = "";
    private string _startMark = "";     // 開始日が未来のときの「▶ 12/1(火) から」(未完了のみ。TaskDateRules.StartMark)

    /// <param name="sectionOnly">所属の表示をセクション名だけにする(かんばんはグループが共通のため)。</param>
    /// <param name="layout">ウィンドウ幅のレイアウト。一覧の行の段の分け方と、狭いときのセクション名だけの表示を決める。</param>
    public TaskVM(TaskItem t, bool showLocation = false, bool sectionOnly = false, LayoutMode layout = LayoutMode.Wide)
    {
        Id = t.Id;
        _showLocation = showLocation;
        _sectionOnly = sectionOnly;
        _layout = layout;
        Update(t);
    }

    /// <summary>ウィンドウ幅のレイアウトが変わったとき、行の段を組み直す。</summary>
    public void ApplyLayout(LayoutMode layout)
    {
        if (_layout == layout) return;
        _layout = layout;
        RebuildLines();
    }

    public Guid Id { get; }

    /// <summary>フラグが付いているか(メニューの「フラグを付ける / 外す」の表示用)。</summary>
    public bool IsFlagged { get; private set; }

    /// <summary>「今日のタスク」に設定しているか(メニューの「今日のタスクにする / 外す」の表示用)。</summary>
    public bool IsToday { get; private set; }

    /// <summary>設定した日が過去で、期限が今日ではない未完了(「持ち越し」の印を付ける)。</summary>
    public bool IsCarriedOver { get; private set; }

    /// <summary>かんばんの列・レーン判定用。</summary>
    public Guid StatusId { get; private set; }
    public Guid SectionId { get; private set; }
    public string SectionName { get; private set; } = "";

    [ObservableProperty] private string _title = "";
    [ObservableProperty] private bool _isDone;
    [ObservableProperty] private string _statusName = "";
    [ObservableProperty] private string _progress = "";
    [ObservableProperty] private bool _hasSubtasks;
    [ObservableProperty] private Windows.UI.Text.TextDecorations _titleDecorations;
    [ObservableProperty] private double _titleOpacity = 1.0;

    [ObservableProperty] private bool _flag;
    [ObservableProperty] private string _flagGlyph = "⚐";
    [ObservableProperty] private double _flagOpacity = 0.35;

    [ObservableProperty] private string _dueText = "";
    [ObservableProperty] private bool _showDue;
    [ObservableProperty] private bool _showOverdue;

    /// <summary>繰り返しタスクか(一覧・カードに「↻」を表示)。</summary>
    [ObservableProperty] private bool _hasRecurrence;
    [ObservableProperty] private string _recurrenceText = "";

    /// <summary>通知日時の表示(例: 「🔔 6/15(月) 09:00」)。未設定なら空。</summary>
    [ObservableProperty] private string _notifyText = "";

    /// <summary>添付の件数表示(例: 「📎 2」)。なければ空。</summary>
    [ObservableProperty] private string _attachText = "";

    /// <summary>かんばんのカードに表示する、最初の画像添付のサムネイル。</summary>
    [ObservableProperty] private Microsoft.UI.Xaml.Media.ImageSource? _cardThumbnail;
    [ObservableProperty] private bool _hasCardThumbnail;
    private Guid? _cardThumbnailId;

    [ObservableProperty] private string _tagsText = "";
    [ObservableProperty] private bool _hasTags;

    /// <summary>「グループ / セクション」(横断ビューで所属を示す)。</summary>
    [ObservableProperty] private string _location = "";

    /// <summary>かんばんのカードの補助行(所属 + タグ + 通知 + 添付)。期限・進捗はカードが別に表示する。</summary>
    [ObservableProperty] private string _subText = "";
    [ObservableProperty] private bool _hasSubText;

    // 一覧の行のタイトルの下(最大 3 段。幅に応じて分ける。TaskSubLineRules.ComposeTiers)。各要素に区切りを含む
    [ObservableProperty] private SubLineView _line1 = SubLineView.Empty;
    [ObservableProperty] private SubLineView _line2 = SubLineView.Empty;
    [ObservableProperty] private SubLineView _line3 = SubLineView.Empty;

    /// <summary>ステータスの色丸の色(ステータスに設定した色)。</summary>
    [ObservableProperty] private Microsoft.UI.Xaml.Media.Brush? _statusBrush;

    /// <summary>ガントに載せる 1 件(開始日・期限・ステータスの色など。D-033)。</summary>
    public GanttItem GanttItem { get; private set; } = null!;

    public void Update(TaskItem t)
    {
        GanttItem = GanttItems.From(t);
        StatusId = t.StatusId;
        SectionId = t.SectionId;
        SectionName = t.Section?.Name ?? SectionName;
        Title = t.Title;
        IsDone = t.Status?.Kind == StatusKind.Done;
        // 完了タスクは打ち消し線+薄く表示
        TitleDecorations = IsDone ? Windows.UI.Text.TextDecorations.Strikethrough : Windows.UI.Text.TextDecorations.None;
        TitleOpacity = IsDone ? 0.55 : 1.0;
        StatusName = t.Status?.Name ?? "";
        HasSubtasks = t.Subtasks.Count > 0;
        Progress = HasSubtasks ? $"{t.Subtasks.Count(s => s.IsDone)}/{t.Subtasks.Count}" : "";

        Flag = t.Flag;
        FlagGlyph = t.Flag ? "⚑" : "⚐";
        IsFlagged = t.Flag;

        var localNow = DateTime.Now;
        IsToday = TodayRules.IsMarked(t.TodayOn);
        IsCarriedOver = TodayRules.IsCarriedOver(t.DueDate, t.TodayOn, IsDone, localNow);
        _todayMark = !IsToday || IsDone ? "" : IsCarriedOver ? "☀ 持ち越し" : "☀ 今日";
        FlagOpacity = t.Flag ? 1.0 : 0.35;

        // 繰り返しタスクは期限の前に「↻」を付ける(詳細は詳細ペインに表示)
        DueText = (t.Recurrence != null ? "↻ " : "") + FormatDue(t.DueDate, t.DueHasTime);
        var overdue = DueRules.IsOverdue(t.DueDate, t.DueHasTime, DateTime.Now, IsDone);
        ShowOverdue = overdue;
        ShowDue = t.DueDate != null && !overdue;

        HasRecurrence = t.Recurrence != null;
        RecurrenceText = t.Recurrence is { } rec ? RecurrenceDescriber.Describe(rec) : "";

        var tags = t.Tags.OrderBy(g => g.Name).Select(g => "#" + g.Name).ToList();
        TagsText = string.Join(" ", tags);
        HasTags = tags.Count > 0;

        Location = t.Section?.Group is { } g2 ? (g2.IsSystem ? g2.Name : $"{g2.Name} / {t.Section.Name}") : Location;   // 未分類は「未分類 / 未分類」としない
        NotifyText = t.NotifyAt is { } notifyUtc ? "🔔 " + FormatDue(NotifyRules.ToLocal(notifyUtc), true) : "";
        AttachText = t.Attachments.Count > 0 ? $"📎 {t.Attachments.Count}" : "";
        UpdateCardThumbnail(t);
        _startMark = IsDone ? "" : TaskDateRules.StartMark(t.StartDate, localNow);       // カードにも、一覧の行と同じ開始前の印を出す
        SubText = TaskSubLineRules.ComposeCardText(_showLocation ? (_sectionOnly ? SectionName : Location) : "", _startMark, TagsText, NotifyText, AttachText);
        HasSubText = SubText.Length > 0;

        StatusBrush = UiColors.Brush(t.Status?.Color);
        RebuildLines();
    }

    /// <summary>
    /// 一覧の行のタイトルの下を組み立てる。期限・ステータスは右の列に出さず、タイトルの下に出す(狭い幅でタイトルに重ならない)。
    /// 狭いときは、グループ名を出さずセクション名だけにする。
    /// </summary>
    private void RebuildLines()
    {
        var location = !_showLocation ? ""
            : _sectionOnly || _layout == LayoutMode.Narrow ? SectionName : Location;
        // 開始前の印は期限の前に並べる(開始日 ≦ 期限なので、開始前のタスクが期限切れになることはなく、期限切れの赤が印にかからない)
        var dueText = ShowDue || ShowOverdue ? "📅 " + DueText : "";   // 期限にはカレンダーのアイコン(通知の 🔔 と同じ要領)
        var dueSlot = _startMark.Length > 0 && dueText.Length > 0 ? _startMark + " " + dueText : _startMark.Length > 0 ? _startMark : dueText;
        var tiers = TaskSubLineRules.ComposeTiers(
            _layout, location,
            dueSlot, ShowOverdue,
            StatusName, Progress, TagsText, NotifyText, AttachText, _todayMark);
        Line1 = new SubLineView(tiers[0]);
        Line2 = new SubLineView(tiers[1]);
        Line3 = new SubLineView(tiers[2]);
    }

    private void UpdateCardThumbnail(TaskItem t)
    {
        var first = t.Attachments.Where(a => a.IsImage).OrderBy(a => a.CreatedAt).FirstOrDefault();
        if (first == null)
        {
            CardThumbnail = null;
            HasCardThumbnail = false;
            _cardThumbnailId = null;
            return;
        }
        if (_cardThumbnailId == first.Id) return;     // 同じ画像なら作り直さない
        var path = Path.Combine(AppPaths.AttachmentsDirectory, first.StoredPath.Replace('/', Path.DirectorySeparatorChar));
        CardThumbnail = AttachmentThumbnails.Create(path, 480);
        HasCardThumbnail = true;
        _cardThumbnailId = first.Id;
    }


    public static string FormatDue(DateTime? due, bool hasTime)
    {
        if (due is not { } d) return "";
        var date = d.Year == DateTime.Now.Year ? d.ToString("M/d(ddd)", Ja) : d.ToString("yyyy/M/d(ddd)", Ja);
        return hasTime ? $"{date} {d:HH:mm}" : date;
    }
}

/// <summary>一覧の行の 1 段分(<see cref="TaskSubLine"/> に、ステータスの色丸と表示の有無を足したもの)。</summary>
public sealed class SubLineView
{
    public static readonly SubLineView Empty = new(new TaskSubLine("", "", "", "", "", "", "", ""));

    public SubLineView(TaskSubLine line)
    {
        Location = line.Location; Today = line.Today; Due = line.Due; Overdue = line.Overdue;
        StatusLead = line.StatusLead; Status = line.Status; Rest = line.Rest; Full = line.Full;
        StatusDot = line.Status.Length > 0 ? "● " : "";   // ステータスの色丸
        Visible = line.IsEmpty ? Microsoft.UI.Xaml.Visibility.Collapsed : Microsoft.UI.Xaml.Visibility.Visible;
    }

    public string Location { get; }
    public string Today { get; }
    public string Due { get; }
    public string Overdue { get; }
    public string StatusLead { get; }
    public string StatusDot { get; }
    public string Status { get; }
    public string Rest { get; }
    public string Full { get; }
    public Microsoft.UI.Xaml.Visibility Visible { get; }
}

/// <summary>詳細ペインの添付 1 件(画像はサムネイル、それ以外はアイコン)。</summary>
public partial class AttachmentVM : ObservableObject
{
    public AttachmentVM(Attachment a, string fullPath)
    {
        Id = a.Id;
        FileName = a.FileName;
        SizeText = AttachmentRules.FormatSize(a.Size);
        IsImage = a.IsImage;
        FullPath = fullPath;
        IsExecutable = AttachmentRules.IsExecutable(a.FileName);
        // 画像は縮小してデコードする(大きな画像でもメモリを使いすぎない)
        if (IsImage) Thumbnail = AttachmentThumbnails.Create(fullPath, 160);
    }

    public Guid Id { get; }
    public string FileName { get; }
    public string SizeText { get; }
    public bool IsImage { get; }
    public string FullPath { get; }
    public bool IsExecutable { get; }

    public Microsoft.UI.Xaml.Media.ImageSource? Thumbnail { get; }
    public bool ShowThumbnail => IsImage;
    public bool ShowGlyph => !IsImage;
}

/// <summary>画像ファイルから縮小デコードしたサムネイルを作る。</summary>
public static class AttachmentThumbnails
{
    public static Microsoft.UI.Xaml.Media.Imaging.BitmapImage Create(string fullPath, int decodeWidth) =>
        new()
        {
            DecodePixelWidth = decodeWidth,
            UriSource = new Uri(fullPath),
        };
}

/// <summary>左ペインのタグ一覧の 1 件(使用件数つき)。</summary>
public sealed class TagVM
{
    public TagVM(Tag tag, int count)
    {
        Tag = tag;
        Count = count;
    }

    public Tag Tag { get; }
    public Guid Id => Tag.Id;
    public string Name => Tag.Name;
    public int Count { get; }

    /// <summary>一覧に表示する文字列(使用件数つき)。</summary>
    public string Display => $"{Tag.Name} ({Count})";
}

/// <summary>グループ選択時の「セクション見出し付き」一覧の 1 セクション分。</summary>
public sealed class TaskGroup : List<TaskVM>
{
    public TaskGroup(string sectionName, IEnumerable<TaskVM> tasks) : base(tasks) => SectionName = sectionName;

    public string SectionName { get; }

    /// <summary>見出し(セクション名と件数)。</summary>
    public string Title => $"{SectionName} ({Count})";
}
