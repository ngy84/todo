# 設計書 (design.md)

仕様は `spec.md`。本書は実装方針(まだコードは存在しない)。

## 1. 技術構成

| 項目 | 選定 |
|---|---|
| UI | WinUI 3 (Windows App SDK) |
| 言語/ランタイム | C# / .NET 8 |
| パターン | MVVM (CommunityToolkit.Mvvm)、DI (Microsoft.Extensions.DependencyInjection) |
| DB | SQLite + EF Core (Migrations) |
| 通知 | `AppNotificationManager` (Windows App SDK) |
| 配布 | MSIX(パッケージ ID によりトースト・StartupTask が安定) |
| テスト | xUnit(Core/Data 層)、手動+UI 自動化は `verification.md` |

## 2. ソリューション構成

```
ToDo.sln
├─ src/
│  ├─ ToDo.Core/        ドメインモデル、ビジネスロジック(UI/OS 非依存)
│  ├─ ToDo.Data/        EF Core DbContext、リポジトリ、Migrations、添付ファイルストア
│  ├─ ToDo.App/         WinUI 3 (View, ViewModel, トレイ、通知、起動処理)
│  └─ (将来) ToDo.Notifications/ 通知スケジューラを分離する場合
├─ tests/
│  ├─ ToDo.Core.Tests/
│  └─ ToDo.Data.Tests/
└─ docs/
```

依存方向: App → Data → Core、App → Core。Core は外部依存を持たない。

## 3. ドメインモデル / DB スキーマ

```
Group(id, name, color, sort_order, created_at, updated_at)
Section(id, group_id FK, name, sort_order)
Status(id, group_id FK, name, color, kind[NotStarted|InProgress|Done], sort_order)
Task(id, section_id FK, status_id FK, title, description,
     flag, due_date, due_has_time, notify_at, notified_at,
     recurrence_id FK null, series_id null,
     sort_order, kanban_order, created_at, updated_at, completed_at)
Subtask(id, task_id FK, title, is_done, note, sort_order)
Tag(id, name UNIQUE, color)
TaskTag(task_id, tag_id)  PK(task_id, tag_id)
Attachment(id, task_id FK, file_name, stored_path, mime_type, size, is_image, created_at)
Recurrence(id, pattern[Daily|Weekly|Monthly|Yearly|Weekdays], interval,
           by_weekdays, by_month_day, by_nth_weekday,
           end_type[None|Count|Until], end_count, end_until,
           basis[DueDate|CompletionDate], generated_count)
AppSetting(key, value)
```

- 主キー GUID、日時は UTC。`due_has_time=false` の期限は日付のみ(ローカル日付の終わりまで有効)。
- `series_id`: 繰り返しで生成されたタスク群を束ねる ID(履歴表示・「以降すべて変更」に使用)。
- `notified_at`: 発火済み判定(見逃し通知・二重通知防止)。
- 外部キーは `ON DELETE CASCADE`(Group→Section→Task→Subtask/Attachment/TaskTag)。Status 削除は移行先指定後に実施(アプリ層で制御)。
- インデックス: Task(section_id, sort_order)、Task(status_id)、Task(due_date)、Task(notify_at) where notified_at is null、Tag(name)。
- 検索は初期版は `LIKE`。性能不足なら FTS5 を検討(D-0xx として別途記録)。

## 4. 主要コンポーネント

### 4.1 ステータス管理 (Core: `StatusService`)
- 既定 3 ステータスのシード、追加/削除/並べ替え、種別制約の検証(完了・未着手が各 1 以上)。
- グループ間移動時の種別マッピング。
- 「完了にする」= 該当グループの種別 Done の先頭へ。

### 4.2 繰り返し (Core: `RecurrenceCalculator`, `TaskCompletionService`)
- `RecurrenceCalculator.NextDue(recurrence, baseDate, completedDate)` は純関数。単体テストで網羅(月末、うるう年、第 N 曜日、DST は日付基準のため影響小)。
- `TaskCompletionService.Complete(task)`:
  1. トランザクション開始。
  2. status を Done に、`completed_at` を設定。
  3. recurrence があり終了条件未達なら、次回タスクを生成(`series_id` 引き継ぎ、サブタスクは未完了でコピー、notify_at は期限との差を保持)。
  4. 予約済み通知を取り消し、新タスクの通知を予約。
  5. コミット。
