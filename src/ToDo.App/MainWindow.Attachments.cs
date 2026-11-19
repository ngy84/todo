using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using ToDo.App.ViewModels;
using ToDo.Core;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace ToDo.App;

/// <summary>添付ファイル(追加・貼り付け・ドラッグ&ドロップ・プレビュー・開く)。</summary>
public sealed partial class MainWindow
{
    /// <summary>テキスト入力欄以外にフォーカスがあるときの Ctrl+V を、添付の貼り付けとして扱う。</summary>
    private void RegisterPasteAccelerator()
    {
        var accelerator = new KeyboardAccelerator
        {
            Key = Windows.System.VirtualKey.V,
            Modifiers = Windows.System.VirtualKeyModifiers.Control,
        };
        accelerator.Invoked += async (_, args) =>
        {
            // 入力欄の通常の貼り付けは邪魔しない
            var focused = FocusManager.GetFocusedElement(Root.XamlRoot);
            if (focused is TextBox or PasswordBox or RichEditBox or NumberBox or AutoSuggestBox) return;
            if (VM.CurrentTask == null) return;

            var view = Clipboard.GetContent();
            if (!HasAttachableContent(view)) return;
            args.Handled = true;
            await Safe(() => AddFromDataPackageAsync(view));
        };
        Root.KeyboardAccelerators.Add(accelerator);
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
        await Safe(() => AddFromDataPackageAsync(view));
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
    private async Task AddFromDataPackageAsync(DataPackageView view)
    {
        if (view.Contains(StandardDataFormats.StorageItems))
        {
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
