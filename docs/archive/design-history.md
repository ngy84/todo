# 設計(履歴・アーカイブ)

v0.1.0 実装との差異メモと、v0.2.0〜v0.7.0 の追加メモ。通常は読まない。現行の設計は `docs/design.md`。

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

## 15. v0.7.5〜v0.7.11 の追加(M8・M9。v0.7.13 で design.md から移動)

### v0.7.5 の追加(M8)
- Core: `TagListRules`(左ペインに出すタグの選択: 使用頻度順の上位 + 選択中、検索、全件)、`StartupViewRules`(起動時の画面の決定)。
- Data: `TodoService.GetTagUsageAsync`(タグごとの使用件数)、`RenameTagAsync`(同名は拒否)。設定キー `SettingKeys.StartupView` / `LastView`(Settings テーブルに保存。マイグレーション不要)。
- App: `TagVM`、`MainViewModel.TagList`(入れ替え中は `TagListUpdating`/`TagListUpdated` で View が選択状態を保つ)、`RestoreStartupViewAsync`、設定画面の「起動時に開く画面」。

### v0.7.6 の追加(M8 8-3)
- Data: `QueryTasksAsync` はグループ指定(かんばんでない)のとき、セクション順 → タスク順で返す。`GetOrCreateDefaultSectionAsync`(グループの「未分類」を取得/作成)。設定キー `SettingKeys.GroupListMode`。
- App: `MainViewModel.CurrentGroupNode` / `IsGroupList` / `ShowGroupedList` / `GroupBySection`、`TaskGroup`(見出し付き一覧の 1 セクション)、`MainWindow.ApplyTaskListSource`(一覧の表示元を通常 / グループ化で切替)。

### v0.7.7 の追加(M8 8-6)
- Core: `Shortcuts.cs`(`ShortcutCommand` / `ShortcutScope` / `KeyChord` / `KeyNames` / `ShortcutRules`: 定義・既定・検証・保存形式)。
- Data: 設定キー `SettingKeys.Shortcuts`。
- App: `MainWindow.Shortcuts`(ルートの KeyDown でどこでも有効なコマンド、一覧・検索欄のコマンドは各 KeyDown で `ChordOf` と照合)、`MainViewModel.LoadShortcutsAsync/SaveShortcutsAsync`、設定画面 `SettingsDialog.BuildShortcutsEditor`(キーのボタンを押してから割り当てるキーを押す。変更はその場で保存・反映)。

(v0.1.0 実装との差異メモと、v0.2.0〜v0.7.0 の追加メモは `docs/archive/design-history.md`。通常は読まない。)

### v0.7.8 の追加(M8 8-5)
- Core: `PaneLayoutRules`(ペインの幅・自動折りたたみのしきい値・表示の判定)。Data: 設定キー `SettingKeys.NavCollapsed` / `DetailOpen`。
- App: `MainWindow.Layout`(`ApplyPaneLayout` が設定・ウィンドウ幅・選択中のタスクから列幅と表示を決める。`NavFull` / `NavRail` / `DetailScroll` / `OpenDetailButton`)、`Native/WindowMinSize.EnsureAtLeast`(起動時の最小の大きさの確保)。

### v0.7.9 の追加(M9 9-1・9-2)
- Core: `GroupBySectionRules`(「セクション別」の状態の決定・旧設定からの移行)。Data: 設定キー `SettingKeys.GroupBySection`(`GroupListMode` は旧設定として読み取りのみ)。
- App: `MainViewModel.GroupBySection` / `ShowSectionToggle`(旧 `GroupListGrouped` と `KanbanSwimlane` を統合)、`MainWindow.xaml` の `SectionToggle`、詳細ペインの並びの変更。
- App: `CompactTimePicker`(時・分のコンボボックスによる時刻入力。期限・通知で使用)。Core: `TimeChoices`(時・分の選択肢)。

### v0.7.10 の追加(M9 9-3)
- App: 左ペインの開閉トグルを `NavFull` / `NavRail` の先頭に、設定を最下段に配置。`SmartViewItem.Glyph`、`MainWindow.Layout.UpdateRailSelection`。Core: `PaneLayoutRules.NavRailWidth` を 56 に変更。

### v0.7.11 の追加(M9 9-4)
- App: `MainWindow.RowMenus`(行メニューの定義・右クリック/キーボード/「…」からの表示・「…」の表示制御)、行テンプレート(タスク・ツリー・タグ)に `MoreButton`(Opacity 0 → ホバー/フォーカス/選択で 1)、`TaskVM.IsFlagged`。

## 16. v0.7.12〜v0.12.3 の追加(v0.17.3 で design.md から移動)

### v0.7.12 の追加(M9 9-5)
- Core: `PaneLayoutRules` を段階(`LayoutMode`: 広い/中/狭い)と詳細の表示(`DetailPlacement`: なし/右のペイン/全面に重ねる)の規則に作り直した(最小サイズ 360 x 480、しきい値 700・900)。
- App: `MainWindow.Layout`(`ApplyPaneLayout` が段階に応じて列幅・オーバーレイ・ボタンを切り替える)、`DialogLayout`(ダイアログの高さをウィンドウに収める)、ツールバーの `ScrollViewer`、`NavScrim`(左ナビのオーバーレイの背景)、`DetailBackButton`。最小サイズは `PaneLayoutRules.MinWindowWidth` / `MinWindowHeight`。
- v0.7.12(修正): 一覧の行の 2 行目は TaskSubLineRules(Core)で組み立て、TaskVM.Line* を Run で並べる。行の右の列(期限・進捗・ステータス)は廃止。
- v0.7.12(修正): 行の「…」は項目の右端に重ねる(MoreButton とフェードの矩形を 1 つの Grid にまとめ、その不透明度で出し入れ)。2 行目に期限のアイコン(📅)とステータスの色丸(TaskVM.StatusBrush)。


