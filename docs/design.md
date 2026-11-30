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
     flag, start_date null(M14・D-033。計画。ローカル日付), due_date, due_has_time, notify_at, notified_at,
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
  3. recurrence があり終了条件未達なら、次回タスクを生成(`series_id` 引き継ぎ、サブタスクは未完了でコピー、notify_at は期限との差を保持、添付は同じ `stored_path` を指す行を追加して実体を共有。D-037)。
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
- 共有(D-037): 繰り返しタスクの次回分は、添付の行を追加して同じ `stored_path` を指す(ファイルは複製しない)。添付を外すときは、同じ `stored_path` を指す行が残っていればファイルを削除しない。孤児整理は「どれかの行が参照するパスは残す」ので、タスク・セクション・グループの削除でも共有ファイルは守られる。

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

v0.7.5〜v0.7.11 の追加メモは docs/archive/design-history.md(通常は読まない)。

版別の設計メモのうち、v0.7.12〜v0.12.3(D-023・D-025〜D-029 の実装メモ)は `docs/archive/design-history.md` の 16 章へ移した。

## v0.13.0 の追加(M13 今日の消化状況。D-030)
- Core: `TodayProgress`(`Total` / `Done` / `Ratio` / `Label` / `Caption`)・`DayCount`・`TodayProgressRules`(`Compute` / `LastDays` / `BarHeight`)。純粋関数で、単体テスト(`TodayProgressTests`)。
- Data: `TodoService.Progress.cs` の `GetTodayProgressAsync`(`ApplyFilter` の「今日」の条件に `HideDone = false` を渡して完了状態だけ取得)・`GetDailyCompletedAsync`(`CompletedAt >= 範囲の最初の日のローカル 0 時〔UTC〕` で絞り、ローカルに直して `LastDays`)。スキーマの変更なし。
- App: `MainViewModel.RefreshTodayProgressAsync`(`RefreshCountsAsync` の最後に呼ぶ。「今日」ビューのときだけ集計し、`ShowTodayProgress` / `CurrentTodayProgress` / `DailyCounts` を更新して `TodayProgressUpdated` を発行。世代番号で古い結果を捨てる)。`MainWindow.xaml` の `TodayProgressPanel`(見出しの `StackPanel` の最後。`ShowTodayProgress` で表示)・`MainWindow.Progress.cs`(`WireTodayProgress`: イベントとの接続と 30 秒のタイマー〔日跨ぎで `ReloadTasksAsync`〕、`RenderTodayProgress`: リング・文言・棒を描く。`ApplyTheme` からも呼ぶ)。

## M16 の設計メモ(ヒートマップ・週の開始曜日。D-031。週の開始曜日は v0.14.0、ヒートマップ・「ふりかえり」は v0.15.0 で実装済み)
- Core: `WeekStartRules`(v0.14.0。`Parse` / `Serialize` / `Order` / `Position` / `StartOfWeek`)、`HeatmapRules`(v0.15.0。`Level(count, max)` = 0〜4、`Layout(today, months, weekStart)` → 週ごとの 7 マス〔`HeatmapCell`: 範囲内か・今日より先か・今日か〕と月名の列・今日の列、`CountByDay` / `CountPlanned`〔期限 ∪ `TodayOn`。同じタスクは同じ日に 1 件〕、`Max`、`ParseMonths`)、`HeatmapPalette`(完了 = 緑系、予定 = 青系。ライト / ダークの 5 色)。`ThemeRules` とは独立。`SmartView.Review` を追加(タスクの一覧は出さない)。
- Data: `TodoService.Progress.cs` の `GetCompletedCountsAsync(from, to)`(`CompletedAt` を範囲の UTC で絞り、ローカルに直して `CountByDay`)・`GetPlannedCountsAsync(from, to)`(`DueDate` / `TodayOn` を範囲で絞り、`CountPlanned`。期限はローカル時刻のまま保持〔D-015〕しているので変換しない)。いずれも日付だけの軽い射影をメモリ上でまとめる。設定は `SettingKeys.WeekStart` / `HeatmapMonths`。
- App: `UiSettings`(`WeekStart` / `HeatmapMonths`。起動時に読み込み、設定画面で更新)。部品は `TodayProgressView`(進捗リング + 7 日の棒。「今日」ビューの見出しの下と「ふりかえり」)・`HeatmapView`(`Canvas` + `Rectangle`。曜日名は固定の列で、本体は `ScrollViewer`。開くとき今日の列が右端に見える位置へ)・`ReviewView`(今日の消化状況 + 2 つの `HeatmapView` + 説明文。スクロールをそろえる)。`MainViewModel`: `IsReview` / `ShowReview` / `ShowTaskTools`(検索・追加欄・ツールバーを隠す)、`RefreshReviewAsync`(`RefreshCountsAsync` から。`ReviewData` を作って `ReviewUpdated`)。`BuildFilter` は `IsReview` のとき null(一覧は空)。左ペインの `SmartViews` に「ふりかえり」(グラフのアイコン)、レールに 5 つ目のボタン(Tag = 4)。`MainWindow.Progress.cs`: `RenderTodayProgress` / `RenderReview` / `RedrawProgressForTheme`(`ApplyTheme` から。色を描き直す)。設定画面に「ヒートマップの表示期間」。日付ピッカーの `FirstDayOfWeek`、`RecurrenceEditor` の曜日の並びは `WeekStartRules` に合わせる(v0.14.0)。