- 完了日が次回期限を超えている場合は、完了日以降の最初の該当日まで繰り上げ。

### 4.3 通知 (App: `NotificationScheduler`)
- 方式: アプリ内スケジューラ(常駐前提)。直近の `notify_at`(未発火)を DB から取得し、`PeriodicTimer`/単発タイマーで次の発火時刻まで待機 → `AppNotificationManager.Show()`。
  - 理由: ScheduledToast より、スヌーズ・取消・再予約・DB との一貫性を制御しやすい。(D-009)
- DB 変更(通知日時の追加/変更/削除、完了、削除)時にスケジューラへ再計算を通知。
- 起動時: `notify_at <= now かつ notified_at is null` を「見逃し通知」として一括表示(多数の場合は 1 件の要約トーストにまとめる)。
- システム時刻変更・スリープ復帰を検知(`SystemEvents.PowerModeChanged` / 定期再評価)して再計算。
- トーストアクション: 引数 `action=open|complete|snooze&taskId=...&minutes=...`。`AppNotificationManager.NotificationInvoked` で処理。アプリ未起動からの起動時もアクティベーション引数を処理する。
- スヌーズ = `notify_at` を現在+指定時間に更新し `notified_at` をクリア。

### 4.4 常駐・起動
- `StartupTask`(MSIX マニフェスト)でログイン時自動起動、`--background` 引数でウィンドウ非表示起動。
- タスクトレイアイコン(H.NotifyIcon.WinUI 等)。ウィンドウ閉じる=非表示、メニューに「開く/終了」。
- 単一インスタンス制御(`AppInstance.FindOrRegisterForKey`)。2 つ目の起動は既存インスタンスへリダイレクト。

