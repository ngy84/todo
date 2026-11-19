# 配布(MSIX)と保存先・データ移行

ToDo は 2 通りで実行できる。

| 形態 | 作り方 | 自動起動 | データの保存先 |
|---|---|---|---|
| 未パッケージ(exe) | `dotnet build` / `dotnet publish` | HKCU の Run キー(`--background`) | `%LOCALAPPDATA%\ToDo\` |
| MSIX パッケージ | `packaging\build-msix.ps1` | StartupTask(マニフェストで宣言) | パッケージの LocalCache(`%LOCALAPPDATA%\Packages\ToDo.TaskManager_…\LocalCache\Local\ToDo\`) |

同じ exe が、未パッケージでも MSIX でも動作する(パッケージ ID の有無を実行時に判定して、自動起動の方式を切り替える)。

## MSIX の作成

```powershell
# 署名なし(パッケージの構成確認用。インストールはできない)
packaging\build-msix.ps1

# 自己署名で署名(ローカルで試す用)。証明書 CN=ToDo Dev を現在のユーザーの個人ストアに作成し、.cer を出力する
packaging\build-msix.ps1 -Sign
```

出力は `artifacts\msix\ToDo_<version>.0_x64.msix`(`-OutDir` で変更可)。バージョンは `src\ToDo.App\ToDo.App.csproj` の `Version`(D-012)に合わせる。

仕組み: `dotnet publish`(win-x64、.NET と Windows App SDK を同梱)→ ロゴ画像を生成 → `packaging\AppxManifest.template.xml` から `AppxManifest.xml` を生成 → MakeAppx(NuGet の `Microsoft.Windows.SDK.BuildTools` に含まれる)でパッケージ化 → 任意で SignTool で署名。Visual Studio や Windows SDK のインストールは不要(ビルド済みであれば)。

## インストール(自己署名の場合)

1. `-Sign` で作成した `artifacts\msix\ToDoDev.cer` を、**管理者として** 「信頼された人」へインポートする。
   `Import-Certificate -FilePath ToDoDev.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople`
2. `Add-AppxPackage artifacts\msix\ToDo_<version>.0_x64.msix`
3. 更新は、同じ発行元・より大きいバージョンの .msix を `Add-AppxPackage` する(データは保持される)。
4. 削除は「設定 → アプリ」、または `Get-AppxPackage ToDo.TaskManager | Remove-AppxPackage`。**パッケージのデータ(タスク・添付)も削除される**ので、事前にバックアップを取ること。

一般配布する場合は、信頼された証明書での署名(または Microsoft Store 経由)が必要。

## 未パッケージ版からのデータ移行

MSIX 版は保存先が別(パッケージの領域)のため、未パッケージ版のデータは自動では引き継がれない。

1. 未パッケージ版の ToDo で「設定 → バックアップを作成…」で ZIP を保存する。
2. MSIX 版をインストールして起動し、「設定 → バックアップから復元…」でその ZIP を選ぶ。

(逆方向も同様。バージョンが新しいアプリで作ったバックアップは、古いアプリでは復元できない。)

## バックアップ / 復元

- 設定画面から、すべてのデータ(タスク・設定・添付ファイル)を 1 つの ZIP に保存/復元する。
- ZIP の構成: `manifest.json`(アプリのバージョン、作成日時、最後のマイグレーション、件数)/ `todo.db`(DB のスナップショット)/ `attachments\…`。
- 復元は現在のデータをすべて置き換える。復元の直前の状態は `backups\auto-before-restore-<日時>.zip`(データフォルダ内)へ自動で保存される。
- 次のバックアップは復元しない(現在のデータは変更されない): ZIP でない・manifest がない・新しい形式・より新しいバージョンのアプリで作られた(未知のマイグレーションを含む)・DB が壊れている・不正なパスを含む。

## 通知について

- MSIX 版では、トーストのクリックでアプリを起動するための宣言(`windows.toastNotificationActivation` と COM サーバー)をマニフェストに含めている。
- 未パッケージ版でのトースト登録は環境依存。設定画面の「テスト通知を送る」で確認する。

## アイコン

- 元画像: `packaging\icons\`(`todo-icon.svg` が原本、`todo-icon-32/64/128/256/1024.png`)。
- アプリのアイコン `src\ToDo.App\Assets\todo-icon.ico` は `packaging\make-icon.ps1` で上の PNG から生成する(16・24・32・48・64・128・256 px)。アイコンを差し替えたときだけ実行し、生成した .ico をコミットする。
- 使われる場所: exe のアイコン(`ApplicationIcon`。タスクバー・エクスプローラー・タスクトレイ)、ウィンドウのタイトルバー(`AppWindow.SetIcon`)、MSIX のロゴ(`build-msix.ps1` が 1024px の PNG から 44・50・150 px を生成)。
