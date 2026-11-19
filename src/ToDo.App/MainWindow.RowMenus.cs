using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using ToDo.App.ViewModels;

namespace ToDo.App;

/// <summary>
/// 行のコンテキストメニュー(D-023)。タスク・グループ/セクション・タグの行は、右クリック・Shift+F10・メニューキーに加えて、
/// ポインターを乗せると右端に出る「…」からも同じメニューを開ける(左クリックだけで操作できるように)。
/// メニューの定義はここ 1 か所にまとめ、右クリックと「…」で共有する。
/// 「…」は、ポインターが行の上にあるとき・キーボードでフォーカスしたときに表示する(選択中でも、ポインターが外れれば隠れる)。
/// </summary>
public sealed partial class MainWindow
{
    // ───────── メニューの定義 ─────────

    private static MenuFlyoutItem MenuItem(string text, object tag, RoutedEventHandler click)
    {
        var item = new MenuFlyoutItem { Text = text, Tag = tag };
        item.Click += click;
        return item;
    }

    private MenuFlyout? BuildRowMenu(object? item) => item switch
    {
        TaskVM t => BuildTaskMenu(t),
        NavNode n => BuildNodeMenu(n),
        TagVM g => BuildTagMenu(g),
        _ => null,
    };

    private MenuFlyout BuildTaskMenu(TaskVM t)
    {
        // 複数選択中の行では、選択全体への操作を出す(「選択した N 件を…」)
        if (VM.IsBulk && VM.IsInSelection(t)) return BuildBulkMenu();
        var menu = new MenuFlyout();
        menu.Items.Add(MenuItem(t.IsFlagged ? "フラグを外す" : "フラグを付ける", t, TaskFlagMenu_Click));
        menu.Items.Add(MenuItem(t.IsToday ? "今日のタスクから外す" : "今日のタスクにする", t, TaskTodayMenu_Click));
        menu.Items.Add(MenuItem("別のセクションへ移動…", t, MoveTask_Click));
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem("削除", t, DeleteTask_Click));
        return menu;
    }

    private MenuFlyout BuildNodeMenu(NavNode n)
    {
        var menu = new MenuFlyout();
        if (n.IsInbox)
        {
            // 未分類は削除・名前の変更・並べ替え・セクションの追加ができない(D-025)
            menu.Items.Add(new MenuFlyoutItem { Text = "未分類(システムのグループ。削除・名前の変更はできません)", IsEnabled = false });
            menu.Items.Add(new MenuFlyoutSeparator());
            AddExportMenuItems(menu, n);
            return menu;
        }
        if (n.IsGroup) menu.Items.Add(MenuItem("セクションを追加", n, AddSection_Click));
        menu.Items.Add(MenuItem("名前を変更", n, RenameNode_Click));
        if (n.IsGroup) menu.Items.Add(MenuItem("色を変更…", n, GroupColor_Click));
        menu.Items.Add(MenuItem("上へ", n, MoveNodeUp_Click));
        menu.Items.Add(MenuItem("下へ", n, MoveNodeDown_Click));
        menu.Items.Add(new MenuFlyoutSeparator());
        AddExportMenuItems(menu, n);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(MenuItem("削除", n, DeleteNode_Click));
        return menu;
    }

    private MenuFlyout BuildTagMenu(TagVM g)
    {
        var menu = new MenuFlyout();
        menu.Items.Add(MenuItem("名前を変更", g, RenameTag_Click));
        menu.Items.Add(MenuItem("削除", g, DeleteTag_Click));
        return menu;
    }

    private async void TaskFlagMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: TaskVM t }) await Safe(() => VM.ToggleFlagAsync(t));
    }

    private async void TaskTodayMenu_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuFlyoutItem { Tag: TaskVM t }) await Safe(() => VM.ToggleTodayAsync(t));
    }

    // ───────── 開く(右クリック / Shift+F10 / 「…」) ─────────

    /// <summary>行の中身(Grid)の上での右クリック。</summary>
    private void Row_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (BuildRowMenu((sender as FrameworkElement)?.DataContext) is not { } menu) return;
        args.Handled = true;
        if (args.TryGetPosition(sender, out var position))
            menu.ShowAt(sender, new FlyoutShowOptions { Position = position });
        else
            menu.ShowAt((FrameworkElement)sender);
    }

    /// <summary>行の中身の外(行の余白)での右クリックと、キーボード(Shift+F10・メニューキー)。</summary>
    private void List_ContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (args.Handled) return;
        if (args.TryGetPosition(sender, out var position))
        {
            // 右クリック: ポインターの下の行(ホバー中の行)
            if (_hoverRow is not { } row || BuildRowMenu(ItemOf(row)) is not { } pointerMenu) return;
            args.Handled = true;
            pointerMenu.ShowAt(sender, new FlyoutShowOptions { Position = position });
            return;
        }

        // キーボード: フォーカス中の行(ContextRequested は行のコンテナから上へ伝わり、行の中身には届かない)
        if (FocusManager.GetFocusedElement(Root.XamlRoot) is not ListViewItem focused) return;
        if (BuildRowMenu(focused is TreeViewItem ? (sender as TreeView)?.SelectedItem : ItemOf(focused)) is not { } menu) return;
        args.Handled = true;
        menu.ShowAt(focused);
    }

    /// <summary>行のコンテナ(ListViewItem / TreeViewItem)のデータ。</summary>
    private static object? ItemOf(ListViewItem row) => row is TreeViewItem ? row.DataContext : row.Content;

    private void RowMore_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || BuildRowMenu(button.DataContext) is not { } menu) return;
        _moreWithOpenMenu = button;
        SetMoreOpacity(button, 1);
        menu.Closed += (_, _) =>
        {
            if (ReferenceEquals(_moreWithOpenMenu, button)) _moreWithOpenMenu = null;
            // 閉じるとフォーカスが「…」に戻り、その通知が Closed より後に届くことがある。それが済んでから表示を決める
            // (まだ行の上にポインターがあれば表示、なければ隠す)
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                SetMoreOpacity(button, ReferenceEquals(RowOf(button), _hoverRow) ? 1 : 0));
        };
        menu.ShowAt(button);
    }

    // ───────── 「…」の表示(ホバー・キーボードフォーカス) ─────────

    private const string MoreButtonName = "MoreButton";

    /// <summary>メニューを開いている「…」。開いている間は、フォーカスやポインターが外れても隠さない(メニューを開くとボタンはフォーカスを失う)。</summary>
    private Button? _moreWithOpenMenu;

    /// <summary>ポインターの下にある行のコンテナ。</summary>
    private ListViewItem? _hoverRow;

    /// <summary>要素から上へたどって、最も近い行のコンテナを返す(TreeViewItem は ListViewItem の派生。入れ子の行は最も内側を返す)。</summary>
    private static ListViewItem? RowOf(DependencyObject? element)
    {
        for (var d = element; d != null; d = VisualTreeHelper.GetParent(d))
            if (d is ListViewItem row) return row;
        return null;
    }

    /// <summary>行の中の「…」ボタンを探す(入れ子の行がある場合は、その行自身のものが先に見つかる)。</summary>
    private static Button? FindMoreButton(DependencyObject? root)
    {
        if (root == null) return null;
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is Button { Name: MoreButtonName } button) return button;
            if (FindMoreButton(child) is { } found) return found;
        }
        return null;
    }

    /// <summary>
    /// ポインターの下の行を追う。「…」の表示は、行の中身(Grid)ではなく行のコンテナ全体(余白を含む)の上にあるかで決める。
    /// 行の中の子要素の間の移動では行は変わらないので、ちらつかない。
    /// </summary>
    private void List_PointerMoved(object sender, PointerRoutedEventArgs e) =>
        SetHoverRow(RowOf(e.OriginalSource as DependencyObject));

    private void List_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        // 一覧の中の子要素から子要素へ移っただけ(子の Exited が一覧へ伝わってくる)なら何もしない。
        // ただし、窓の外へ出たときの退出イベントは、最後に内側にいたときの座標を報告するため、イベントの座標だけでは判定できない。
        // 実際のカーソル位置でも確かめる(画面操作テストで、窓の外へ出ても「…」が残ることが分かった)
        if (sender is FrameworkElement list && IsPointerInside(e, list) && !CursorIsOutside(list)) return;
        SetHoverRow(null);
    }

    private void SetHoverRow(ListViewItem? row)
    {
        if (ReferenceEquals(row, _hoverRow)) return;
        if (_hoverRow != null && FindMoreButton(_hoverRow) is { } old
            && !ReferenceEquals(old, _moreWithOpenMenu) && old.FocusState != FocusState.Keyboard)
            SetMoreOpacity(old, 0);
        _hoverRow = row;
        if (row != null && FindMoreButton(row) is { } button) SetMoreOpacity(button, 1);
    }

    /// <summary>実際のマウスカーソルが、要素の外(または窓の外)にあるか。</summary>
    private bool CursorIsOutside(FrameworkElement element)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        if (!ToDo.App.Native.CursorPosition.TryGetClientDip(hwnd, Root.XamlRoot.RasterizationScale, out var x, out var y)) return false;
        var bounds = element.TransformToVisual(Root).TransformBounds(new Windows.Foundation.Rect(0, 0, element.ActualWidth, element.ActualHeight));
        return x < bounds.X || x >= bounds.X + bounds.Width || y < bounds.Y || y >= bounds.Y + bounds.Height;
    }

    private static bool IsPointerInside(PointerRoutedEventArgs e, FrameworkElement element)
    {
        var p = e.GetCurrentPoint(element).Position;
        return p.X >= 0 && p.Y >= 0 && p.X < element.ActualWidth && p.Y < element.ActualHeight;
    }

    private void More_GotFocus(object sender, RoutedEventArgs e)
    {
        // キーボードで移ったときだけ表示する。メニューを閉じたときのフォーカスの戻り(Programmatic)や、クリック(Pointer)では出さない
        if (sender is Button { FocusState: FocusState.Keyboard } button) SetMoreOpacity(button, 1);
    }

    private void More_LostFocus(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || ReferenceEquals(button, _moreWithOpenMenu)) return;   // メニューを開くとフォーカスが移る
        if (ReferenceEquals(RowOf(button), _hoverRow)) return;                                    // まだ行の上にポインターがある
        SetMoreOpacity(button, 0);
    }

    /// <summary>
    /// 「…」の表示・非表示。「…」は、項目の右端に重ねて表示する(専用の領域は取らず、項目は幅いっぱいに使う)。
    /// 重ねた領域(背後の文字をフェードさせる背景 + ボタン)は、ボタンの親の Grid なので、その不透明度で出し入れする。
    /// </summary>
    private static void SetMoreOpacity(Button button, double value)
    {
        if (button.Parent is UIElement overlay) overlay.Opacity = value;
        else button.Opacity = value;
    }
}