## v0.16.0 の追加(日付での絞り込み。D-032)
- Core: `TaskFilter.CompletedOn` / `PlannedOn`(ローカル日付)、`DayFilterKind`・`DayFilterRules`(`Title` / `Banner` / `ReturnViewFor`)。単体テスト(`DayFilterRulesTests`)。
- Data: `TodoService.Tags.cs` の `ApplyFilter` に、`CompletedOn`(完了日時のローカル日付の範囲を UTC に直す + 状態が完了)と `PlannedOn`(`DueDate` または `TodayOn` がその日)を追加。`GetCompletedCountsAsync` / `GetPlannedCountsAsync` と同じ規則(件数と一覧が一致するテスト)。
- App: `MainViewModel`(`ShowDayAsync(kind, date)` = 絞り込みを設定して「すべて」へ、`ClearDayFilterAsync()` = 戻る先のビューへ、`HasDayFilter` / `NoDayFilter` / `DayFilterBanner`。`OnSelectedViewChanged` / `OnSelectedNodeChanged` で絞り込みを外す〔`ShowDayAsync` が「すべて」へ切り替えるときだけ `_keepDayFilter` で外さない〕。`BuildFilter` / `BuildHeader` / `CanQuickAdd` が絞り込みを反映)。`TodayProgressView`(リング・棒を `Button` に。`RingClicked` / `DayClicked` / `RingHint`)、`HeatmapView`(`CellClicked`。件数のあるマスだけ)、`ReviewView`(`DayRequested` / `OpenTodayRequested` に中継)。`MainWindow.xaml` にバナー(`DayFilterBannerPanel`)、「完了を隠す」は絞り込み中は無効。`MainWindow.Progress.cs` で接続(`ToggleHideDoneFromRing` / `DayFilterClear_Click`)。

## v0.16.2 の修正(左ペインのスクロール)
- `MainWindow.xaml` の `NavFull` を、`ScrollViewer`(ビュー・タグ・グループ見出し・ツリー)+ 下に固定の設定ボタンに変更。`NavTree` に `MinHeight` 160。スクロールバーと重ならないよう内容に右余白(左ペイン 14、設定・繰り返し・ステータス編集のダイアログ 16 DIP)。

## スクロールバーの位置の方針(v0.16.2 以降)
- WinUI のスクロールバーは内容の上に重ねて表示される(細いバーがホバーで広がる)ため、**縦スクロールする領域は、内容の右に 10〜16 DIP の余白(`Margin` / `Padding`)を取る**。`ListView` は `Padding` の右(スクロールバーは外側に出る)、`ScrollViewer` の内容は右の `Margin` / `Border.Padding`。横スクロールは下の余白(ヒートマップ: 高さ + 16、かんばん: 下の `Padding` 12)。新しくスクロール領域を作るときもこの方針に従う。
- 点検済み: 左ペイン、タスク一覧、タグの一覧、詳細ペイン(内側の余白 16 で足りる。一覧は全高で展開)、かんばん(列内・レーン全体・横)、ふりかえり、設定・繰り返し・ステータス編集・CSV 取り込みのダイアログ。

