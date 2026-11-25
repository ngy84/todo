namespace ToDo.Core.Models;

/// <summary>ステータスの種別。完了判定・新規タスクの初期状態に使う。</summary>
public enum StatusKind
{
    NotStarted = 0,
    InProgress = 1,
    Done = 2,
}

public class Group
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#808080";
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    /// <summary>システムグループ(「未分類」)。削除・改名・並べ替えできず、左ペインの先頭に固定する(D-025)。</summary>
    public bool IsSystem { get; set; }

    public List<Section> Sections { get; set; } = new();
    public List<Status> Statuses { get; set; } = new();
}

public class Section
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GroupId { get; set; }
    public Group? Group { get; set; }
    public string Name { get; set; } = "";
    public int SortOrder { get; set; }

    public List<TaskItem> Tasks { get; set; } = new();
}

public class Status
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid GroupId { get; set; }
    public Group? Group { get; set; }
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#808080";
    public StatusKind Kind { get; set; }
    public int SortOrder { get; set; }
}

public class TaskItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid SectionId { get; set; }
    public Section? Section { get; set; }
    public Guid StatusId { get; set; }
    public Status? Status { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public int SortOrder { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }

    /// <summary>フラグ(重要マーク)。</summary>
    public bool Flag { get; set; }

    /// <summary>期限。カレンダー上の日時として扱いローカル時刻で保持する(D-015)。時刻なしの場合は日付部分のみ有効。</summary>
    public DateTime? DueDate { get; set; }
    public bool DueHasTime { get; set; }

    /// <summary>
    /// 開始日(ローカルの日付のみ。時刻なし)。null = 未設定。開始日 ≦ 期限の日付を保つ(<c>TaskDateRules</c>。D-033)。
    /// 開始日が今日より後のタスクは「今日」ビューに含めない。
    /// </summary>
    public DateTime? StartDate { get; set; }

    /// <summary>かんばんの同一列内での並び順(列=ステータスごとに 0.. で採番)。</summary>
    public int KanbanOrder { get; set; }

    /// <summary>通知日時(UTC)。未設定なら通知しない(D-015: 期限はローカル、通知日時は UTC)。</summary>
    public DateTime? NotifyAt { get; set; }

    /// <summary>通知済みの時刻(UTC)。通知日時の変更・スヌーズで null に戻る。二重通知と見逃し判定に使う。</summary>
    public DateTime? NotifiedAt { get; set; }

    /// <summary>「今日のタスク」に設定した日(ローカルの日付)。null = 未設定。完了するか外すまで「今日」に残る(持ち越し。D-025)。</summary>
    public DateTime? TodayOn { get; set; }

    public List<Subtask> Subtasks { get; set; } = new();
    public List<Tag> Tags { get; set; } = new();

    /// <summary>繰り返し設定(なければ null)。期限が必須(仕様 4.4)。</summary>
    public Recurrence? Recurrence { get; set; }

    /// <summary>添付ファイル(作成順)。</summary>
    public List<Attachment> Attachments { get; set; } = new();

    /// <summary>繰り返しで生成されたタスク群を束ねる ID(最初の生成時に付与)。</summary>
    public Guid? SeriesId { get; set; }
}

/// <summary>サブタスク。タイトル・完了状態・メモのみ(D-003)。</summary>
public class Subtask
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TaskId { get; set; }
    public TaskItem? Task { get; set; }
    public string Title { get; set; } = "";
    public bool IsDone { get; set; }
    public string Note { get; set; } = "";
    public int SortOrder { get; set; }
}

/// <summary>タグ。アプリ全体で共通(グループ横断)。名前は大文字小文字を区別せず一意。</summary>
public class Tag
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Color { get; set; } = "#808080";

    public List<TaskItem> Tasks { get; set; } = new();
}

/// <summary>アプリ設定(キー/値)。</summary>
public class AppSetting
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

/// <summary>
/// タスクの添付ファイル。実体はアプリのデータフォルダへコピーして保存する(元ファイルは変更しない)。
/// </summary>
public class Attachment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid TaskId { get; set; }
    public TaskItem? Task { get; set; }

    /// <summary>元のファイル名(表示用)。</summary>
    public string FileName { get; set; } = "";

    /// <summary>添付保存先からの相対パス(区切りは '/')。例: "{taskId}/{attachmentId}.png"。</summary>
    public string StoredPath { get; set; } = "";

    public string MimeType { get; set; } = "application/octet-stream";
    public long Size { get; set; }

    /// <summary>画像として扱うか(画像の拡張子で、かつ内容も画像形式のとき)。</summary>
    public bool IsImage { get; set; }

    public DateTime CreatedAt { get; set; }
}
