using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using ToDo.App.Native;
using ToDo.App.ViewModels;
using ToDo.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace ToDo.App;

/// <summary>添付ファイル(追加・貼り付け・ドラッグ&ドロップ・プレビュー・開く)。</summary>
public sealed partial class MainWindow
{
    /// <summary>テキスト入力欄以外にフォーカスがあるときの貼り付けのショートカット(既定 Ctrl+V)を、添付の貼り付けとして扱う。</summary>
    private void RegisterPasteAccelerator()
    {
        _globalShortcutActions[ShortcutCommand.PasteAttachment] = (() =>
        {
            // 入力欄の通常の貼り付けは邪魔しない
            var focused = FocusManager.GetFocusedElement(Root.XamlRoot);
            if (focused is TextBox or PasswordBox or RichEditBox or NumberBox or AutoSuggestBox) return false;
            if (VM.CurrentTask == null) return false;

            var view = Clipboard.GetContent();
            if (!HasAttachableContent(view)) return false;
            _ = Safe(() => AddFromDataPackageAsync(view, fromClipboard: true));
            return true;
        });
    }

    private static bool HasAttachableContent(DataPackageView view) =>
        view.Contains(StandardDataFormats.StorageItems) || view.Contains(StandardDataFormats.Bitmap);

    // ───────── 追加 ─────────

    private async void AttachAdd_Click(object sender, RoutedEventArgs e)
    {
        if (VM.CurrentTask == null) return;
        var picker = new FileOpenPicker();
        // 未パッケージのアプリでは、ピッカーにウィンドウを関連付ける必要がある
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        picker.FileTypeFilter.Add("*");

        var files = await picker.PickMultipleFilesAsync();
        if (files == null || files.Count == 0) return;
        await Safe(() => AddFilesAsync(files));
    }

    private async void AttachPaste_Click(object sender, RoutedEventArgs e)
    {
        if (VM.CurrentTask == null) return;
        var view = Clipboard.GetContent();
        if (!HasAttachableContent(view))
        {
            await ShowMessageAsync("クリップボードに、添付できるファイルや画像がありません。");
            return;
        }
        await Safe(() => AddFromDataPackageAsync(view, fromClipboard: true));
    }

    private void Detail_DragOver(object sender, DragEventArgs e)
    {
        if (VM.CurrentTask == null || !HasAttachableContent(e.DataView)) return;
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.Caption = "添付する";
    }

    private async void Detail_Drop(object sender, DragEventArgs e)
    {
        if (VM.CurrentTask == null || !HasAttachableContent(e.DataView)) return;
        var deferral = e.GetDeferral();
        try { await Safe(() => AddFromDataPackageAsync(e.DataView)); }
        finally { deferral.Complete(); }
    }

    /// <summary>ドラッグ&ドロップ・貼り付けの内容(ファイル or 画像)を添付する。</summary>
    /// <param name="fromClipboard">
    /// クリップボードの貼り付けか。WinRT の <c>GetStorageItemsAsync</c> は多数のファイルを先頭 16 件に切り詰める(検証で確認)ため、
    /// 貼り付けでは OLE(CF_HDROP)で全件のパスを取得する。
    /// </param>
    private async Task AddFromDataPackageAsync(DataPackageView view, bool fromClipboard = false)
    {
        if (fromClipboard)
        {
            var clipboardPaths = ClipboardFiles.GetFilePaths();
            if (clipboardPaths.Count > 0)
            {
                // フォルダは AddAttachmentsAsync が「フォルダは添付できません」と案内する
                var errors = await VM.AddAttachmentsAsync(clipboardPaths);
                if (errors.Count > 0) await ShowMessageAsync(string.Join("\n", errors));
                return;
            }
        }

        if (view.Contains(StandardDataFormats.StorageItems))
        {
            // ドロップは、生の FileDrop(DROPFILES)のパス一覧を先に使う。GetStorageItemsAsync は、多数のファイルでは
            // 先頭 16 件に切れ、1 件ずつ StorageFile を作るため遅く、その間にドラッグ元が閉じると COMException になる
            // (画面操作テストで、20 ファイルのドロップがアプリの異常終了につながることが分かった)
            var dropPaths = await TryReadFileDropPathsAsync(view);
            if (dropPaths.Count > 0)
            {
                var dropErrors = await VM.AddAttachmentsAsync(dropPaths);   // フォルダは「フォルダは添付できません」と案内される
                if (dropErrors.Count > 0) await ShowMessageAsync(string.Join("\n", dropErrors));
                return;
            }

            // FileDrop が無いとき(仮想ファイルなど)は、WinRT の StorageItems で代替する
            var items = await view.GetStorageItemsAsync();
            var files = items.OfType<StorageFile>().ToList();
            if (files.Count > 0)
            {
                await AddFilesAsync(files);
                return;
            }
            await ShowMessageAsync("フォルダは添付できません。ファイルを選択してください。");
            return;
        }

        if (view.Contains(StandardDataFormats.Bitmap))
        {
            var reference = await view.GetBitmapAsync();
            using var winrtStream = await reference.OpenReadAsync();
            using var stream = winrtStream.AsStreamForRead();
            var name = $"貼り付け画像-{DateTime.Now:yyyyMMdd-HHmmss}.png";
            if (await VM.AddAttachmentStreamAsync(stream, name) is { } error) await ShowMessageAsync(error);
        }
    }

