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

v0.7.5〜v0.7.11 の追加メモは docs/archive/design-history.md(通常は読まない)。

## v0.7.12 の追加(M9 9-5)
- Core: `PaneLayoutRules` を段階(`LayoutMode`: 広い/中/狭い)と詳細の表示(`DetailPlacement`: なし/右のペイン/全面に重ねる)の規則に作り直した(最小サイズ 360 x 480、しきい値 700・900)。
- App: `MainWindow.Layout`(`ApplyPaneLayout` が段階に応じて列幅・オーバーレイ・ボタンを切り替える)、`DialogLayout`(ダイアログの高さをウィンドウに収める)、ツールバーの `ScrollViewer`、`NavScrim`(左ナビのオーバーレイの背景)、`DetailBackButton`。最小サイズは `PaneLayoutRules.MinWindowWidth` / `MinWindowHeight`。
- v0.7.12(修正): 一覧の行の 2 行目は TaskSubLineRules(Core)で組み立て、TaskVM.Line* を Run で並べる。行の右の列(期限・進捗・ステータス)は廃止。
- v0.7.12(修正): 行の「…」は項目の右端に重ねる(MoreButton とフェードの矩形を 1 つの Grid にまとめ、その不透明度で出し入れ)。2 行目に期限のアイコン(📅)とステータスの色丸(TaskVM.StatusBrush)。


## v0.7.13 の修正(画面操作テストの結果。D-023)
- タグ検索は UpdateSourceTrigger=PropertyChanged。タスク一覧の Enter は AddHandler(handledEventsToo)で受ける(MainWindow.Shortcuts)。
- 設定画面: ショートカットの拒否理由は行ごと(rowErrors)。バックアップ/復元は本文のボタン(押すとダイアログを閉じて、ExportAsync / RestoreAsync を実行)。
- 行の「…」: List_PointerExited で CursorPosition(Native。GetCursorPos + ScreenToClient)を使い、窓外へ出たかを確認。
- 添付のドロップ: AddFromDataPackageAsync は FileDrop(TryReadFileDropPathsAsync)を先に読む。Safe() は COM・IO・権限の例外も捕捉する。
- 画面操作テスト(tests/ui): B0(B 用データ)・G1(バックアップ/復元)を追加。ホバーは Move-Mouse(mouse_event の絶対移動)。

## v0.8.0 の追加(M15 突発タスク。D-025)
- Core: `TodayRules`(今日ビューの対象・持ち越し)。`TaskSubLineRules.Compose` に `today` 引数(行の 2 行目の ☀ の印)。
- Data: `Group.IsSystem`・`TaskItem.TodayOn`(マイグレーション `InboxAndTodayTask`)。`TodoService.Inbox.cs`: `GetOrCreateInboxAsync` / `GetInboxSectionAsync` / `CreateInboxTaskAsync` / `SetTaskTodayAsync`。システムグループは改名・削除・セクションの変更・並べ替えを拒否。`ApplyFilter` の「今日」は期限が今日 ∪ 今日のタスク。
- App: `NavNode.IsInbox` / `InboxSectionId` / `Display`、`MainViewModel.IsInboxContext` / `EffectiveGroupBySection` / `ToggleTodayAsync`、「今日」「すべて」の追加(`AddTaskAsync`)、詳細ペインの `TodayToggle`、行・カードのメニュー。

## v0.9.0 の追加(M10 一括操作。D-026)
- Core: `BulkTextParser`(貼り付けテキスト → `ParsedTask`)。Data: `TodoService.Bulk.cs`(一括の完了・未完了・削除・移動・フラグ・今日、複数件の追加)と `BulkResult`。
- App: `MainWindow.Bulk.cs`(一括操作パネル・メニュー・キー・貼り付け)、`MainViewModel.SetSelection` / `SelectedCount` / `IsBulk` / `Bulk*Async` / `AddTasksAsync`。

## v0.10.0 の追加(M10-4 CSV・M11 Markdown。D-027)
- Core: `Csv`(解析・書き出し・文字コード判定)、`TaskCsv`(`CsvTask` / `CsvImportPreview`)、`MarkdownExporter`(`MdGroup` / `MdSection` / `MdTask` / `MarkdownOptions`)。
- Data: `TodoService.Export.cs`(`GetCsvTasksAsync` / `GetMarkdownGroupAsync` / `ImportCsvAsync`)。
- App: `MainWindow.Export.cs`(メニュー項目・ファイル選択・プレビューと確認ダイアログ・クリップボード)、`MainViewModel.ImportCsvAsync` ほか。

## v0.11.0 の追加(M12 テーマ。D-028)
- Core: `ThemeRules`(`ThemeMode` / `ThemePreset` / `ThemeColors` / `Resolve` / `Shades`)、`ContrastRules`、`GroupColorRules`。Data: `SettingKeys.ThemeMode` / `ThemePreset`、`TodoService.SetGroupColorAsync`。
- App: `MainWindow.Theme.cs`(`ApplyTheme`・グループの色の選択)、`ThemeManager`(起動時のアクセント色)、設定画面の「テーマ」「配色」、`NavNode.Color` / `DotText` / `ColorBrush`。