### v0.7.13 の修正(画面操作テストの結果。D-023)
- タグ検索は UpdateSourceTrigger=PropertyChanged。タスク一覧の Enter は AddHandler(handledEventsToo)で受ける(MainWindow.Shortcuts)。
- 設定画面: ショートカットの拒否理由は行ごと(rowErrors)。バックアップ/復元は本文のボタン(押すとダイアログを閉じて、ExportAsync / RestoreAsync を実行)。
- 行の「…」: List_PointerExited で CursorPosition(Native。GetCursorPos + ScreenToClient)を使い、窓外へ出たかを確認。
- 添付のドロップ: AddFromDataPackageAsync は FileDrop(TryReadFileDropPathsAsync)を先に読む。Safe() は COM・IO・権限の例外も捕捉する。
- 画面操作テスト(tests/ui): B0(B 用データ)・G1(バックアップ/復元)を追加。ホバーは Move-Mouse(mouse_event の絶対移動)。

### v0.8.0 の追加(M15 突発タスク。D-025)
- Core: `TodayRules`(今日ビューの対象・持ち越し)。`TaskSubLineRules.Compose` に `today` 引数(行の 2 行目の ☀ の印)。
- Data: `Group.IsSystem`・`TaskItem.TodayOn`(マイグレーション `InboxAndTodayTask`)。`TodoService.Inbox.cs`: `GetOrCreateInboxAsync` / `GetInboxSectionAsync` / `CreateInboxTaskAsync` / `SetTaskTodayAsync`。システムグループは改名・削除・セクションの変更・並べ替えを拒否。`ApplyFilter` の「今日」は期限が今日 ∪ 今日のタスク。
- App: `NavNode.IsInbox` / `InboxSectionId` / `Display`、`MainViewModel.IsInboxContext` / `EffectiveGroupBySection` / `ToggleTodayAsync`、「今日」「すべて」の追加(`AddTaskAsync`)、詳細ペインの `TodayToggle`、行・カードのメニュー。

### v0.9.0 の追加(M10 一括操作。D-026)
- Core: `BulkTextParser`(貼り付けテキスト → `ParsedTask`)。Data: `TodoService.Bulk.cs`(一括の完了・未完了・削除・移動・フラグ・今日、複数件の追加)と `BulkResult`。
- App: `MainWindow.Bulk.cs`(一括操作パネル・メニュー・キー・貼り付け)、`MainViewModel.SetSelection` / `SelectedCount` / `IsBulk` / `Bulk*Async` / `AddTasksAsync`。

### v0.10.0 の追加(M10-4 CSV・M11 Markdown。D-027)
- Core: `Csv`(解析・書き出し・文字コード判定)、`TaskCsv`(`CsvTask` / `CsvImportPreview`)、`MarkdownExporter`(`MdGroup` / `MdSection` / `MdTask` / `MarkdownOptions`)。
- Data: `TodoService.Export.cs`(`GetCsvTasksAsync` / `GetMarkdownGroupAsync` / `ImportCsvAsync`)。
- App: `MainWindow.Export.cs`(メニュー項目・ファイル選択・プレビューと確認ダイアログ・クリップボード)、`MainViewModel.ImportCsvAsync` ほか。

### v0.11.0 の追加(M12 テーマ。D-028)
- Core: `ThemeRules`(`ThemeMode` / `ThemePreset` / `ThemeColors` / `Resolve` / `Shades`)、`ContrastRules`、`GroupColorRules`。Data: `SettingKeys.ThemeMode` / `ThemePreset`、`TodoService.SetGroupColorAsync`。
- App: `MainWindow.Theme.cs`(`ApplyTheme`・グループの色の選択)、`ThemeManager`(起動時のアクセント色)、設定画面の「テーマ」「配色」、`NavNode.Color` / `DotText` / `ColorBrush`。

### v0.12.2〜v0.12.3 の追加(ダークモードの点検・余白。D-028・D-029)
- App: `UiColors.Theme`(`ApplyTheme` が設定する Light / Dark)と、それで解決する `UiColors.ThemeBrush`(`ThemeDictionaries` を再帰探索)。`MainWindow.Fade.cs` の `ThemeColor` も同じ経路。ContentDialog・Flyout は `RequestedTheme = UiColors.Theme`。期限切れ・今日の文字色は `MainWindow.xaml` の `OverdueTextBrush` / `TodayTextBrush`(`ConfigureFadeBrushes` がライト/ダークで切替)、かんばんのカードは `KanbanCard.xaml` の ThemeDictionaries。`ApplyTheme` の最後で `RebuildBoard()`。
- Core: `ThemeRules.Resolve` のスタンダード(ライト)の `Layer` を `#F3F3F3` に。`PaneLayoutRules.NavRailWidth` = 36。ハンバーガー・レールのボタンは 28 x 28 DIP(`MainWindow.xaml`)。

### v0.12.0 の追加(独自のタイトルバー。D-029)
- `MainWindow.xaml`: `Root` を 2 行(`TitleBarGrid` / `ContentGrid`)に。`MainWindow.TitleBar.cs`: `ConfigureTitleBar` / `UpdateTitleBarInsets` / `ApplyTitleBarTheme`(`ApplyTheme` から呼ぶ)/ `NavToggle_Click`。