    /// <summary>FileDrop 形式(DROPFILES)のデータからパス一覧を読む。読めなければ空。</summary>
    private static async Task<IReadOnlyList<string>> TryReadFileDropPathsAsync(DataPackageView view)
    {
        try
        {
            if (!view.AvailableFormats.Contains("FileDrop", StringComparer.OrdinalIgnoreCase)) return Array.Empty<string>();
            var data = await view.GetDataAsync("FileDrop");
            var winrtStream = WinRT.CastExtensions.As<Windows.Storage.Streams.IRandomAccessStream>(data);
            using var stream = winrtStream.AsStreamForRead();
            using var ms = new MemoryStream();
            await stream.CopyToAsync(ms);
            return DropFiles.ParsePaths(ms.ToArray());
        }
        catch (Exception ex)
        {
            AppLog.Error($"FileDrop の読み取りに失敗: {ex.GetType().Name}");
            return Array.Empty<string>();
        }
    }

    private async Task AddFilesAsync(IEnumerable<StorageFile> files)
    {
        var errors = new List<string>();
        var paths = new List<string>();
        foreach (var file in files)
        {
            if (!string.IsNullOrEmpty(file.Path)) { paths.Add(file.Path); continue; }

            // パスを持たないファイル(仮想ファイルなど)はストリーム経由で添付する
            try
            {
                using var stream = await file.OpenStreamForReadAsync();
                if (await VM.AddAttachmentStreamAsync(stream, file.Name) is { } error) errors.Add(error);
            }
            catch (IOException ex) { errors.Add($"「{file.Name}」を読み込めませんでした: {ex.Message}"); }
        }
        if (paths.Count > 0) errors.AddRange(await VM.AddAttachmentsAsync(paths));
        if (errors.Count > 0) await ShowMessageAsync(string.Join("\n", errors));
    }

    // ───────── 一覧の操作 ─────────

    /// <summary>画像は 1 クリックでプレビュー(「…」ボタンの操作は除く)。</summary>
    private async void AttachmentList_Tapped(object sender, TappedRoutedEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source || IsInsideButton(source)) return;
        if ((source as FrameworkElement)?.DataContext is AttachmentVM { IsImage: true } image)
            await PreviewImageAsync(image);
    }

    /// <summary>画像以外は ダブルクリックで既定のアプリで開く。</summary>
    private async void AttachmentList_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (e.OriginalSource is not DependencyObject source || IsInsideButton(source)) return;
        if ((source as FrameworkElement)?.DataContext is AttachmentVM { IsImage: false } file)
            await OpenAttachmentAsync(file);
    }

    private static bool IsInsideButton(DependencyObject d)
    {
        for (var cur = d; cur != null; cur = VisualTreeHelper.GetParent(cur))
            if (cur is Microsoft.UI.Xaml.Controls.Primitives.ButtonBase) return true;
        return false;
    }

    private async void AttachOpen_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: AttachmentVM a }) await OpenAttachmentAsync(a);
    }

    private async void AttachReveal_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: AttachmentVM a }) return;
        if (!File.Exists(a.FullPath)) { await ShowMessageAsync("ファイルが見つかりません。"); return; }
        try { Process.Start("explorer.exe", $"/select,\"{a.FullPath}\""); }
        catch (Exception ex) { AppLog.Error("AttachReveal", ex); }
    }

    private async void AttachRemove_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not MenuFlyoutItem { Tag: AttachmentVM a }) return;
        if (await ConfirmAsync($"添付ファイル「{a.FileName}」を削除します(アプリに保存したコピーが削除されます。元のファイルは削除されません)。"))
            await Safe(() => VM.RemoveAttachmentAsync(a));
    }

    private async Task PreviewImageAsync(AttachmentVM a)
    {
        if (!File.Exists(a.FullPath)) { await ShowMessageAsync("ファイルが見つかりません。"); return; }

        var image = new Image
        {
            Stretch = Stretch.Uniform, MaxWidth = 760, MaxHeight = 520,
            Source = AttachmentThumbnails.Create(a.FullPath, 1600),
        };
        var dialog = new ContentDialog
        {
            RequestedTheme = UiColors.Theme,
            Title = a.FileName,
            Content = new ScrollViewer { Content = image, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto },
            PrimaryButtonText = "既定のアプリで開く",
            CloseButtonText = "閉じる",
            XamlRoot = Root.XamlRoot,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary) await OpenAttachmentAsync(a);
    }

    /// <summary>既定のアプリで開く。実行形式は警告してから開く。</summary>
    private async Task OpenAttachmentAsync(AttachmentVM a)
    {
        if (!File.Exists(a.FullPath)) { await ShowMessageAsync("ファイルが見つかりません。"); return; }
        if (a.IsExecutable &&
            !await ConfirmAsync($"「{a.FileName}」は実行される可能性のある形式のファイルです。信頼できるファイルの場合のみ開いてください。", "開く"))
            return;

        try { Process.Start(new ProcessStartInfo(a.FullPath) { UseShellExecute = true }); }
        catch (Exception ex)
        {
            AppLog.Error("OpenAttachment", ex);
            await ShowMessageAsync($"ファイルを開けませんでした: {ex.Message}");
        }
    }
}
