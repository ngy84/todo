# ToDo

Windows ネイティブのタスク管理アプリ(WinUI 3 / C# / .NET 8 / SQLite)。

## 構成

- `src/ToDo.Core` — ドメイン(外部依存なし)
- `src/ToDo.Data` — EF Core + SQLite
- `src/ToDo.App` — WinUI 3 アプリ
- `tests/` — 単体テスト
- `docs/` — 仕様・設計・判断記録・検証(`spec.md` / `design.md` / `decisions.md` / `verification.md`)
- `packaging/` — MSIX 作成スクリプト(`docs/packaging.md` 参照)

## ビルド・テスト・実行

```
dotnet build ToDo.sln
dotnet test ToDo.sln
src/ToDo.App/bin/x64/Debug/net8.0-windows10.0.19041.0/ToDo.exe
```

環境変数 `TODO_DATA_DIR` でデータ保存先を変更できます。

## 変更履歴

[CHANGELOG.md](CHANGELOG.md) を参照してください。