## v0.17.0〜v0.17.3 の追加(画面の密度・一覧の段分け。D-034・D-035)
- **画面の密度(D-034)**: Core の `DensityRules`(保存値 `standard` / `compact` の変換)、設定キー `ui_density`(`SettingKeys.UiDensity`)。コンパクトのときだけ、`ThemeManager.ApplyDensity` が起動時(`MainWindow` の生成前。`App.OnLaunched`)に `ms-appx:///Microsoft.UI.Xaml/DensityStyles/Compact.xaml` を `Application.Resources.MergedDictionaries` の末尾へ足す。実行中の切替はできない(作成済みのコントロールに反映されないため、設定画面に「次回の起動から」と明記)。
- **一覧の行の段分け(D-035)**: Core の `TaskSubLineRules.ComposeTiers(LayoutMode, …)` が、タイトルの下を最大 3 段(`TierCount`)に組み立てる(広い: 1 段 / 中: 2 段 / 狭い: 3 段。空の段は `IsEmpty`)。`TaskVM` は組み立ての材料を持ち、`ApplyLayout(LayoutMode)` で段を組み直す(`Line1`〜`Line3` は `SubLineView`)。`MainViewModel.SetLayoutMode` が、`MainWindow.ApplyPaneLayout` から幅の区分が変わったときだけ呼ばれ、各行と見出し(狭いときはセクション名のみ)を更新する。
- **行の余白(v0.17.2)**: チェックボックスは幅 24・内側の余白 0、フラグは左右の余白 4・最小幅 0、列の間隔 2(`MainWindow.xaml` の行のテンプレート)。
- **設定のショートカット(v0.17.3)**: 割り当て拒否の理由を表示する直前に `UpdateLayout()` してから `StartBringIntoView()`(表示にした直後はまだ大きさが決まっておらず、キーのボタンが表示範囲の下端にあると理由が画面外に残るため)。

## M14 G1 の実装(開始日。v0.18.0。D-033)
- **Core**: `TaskItem.StartDate`(`DateTime?`。ローカルの日付だけ)。`TaskDateRules.Normalize(start, due, edited)`(開始日 ≦ 期限。編集した側を優先して他方を揃える。期限の時刻は保つ。`DateAdjustment` を返す)・`Notice`(詳細ペインの通知文)・`ShiftStart`(繰り返しの次回の開始日)。`TodayRules.IsStarted` と `IsInToday(…, startDate)`(開始日が未来なら対象外)。`TaskCsv`(列「開始日」。期限の前。取り込みは開始日 > 期限の行をエラー行にする)、`MarkdownExporter`(`📅 開始 〜 期限`)。
- **Data**: マイグレーション `AddTaskStartDate`(`Tasks.StartDate` を null 許容で追加するだけ)。`SetDueAsync` は `DateAdjustment` を返し、`SetStartAsync` を追加(いずれも `TaskDateRules.Normalize` を通す)。`ApplyFilter` の「今日」は `StartDate == null || StartDate < 明日` を足す(件数・今日の進捗〔`GetTodayProgressAsync`〕も同じクエリを使うので揃う)。ヒートマップの予定作業数(`GetPlannedCountsAsync`)は変えない。繰り返しの次回(`GenerateNextOccurrenceAsync`)は開始日を期限と同じ日数だけずらす。
- **開始前の見え方(v0.18.1)**: `TaskDateRules.StartMark` / `TodayNote`(開始日が今日より後のときだけ文字列を返す。`TodayRules.IsStarted` と同じ判定)。`TaskVM` が `_startMark`(未完了のみ)を期限の前に並べて補助行の「期限」の枠へ入れ、詳細ペインは `TodayStartNote`(「今日のタスクにする」の下)に注記を出す。かんばんのカードの補助行(`SubText`)は `TaskSubLineRules.ComposeCardText`(所属 → 開始前の印 → タグ → 通知 → 添付。v0.18.3)で組み立てる。
- **App**: 詳細ペインに「開始日」(`StartPicker` + 解除 + 通知文 `DateNoticeText`)。`MainViewModel.SetDueAsync` / `SetStartAsync` が `DateAdjustment` を返し、`MainWindow` が通知文を出す(別のタスクに移ると消える)。

## M14 G2・G3 の実装(ガントの画面。v0.18.10。D-033)
- **`GanttView`**(`src/ToDo.App/GanttView.cs`。コードだけで組む `UserControl`): ツールバー(日 / 週 / 月・今日へ)+ 左のタスクの列(`Canvas`。縦スクロールは `TranslateTransform` で連動)+ 時間軸の目盛り(`Canvas`。横は `TranslateTransform`)+ 本体(`ScrollViewer` の中の `Canvas`)+ 下部の「日付なし」(`Button` + `MenuFlyout`)。描くのは**見えている行と日だけ**(`GanttLayout.VisibleRows` / `VisibleDays`)で、`ViewChanged` のたびに描き直す。バーは `Rectangle`(期間)/ `Polygon`(◆ ▶)で、期限切れは右端の 1 日ぶんに赤の `Rectangle` を重ねる。色は `UiColors.ThemeBrush` と `GanttStyle`(ステータスの色)。透明の背景を付けた `Canvas` で、空白のクリックも受ける。
- **MainViewModel / MainWindow**: `IsGantt`(保存しない。かんばんとは `OnIsKanbanChanged` / `OnIsGanttChanged` で排他)・`CanGantt`(グループ / セクション選択時 = かんばんと同じ)・`ShowGantt`・見出し「グループ名 — ガント」。`TaskVM.GanttItem`(`GanttItems.From`)を `TasksReloaded` で `GanttView.Rebuild` へ渡す(グループ / セクションが変わったときだけ今日の位置へ、それ以外は見ている日付を保つ)。選択は `VM.SelectedTask` と共有(`GanttView.Select`)。狭いときの選択は詳細を全面に重ねる。テーマ・週の開始曜日の変更で `Redraw`。ガントのデータは表示中のフィルターの一覧(`VM.Tasks`)をそのまま使い、新しいクエリは無い。
- **未確認**: 実際の描画・スクロールの連動・体感は画面操作テスト待ち(`tests/ui/N5-Gantt.ps1` は未実行)。