## v0.12.2〜v0.12.3 の追加(ダークモードの点検・余白。D-028・D-029)
- App: `UiColors.Theme`(`ApplyTheme` が設定する Light / Dark)と、それで解決する `UiColors.ThemeBrush`(`ThemeDictionaries` を再帰探索)。`MainWindow.Fade.cs` の `ThemeColor` も同じ経路。ContentDialog・Flyout は `RequestedTheme = UiColors.Theme`。期限切れ・今日の文字色は `MainWindow.xaml` の `OverdueTextBrush` / `TodayTextBrush`(`ConfigureFadeBrushes` がライト/ダークで切替)、かんばんのカードは `KanbanCard.xaml` の ThemeDictionaries。`ApplyTheme` の最後で `RebuildBoard()`。
- Core: `ThemeRules.Resolve` のスタンダード(ライト)の `Layer` を `#F3F3F3` に。`PaneLayoutRules.NavRailWidth` = 36。ハンバーガー・レールのボタンは 28 x 28 DIP(`MainWindow.xaml`)。

## v0.12.0 の追加(独自のタイトルバー。D-029)
- `MainWindow.xaml`: `Root` を 2 行(`TitleBarGrid` / `ContentGrid`)に。`MainWindow.TitleBar.cs`: `ConfigureTitleBar` / `UpdateTitleBarInsets` / `ApplyTitleBarTheme`(`ApplyTheme` から呼ぶ)/ `NavToggle_Click`。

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

## M14 の設計メモ(ガントチャート。D-033。**設計のみ。未実装**)
- **Core(G1・G2)**: `TaskDateRules.Normalize(start, due, changed)`(開始日 ≦ 期限。編集した側を優先)、`GanttScale`(Day / Week / Month と 1 日あたりの DIP)、`GanttRules`(`Range(tasks, today)` = 表示範囲、`XOf(date)` / `DateAt(x)`、`Bar(task)` → 種類〔Span / DueOnly / StartOnly / None〕と開始・終了の位置、`Ticks(range, scale, weekStart)` = 目盛り〔月・週・日の見出しと週末〕、`Snap`、`MoveBy` / `ResizeStart` / `ResizeEnd`〔段階 4。`TaskDateRules` を通す〕)。純粋関数で、`GanttRulesTests` / `TaskDateRulesTests` で固定(境界: 開始 = 期限、月またぎ、うるう日、範囲が 1 日だけ)。`RecurrenceCalculator` は変えず、`TaskCompletionService` が次回の開始日を期限と同じ日数ずらす。
- **Data(G1)**: `Task.StartDate`(`DateTime?`、`start_date`)。マイグレーション `AddTaskStartDate`(null 許容の列の追加のみ。既存データは null)。インデックスは付けない(絞り込みに使わず、ガントは表示中の一覧を使うため)。`TodoService` の更新(`UpdateTaskAsync` など)で `TaskDateRules.Normalize` を通す。CSV(列「開始日」。インポートは列が無くても読める。`CsvRules` の列定義を拡張)・Markdown(開始日があれば「開始 〜 期限」)。ガント用のデータは**表示中のフィルターで取った一覧**(`GetTasksAsync(filter)`)を使い、新しいクエリは作らない(「日付なし」は同じ一覧から App で分ける)。
- **App(G2〜G4)**: `ViewMode` に `Gantt` を追加(かんばんと同じ切替。`MainViewModel.IsGantt` / `ShowGantt`)。`GanttView`(`UserControl`): 左の `ItemsRepeater` ではなく**自前描画**の `Canvas` 2 枚(タスクの列・時間軸)+ 縦スクロールの連動 + 上部の目盛り(固定)。見えている行・列だけを `Rectangle` / `TextBlock` として作り、スクロールで作り直す(プールして再利用)。色はステータスの色(`UiColors.Brush`)・テーマに追従(`Redraw`。`RedrawProgressForTheme` と同じ経路)。行の選択は `MainViewModel.SelectedTask` と共有(一覧・かんばんと同じ)。ズームは `GanttScale` と「今日へ」のボタン(ツールバーの右)。ドラッグ(G4)は `PointerPressed` / `Moved` / `Released` でスナップし、確定時だけ `TodoService` へ保存(ドラッグ中は描画だけ更新)。Esc で取り消し。変更は元に戻す(Undo)の対象にする(一覧の日付変更と同じ仕組みがあればそれに乗る。無ければ ★)。
- **性能の目標**: 5,000 件のバーで、開く・ズーム・スクロールがもたつかない(描画するのは見えている範囲だけ)。`PerformanceTests` に `GanttRules` の計算(5,000 件の `Bar` + `Ticks`)を追加。
- **「今日」から開始日が未来のタスクを除く(G1。確定 2026-11-25)**: `TodayRules` の対象判定に開始日を渡す(`StartDate` > 今日のローカル日付なら対象外。期限が今日でも、`TodayOn` を設定していても除く)。`SmartView.Today` のクエリ・ビューの件数・今日の消化状況(`TodayProgress`)が同じ判定を使うよう、判定は Core に 1 つだけ置く(単体テスト: 開始日なし / 今日以前 / 未来 × 期限が今日 / `TodayOn`)。ヒートマップの「予定作業数」(`GetDailyPlannedAsync`)は変えない。
- **既存への影響の確認項目**: バージョン・マイグレーション(既存 DB が開けること。`MigrationTests`)、CSV の互換(開始日の列が無い古い CSV)、バックアップ(DB の復元)、`TaskFilter` は変えない。
