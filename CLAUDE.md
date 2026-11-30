# CLAUDE.md

Windows ネイティブのタスク管理アプリ(WinUI 3 / C# / .NET 8 / SQLite)。現在は v0.18.13(M0〜M9・M10(かんばんの複数選択を除く)・M11・M12・M13・M15・M16・画面の密度の設定・M14 の G1〔開始日〕 完了・G2〔ガントの閲覧〕と G3〔ズーム・狭い幅〕は実装済みで画面確認待ち・G4〔ドラッグ編集〕は実装済みで画面操作テスト(V-122)も合格。画面操作テストは v0.17.3 時点(2026-11-25)で主な項目を実施済み。未了・一部は V-102・V-103・V-108・V-109・V-111・V-113・V-114・V-116・V-124 と、v0.18.1〜v0.18.3 の V-129(かんばんのカードの印のみ)、v0.18.10 のガントの画面 V-120・V-121 の一部(期限切れの赤・縦スクロール・横スクロールのタイトル追従・ダーク)と V-123(docs/verification.md))。

## ドキュメント(正とする情報源)

| ファイル | 内容 |
|---|---|
| `docs/spec.md` | 機能仕様 |
| `docs/design.md` | 設計(構成、DB スキーマ、各機能の実装方針) |
| `docs/decisions.md` | 設計判断記録(D-xxx)と未決事項 |
| `docs/tasks.md` | 進行中のタスク(完了分は archive。残りは M10 のかんばんの複数選択、M14) |
| `docs/verification.md` | 未了・一部の検証項目(V-xxx)と検証状況 |
| `docs/mockups/` | 画面イメージ(ガントチャートのモック。SVG / PNG) |
| `docs/packaging.md` | MSIX 配布の手順(配布作業のときだけ) |
| `docs/archive/` | **アーカイブ。通常は読まない**(下記) |

### アーカイブ(`docs/archive/`)

トークン節約のため、更新・参照の頻度が低いもの(完了したタスク・OK の検証項目・D-013〜D-023・D-025〜D-029・版別の設計メモ・古い変更履歴・`ui-test-plan.md`)を移した。**過去の経緯を調べるときだけ**開く(一覧は `docs/archive/README.md`)。リリース時に、完了したタスク・OK になった検証行・古い版の記録を archive へ移す(ID は変えない)。`ui-test-plan.md` は画面操作テストを指示されたときだけ読む。

## 作業ルール

- 仕様を変更したら `docs/spec.md` を更新し、判断が伴う場合は `docs/decisions.md` に D-xxx として記録する。設計に影響する場合は `docs/design.md` も更新する。
- 作業の開始・完了時に `docs/tasks.md` のチェックを更新する。新しい要望は `tasks.md` にマイルストーン(M9 以降)として追加する。
- 機能を実装・修正したら、対応する `docs/verification.md` の項目を実施し、状態・日付・備考を記入する。検証項目が不足していれば追加する。
- 仕様の ★ は未確定の既定値。確定したら ★ を外し、`decisions.md` を「確定」に更新する。
- ドキュメントとコードが食い違ったらドキュメントを先に直す(または理由を `decisions.md` に残す)。
- **ドキュメントの修正抜けを防ぐ**: コミット・リリースの前に、変更した機能の用語(例: 「添付」「繰り返し」)で `docs/` を横断検索(`docs/archive/` は除く)し、`spec.md`・`design.md`・`decisions.md`・`verification.md`・`CHANGELOG.md`・`CLAUDE.md` の現在版の記述に古い記述が残っていないか確認する。関連する節が複数あることが多い(例: 仕様の該当節、操作・削除の節、設計の該当節、判断記録)。
- ドキュメントなど既存ファイルは**元の改行コードを保つ**(スクリプトで書き換えるときは、バイト単位で編集するか改行を変換しない。`git diff --stat` で意図しない全行の差分が出ていないか確認する)。

## 開発方針

- 構成: `src/ToDo.Core`(ドメイン、外部依存なし)/ `src/ToDo.Data`(EF Core + SQLite)/ `src/ToDo.App`(WinUI 3)、テストは `tests/`。依存方向は App → Data → Core。
- MVVM(CommunityToolkit.Mvvm)。ビジネスロジックは Core に置き、単体テストを書く(特に繰り返しの日付計算、ステータス制約)。
- 日時は UTC 保存、表示はローカルタイム。UI 文字列は日本語、リソース化する。
- ログにタスクのタイトル等の個人データを出さない。外部への送信はしない。

## バージョン

- 表記は `vX.Y.Z`(例: `v0.1.0`)。**ユーザーが指示するまでメジャー(X)は 0 のまま**。1 以上に上げない。
- 機能追加は Y、修正は Z を上げる。git タグ・アプリ表示・MSIX(`X.Y.Z.0`)のバージョンを一致させる。(D-012)

## git

- ブランチ: `main` + `feature/<名前>`。コミットは Conventional Commits(`feat:` `fix:` `docs:` `refactor:` `test:` `chore:`)。
- コミット・push はユーザーの指示があったときだけ行う。
- bin/obj、DB ファイル、バイナリはコミットしない。

## ビルド・テスト・実行

- ビルド: `dotnet build ToDo.sln`(App 単体は `dotnet build src/ToDo.App -p:Platform=x64`)
- テスト: `dotnet test ToDo.sln`
- 実行: `src/ToDo.App/bin/x64/Debug/net8.0-windows10.0.19041.0/ToDo.exe`
  - 環境変数 `TODO_DATA_DIR` でデータ保存先を変更できる(検証時は一時フォルダを指定し、本番データを触らない)。
- マイグレーション追加: `dotnet tool restore` → `dotnet ef migrations add <名前> -p src/ToDo.Data -o Migrations`
- 変更履歴は `CHANGELOG.md` に追記する。

## 画面操作テスト

- 画面操作テスト(UI Automation、マウス/キー操作の自動化、実アプリの起動操作)は、**ユーザーが指示したときにのみ実行する**。
- 既定の確認は `dotnet build` / `dotnet test` まで。UI の確認が必要なときは実行せず、実行してよいか提案する。
- `docs/verification.md` の手動項目は、指示があるまで「未」のままでよい。

## 配布(MSIX)

- `packaging\build-msix.ps1` で MSIX を作成(署名なし。`-Sign` で自己署名)。手順・データ移行・バックアップは `docs/packaging.md`。
- リリース時は `src/ToDo.App/ToDo.App.csproj` の `Version`(D-012)を更新し、MSIX・タグと一致させる。
- 画面操作テストの実施待ち項目は `docs/archive/ui-test-plan.md`(`verification.md` から生成した一覧。画面操作テストの指示があったときだけ読む)。ユーザーの指示で実施したら、`verification.md` と両方を更新する。画面操作のスクリプトは `tests/ui/`(`pwsh -File` で実行。PowerShell のエイリアス `rd` などと同名の関数を作らない)。
- ビルド出力が実行中の ToDo.exe(トレイ常駐を含む)にロックされることがある。ユーザーのプロセスは停止せず、`-p:OutDir=<別の場所>` でビルドを検証する。