## M14 の設計メモ(ガントチャート。D-033。G1 は v0.18.0、**G2 の計算〔Core の `GanttRules`〕は v0.18.4 で実装済み**。ガントの画面は**未実装**)
- **GanttRules の実装(v0.18.4)**: `GanttScale`(日 24 / 週 8 / 月 3 DIP)・`GanttRules`(`Range(tasks, today)`・`XOf` / `DateAt`・`Bar(start, due)` → `GanttBar`〔Span / DueOnly / StartOnly / None〕・`Rect(range, bar, scale)` → `GanttRect`〔期限だけは最小幅 12 の中央のマーク、開始日だけは 3 日ぶん(最小 24)の開いた形〕・`FitScale`〔時間軸が 20,000 DIP を超えるとき、日 → 週 → 月へ落とす〕・`Ticks(range, scale, weekStart)` → `GanttTick`〔月は全段階、週は日・週の段階、日は日の段階〕・`IsWeekend`・`CountUndated`)。`GanttRulesTests`(39 件)で固定。G4 の日付の編集は `GanttEdit`(v0.18.5。`MoveBy`・`ResizeStart`・`ResizeEnd`・`ResizeEndBy`・`DaysForDelta`〔ドラッグ量 → 日数のスナップ〕・`CanEdit`・`DragLabel`。端は反対側を越えず止まる。`GanttEditTests`)。保存は `TodoService.SetTaskDatesAsync(id, start, due, dueHasTime?)`(v0.18.6。開始日と期限を一度に保存して**直前の値〔`TaskDates`〕を返す**。Undo はその値を渡す。期限の時刻の有無は直前から引き継ぐ。繰り返しの期限は消せない。開始日 > 期限は `TaskDateRules.Normalize` で揃える。通知日時は動かさない)と `GetTaskDatesAsync`。`TodoServiceDatesTests`(20 件)で固定。画面(ポインター操作・Esc・Undo の操作)はまだ無い。
- **GanttLayout の実装(v0.18.7)**: `GanttItem`(表示中の一覧の 1 件)→ `Split`(日付あり / なし)→ `Rows(dated, bySection)`(`GanttRow`〔Section / Task・位置・高さ 28 DIP〕。見出しはセクションが変わるところだけ)。スクロールの仮想化は `VisibleRows(rows, scrollY, viewportHeight)`(二分探索)と `VisibleDays(range, scale, scrollX, viewportWidth)`(余白 3 行・3 日。範囲の外には出ない)で、**描くのは見えている行と日だけ**。`ScrollToToday`(今日を左から 1/4 に。端を越えない)・`TodayLineX`・`RowAt`・`TotalHeight`。`GanttLayoutTests`(24 件)で固定。画面(`GanttView`・`Canvas`・ScrollViewer との連動)はまだ無い。
- **GanttStyle・狭い幅の実装(v0.18.8)**: `GanttStyle.Of(item, now)` → `GanttBarStyle`〔塗りの色・不透明度・期限切れ〕(完了は #808080・0.55・強調なし。それ以外はステータスの色)、`Name` / `Tooltip`(読み上げ・ツールチップ)。`GanttRules.OverdueCap`(期限切れの強調の部分 = 右端の 1 日ぶん・最小 6 DIP。◆ は全体)。`GanttLayout.IsNarrow`(560 DIP 未満)・`ListColumnWidth`(0 または 1/3 を 160〜260 に)・`LabelX`(狭いときのタイトルの位置)。`GanttItem` に `DueHasTime` / `StatusColor` / `StatusName`(省略可)。`GanttStyleTests`(25 件)で固定。
- **GanttHitTest・GanttItems の実装(v0.18.9)**: `GanttHitTest.Test(rows, dated, range, scale, x, y)` → `GanttHit`〔行・タスクの添字・`GanttHitPart` = Body / StartEdge / EndEdge / None〕(端の掴みは 6 DIP、細いバーは幅の 1/3)。`MoveSelection`(見出しの行を飛ばす・端で止まる・見出しからは手前 / 次)・`FirstTaskRow` / `LastTaskRow`・`PageStep`・`ScrollToRow`。`GanttItems.From(TaskItem)`(ステータス・セクションを読み込んだタスクから `GanttItem`)。`GanttHitTests`(26 件)で固定。画面(`PointerPressed` / `Moved` / `Released`・`KeyDown`)はまだ無い。
- **Core(G1・G2)**: `TaskDateRules.Normalize(start, due, changed)`(開始日 ≦ 期限。編集した側を優先)、`GanttScale`(Day / Week / Month と 1 日あたりの DIP)、`GanttRules`(`Range(tasks, today)` = 表示範囲、`XOf(date)` / `DateAt(x)`、`Bar(task)` → 種類〔Span / DueOnly / StartOnly / None〕と開始・終了の位置、`Ticks(range, scale, weekStart)` = 目盛り〔月・週・日の見出しと週末〕、`Snap`、`MoveBy` / `ResizeStart` / `ResizeEnd`〔段階 4。`TaskDateRules` を通す〕)。純粋関数で、`GanttRulesTests` / `TaskDateRulesTests` で固定(境界: 開始 = 期限、月またぎ、うるう日、範囲が 1 日だけ)。`RecurrenceCalculator` は変えず、`TaskCompletionService` が次回の開始日を期限と同じ日数ずらす。
- **Data(G1)**: `Task.StartDate`(`DateTime?`、`start_date`)。マイグレーション `AddTaskStartDate`(null 許容の列の追加のみ。既存データは null)。インデックスは付けない(絞り込みに使わず、ガントは表示中の一覧を使うため)。`TodoService` の更新(`UpdateTaskAsync` など)で `TaskDateRules.Normalize` を通す。CSV(列「開始日」。インポートは列が無くても読める。`CsvRules` の列定義を拡張)・Markdown(開始日があれば「開始 〜 期限」)。ガント用のデータは**表示中のフィルターで取った一覧**(`GetTasksAsync(filter)`)を使い、新しいクエリは作らない(「日付なし」は同じ一覧から App で分ける)。
- **App(G2〜G4)**: `ViewMode` に `Gantt` を追加(かんばんと同じ切替。`MainViewModel.IsGantt` / `ShowGantt`)。`GanttView`(`UserControl`): 左の `ItemsRepeater` ではなく**自前描画**の `Canvas` 2 枚(タスクの列・時間軸)+ 縦スクロールの連動 + 上部の目盛り(固定)。見えている行・列だけを `Rectangle` / `TextBlock` として作り、スクロールで作り直す(プールして再利用)。色はステータスの色(`UiColors.Brush`)・テーマに追従(`Redraw`。`RedrawProgressForTheme` と同じ経路)。行の選択は `MainViewModel.SelectedTask` と共有(一覧・かんばんと同じ)。ズームは `GanttScale` と「今日へ」のボタン(ツールバーの右)。ドラッグ(G4)は `PointerPressed` / `Moved` / `Released` でスナップし、確定時だけ `TodoService` へ保存(ドラッグ中は描画だけ更新)。Esc で取り消し。変更は元に戻す(Undo)の対象にする(一覧の日付変更と同じ仕組みがあればそれに乗る。無ければ ★)。
- **性能の目標**: 5,000 件のバーで、開く・ズーム・スクロールがもたつかない(描画するのは見えている範囲だけ)。`PerformanceTests` に `GanttRules` の計算(5,000 件の `Bar` + `Ticks`)を追加。
- **「今日」から開始日が未来のタスクを除く(G1。確定 2026-11-25)**: `TodayRules` の対象判定に開始日を渡す(`StartDate` > 今日のローカル日付なら対象外。期限が今日でも、`TodayOn` を設定していても除く)。`SmartView.Today` のクエリ・ビューの件数・今日の消化状況(`TodayProgress`)が同じ判定を使うよう、判定は Core に 1 つだけ置く(単体テスト: 開始日なし / 今日以前 / 未来 × 期限が今日 / `TodayOn`)。ヒートマップの「予定作業数」(`GetDailyPlannedAsync`)は変えない。
- **既存への影響の確認項目**: バージョン・マイグレーション(既存 DB が開けること。`MigrationTests`)、CSV の互換(開始日の列が無い古い CSV)、バックアップ(DB の復元)、`TaskFilter` は変えない。