### 4.5 添付ファイル (Data: `AttachmentStore`)
- 保存先: `%LOCALAPPDATA%\ToDo\attachments\{taskId}\{attachmentId}{ext}`(元のファイル名は DB に保持)。
- 追加: ストリームコピー → サイズ/件数検証 → 画像判定(拡張子 + `BitmapDecoder` で試行)→ `is_image` 設定。
- サムネイル: 画像のみ生成し `%LOCALAPPDATA%\ToDo\thumbs\` にキャッシュ(最大辺 256px)。
- 開く: `Launcher.LaunchFileAsync`。実行形式は確認ダイアログ。
- 削除: DB 行削除とファイル削除を同一ユースケース内で行い、失敗時は孤児ファイルを起動時クリーンアップ。

### 4.6 かんばん
- `ItemsRepeater`/`ListView` を列ごとに配置、ドラッグ&ドロップは WinUI 標準 DragDrop。
- 列は `Status` を並び順で描画。列間移動 = `status_id` 更新+`kanban_order` 再採番。
- スイムレーン(セクション別)は列 × セクションのグリッド。

### 4.7 リスト表示・検索
- `ItemsRepeater` + 仮想化。フィルタ(スマートビュー/タグ/検索語)は ViewModel でクエリ式として合成し DB 側で実行。

## 5. 主なクラス(抜粋)

- Core: `Group`, `Section`, `Status`, `TaskItem`, `Subtask`, `Tag`, `Attachment`, `Recurrence`, `StatusService`, `RecurrenceCalculator`, `TaskCompletionService`
- Data: `TodoDbContext`, `ITaskRepository`, `AttachmentStore`
- App: `MainViewModel`, `TaskListViewModel`, `KanbanViewModel`, `TaskDetailViewModel`, `StatusEditorViewModel`, `NotificationScheduler`, `TrayService`

## 6. エラー処理・ログ

- DB マイグレーション失敗時: 起動前に DB を `.bak` 退避し、利用者にエラー表示。
- ファイル I/O 失敗(容量不足・アクセス拒否)はダイアログで通知し、DB 変更はロールバック。
- ログ: `%LOCALAPPDATA%\ToDo\logs\`(Serilog、ローテーション)。個人データ(タイトル等)はログに出さない。

## 7. git 運用

- ブランチ: `main`(常に動作可能)+ 機能ブランチ `feature/<名前>`。
- コミットメッセージ: Conventional Commits(`feat:`, `fix:`, `docs:`, `refactor:`, `test:`, `chore:`)。
- `.gitignore`: .NET / Visual Studio 標準(bin, obj, .vs, *.user, パッケージ出力)。
- バイナリ(画像等)は原則コミットしない。例外: アプリのアイコン(`packaging/icons/` の元画像と `src/ToDo.App/Assets/todo-icon.ico`)。
- バージョン: `vX.Y.Z` 表記、メジャーは指示があるまで 0(D-012)。リリース時に git タグ `vX.Y.Z` を付与し、csproj の `Version` と MSIX の `Package.appxmanifest`(`X.Y.Z.0`)を一致させる。

## 8. v0.1.0 実装との差異メモ

- ステータス/タスク等のユースケースは、Core に純粋ロジック `StatusRules`(種別制約・マッピング)、Data に `TodoService`(EF Core を使うユースケース層)として実装した。4.1 の `StatusService` は `StatusRules` + `TodoService` に分割されている。
- 繰り返し・通知など DB に依存しない計算は引き続き Core に置く方針は変更なし。
- App は `MainViewModel`(状態と操作)+ `MainWindow`(ダイアログ等の UI 依存処理)の構成。x:Bind の Converter は Window ルート配下の DataTemplate で使えない(WinUI 3 の制約)ため、表示用プロパティ(打ち消し線・不透明度)は ViewModel に持たせている。

## 9. v0.2.0 の追加(フラグ・期限・タグ・スマートビュー・検索)

- スキーマ: `Task` に `Flag`、`DueDate`(ローカル時刻、D-015)、`DueHasTime` を追加。`Tag(Id, Name UNIQUE NOCASE, Color)` と多対多の結合テーブル `TaskTag(TagsId, TasksId)` を追加(マイグレーション `AddFlagDueTags`)。
- Core: `TaskFilter`(ビュー/セクション/タグ/キーワード/完了非表示)、`SmartView`、`TagMatchMode`、`DueRules`(期限切れ・今日の純粋ロジック)。
- Data: `TodoService.QueryTasksAsync(TaskFilter)` が全ビューの一覧取得を担う(セクション指定時は手動順、それ以外は期限順 → グループ → セクション → 手動順)。`CountAsync(SmartView)` で件数。キーワードは `LIKE ... ESCAPE`(`%` `_` はリテラル扱い)。タグ名は NOCASE 照合順序で大文字小文字を区別しない。
- App: 左ペインにスマートビュー/タグ絞り込み(複数選択、「すべて一致」)/ツリー。ツリーとスマートビューは排他選択。検索は 300ms のデバウンス。一覧の再読込は世代番号で古い結果を破棄する。

## 10. v0.3.0 の追加(かんばん・ステータス編集)

- スキーマ: `Task.KanbanOrder` を追加(マイグレーション `AddKanbanOrder`)。
- Data: `TaskFilter.GroupId` / `OrderForKanban`、`TodoService.MoveTaskInKanbanAsync(taskId, statusId, beforeTaskId)`(トランザクションで列の並びを 0.. に再採番)。新規作成・ステータス変更・グループ間移動したタスクは移動先の列の末尾に付く。
- App:
  - `KanbanBoard`(コードのみの UserControl): ヘッダー行 + 列セル(各セルは `ListView`)。通常は列内でスクロール、レーン表示は全体を縦スクロール。ドロップ位置から「どのカードの手前か」を求めてイベントで通知(DB 更新は ViewModel 側)。
  - `KanbanCard`(UserControl): `TaskVM` にバインド。フラグ操作・選択・右クリックメニュー。
  - `StatusEditor`: ステータス管理ダイアログ。操作ごとに即反映し、ルール違反はダイアログ内にエラー表示。
  - `MainViewModel`: `IsKanban` / `KanbanSwimlane` / `ShowKanban`(グループ文脈のときのみ有効)。`TasksReloaded` でボードを再構築。かんばん表示中の更新は一覧全体を再読込する(列の移動が起こりうるため)。

## 11. v0.4.0 の追加(繰り返しタスク)

- スキーマ: `Recurrence(Id, TaskId UNIQUE FK CASCADE, Pattern, Interval, WeekdayMask, MonthlyMode, MonthDay, NthWeek, NthWeekday, EndType, EndCount, EndUntil, Basis, Index)` と `Task.SeriesId`(マイグレーション `AddRecurrence`)。タスク削除で設定も削除される。
- Core(外部依存なし): `Recurrence`(設定と検証、複製)、`RecurrenceCalculator`(`Next` = 基準日の次の該当日、`NextForCompletion` = 完了時の次回期限(繰り上げ・基準切替)、`IsFinished` = 終了判定)、`RecurrenceDescriber`(「毎週 月・水」などの説明文)。
- Data: `TodoService.SetRecurrenceAsync` / `HasSuccessorAsync` / `GenerateNextOccurrenceAsync`。完了種別への遷移を検出する 3 経路(`SetKindAsync`、`SetTaskStatusAsync`、`MoveTaskInKanbanAsync`)から、同一トランザクション内で次回タスクを追加する。次回タスクはタイトル・説明・フラグ・タグ・サブタスク(未完了)・設定を引き継ぎ、セクション末尾と「未着手」列の末尾に付く。
- App: `RecurrenceEditor`(設定ダイアログ。入力のたびに説明文と「期限の次は…」を更新)。詳細ペインに「繰り返し」欄。一覧・カードは期限の前に「↻」を表示。繰り返しタスクの更新は一覧全体を再読込する(完了で行が増えるため)。

## 12. v0.5.0 の追加(通知・常駐)

- スキーマ: `Task.NotifyAt`(UTC)、`Task.NotifiedAt`(UTC)、`Settings(Key, Value)`(マイグレーション `AddNotifyAndSettings`)。
- Core: `NotifyRules`(クイック設定の計算、スヌーズの計算、期限との差を保った移動、ローカル ⇔ UTC 変換)、`NotificationPlanner`(要約の判定)。
- Data: `TodoService.SetNotifyAtAsync` / `SnoozeAsync` / `GetPendingNotificationsAsync` / `GetNextNotifyAtAsync` / `MarkNotifiedAsync`、設定の取得・保存(`GetBoolSettingAsync` など)。繰り返しの次回生成が通知日時を引き継ぐ。
- App:
  - `Program`(自前の `Main`、単一インスタンスと転送)、`App`(常駐・トレイ・自動起動・トーストの配線)。
  - `Notifications/ToastService`(`AppNotificationBuilder` でトースト生成。ボタン: 完了にする / スヌーズ / 開く、スヌーズ時間のコンボボックス。タグでタスクごとに取り消し可能)、`Notifications/NotificationHost`(待機ループ、見逃し・要約、トーストの操作の処理)。
  - `Native/TrayIcon`(Shell_NotifyIcon、右クリックメニュー、エクスプローラー再起動時の再登録)、`Native/StartupRegistration`(Run キー)、`Native/WindowNative`(トレイからの表示・前面化)。
  - 通知の操作でタスクを開く際、絞り込み(検索・タグ・完了非表示)で隠れていれば内部的に解除する(`MainViewModel.OpenTaskAsync`)。
- スレッド: スケジューラ・トーストの操作の処理はすべて UI スレッドの同期コンテキスト上で動作する(トーストの受信は別スレッドで届くため `DispatcherQueue` へ移す)。

## 13. v0.6.0 の追加(添付ファイル)

- スキーマ: `Attachment(Id, TaskId FK CASCADE, FileName, StoredPath, MimeType, Size, IsImage, CreatedAt)`(マイグレーション `AddAttachments`)。
- Core: `Attachment`、`AttachmentRules`(画像拡張子・内容(マジックバイト)の判定、実行形式の判定、MIME、ファイル名の整形(拡張子を保って切り詰め)、サイズ表示、上限の定数)。
- Data: `AttachmentStore`(保存・読み取り・削除・列挙・空フォルダの整理)、`TodoService.AddAttachmentAsync`(パス/ストリーム。上限検証、コピー保存、画像判定、DB 登録。DB 登録に失敗したらファイルを削除)、`RemoveAttachmentAsync`、`PurgeOrphanAttachmentsAsync`。検索は添付ファイル名を対象に含む。
- App: 詳細ペインの「添付ファイル」欄(追加・貼り付け・一覧・「…」メニュー)、詳細ペイン全体へのドラッグ&ドロップ、Ctrl+V(入力欄にフォーカスがないときのみ)、画像プレビューのダイアログ、`KanbanCard` の画像サムネイル。ファイルを開くのは `Process.Start`(UseShellExecute)。

## 14. v0.7.0 の追加(バックアップ・配布・仕上げ)

- Data: `BackupService`(`ExportAsync` / `ReadInfo` / `RestoreAsync`)、`BackupException`(利用者に表示できるメッセージ)。復元の流れ: 展開(Zip Slip 対策、許可する名前は `manifest.json` / `todo.db` / `attachments/…` のみ)→ 検証(manifest、形式バージョン、`PRAGMA integrity_check`、`__EFMigrationsHistory` の未知のマイグレーション)→ 自動バックアップ → DB の書き戻し(SQLite バックアップ API)→ マイグレーション → 添付の置き換え。
- App: `SettingsDialog`(常駐・通知・ショートカット一覧・バックアップ/復元)、`MainWindow.Shortcuts`、`BulkObservableCollection`、`KanbanBoard`(セル上限、ステータス変更メニュー)、`Native/PackageIdentity`、`StartupRegistration`(MSIX 時は StartupTask)、`AppInfo`(バージョン)。
- 配布: `packaging/build-msix.ps1`、`packaging/AppxManifest.template.xml`、`docs/packaging.md`。
- 検証: `PerformanceTests`(10,000 件のデータ操作の計測)、`docs/ui-test-plan.md`(画面操作テストの実施待ち一覧)。

## v0.7.5 の追加(M8)
- Core: `TagListRules`(左ペインに出すタグの選択: 使用頻度順の上位 + 選択中、検索、全件)、`StartupViewRules`(起動時の画面の決定)。
- Data: `TodoService.GetTagUsageAsync`(タグごとの使用件数)、`RenameTagAsync`(同名は拒否)。設定キー `SettingKeys.StartupView` / `LastView`(Settings テーブルに保存。マイグレーション不要)。
- App: `TagVM`、`MainViewModel.TagList`(入れ替え中は `TagListUpdating`/`TagListUpdated` で View が選択状態を保つ)、`RestoreStartupViewAsync`、設定画面の「起動時に開く画面」。

## v0.7.6 の追加(M8 8-3)
- Data: `QueryTasksAsync` はグループ指定(かんばんでない)のとき、セクション順 → タスク順で返す。`GetOrCreateDefaultSectionAsync`(グループの「未分類」を取得/作成)。設定キー `SettingKeys.GroupListMode`。
- App: `MainViewModel.CurrentGroupNode` / `IsGroupList` / `ShowGroupedList` / `GroupListGrouped`、`TaskGroup`(見出し付き一覧の 1 セクション)、`MainWindow.ApplyTaskListSource`(一覧の表示元を通常 / グループ化で切替)。

## v0.7.7 の追加(M8 8-6)
- Core: `Shortcuts.cs`(`ShortcutCommand` / `ShortcutScope` / `KeyChord` / `KeyNames` / `ShortcutRules`: 定義・既定・検証・保存形式)。
- Data: 設定キー `SettingKeys.Shortcuts`。
- App: `MainWindow.Shortcuts`(ルートの KeyDown でどこでも有効なコマンド、一覧・検索欄のコマンドは各 KeyDown で `ChordOf` と照合)、`MainViewModel.LoadShortcutsAsync/SaveShortcutsAsync`、設定画面 `SettingsDialog.BuildShortcutsEditor`(キーのボタンを押してから割り当てるキーを押す。変更はその場で保存・反映)。
