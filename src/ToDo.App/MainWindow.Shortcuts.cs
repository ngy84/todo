using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using ToDo.Core;
using Windows.System;
using Windows.UI.Core;

namespace ToDo.App;

/// <summary>
/// キーボードショートカット(仕様 5 章・D-022)。割り当ては設定でユーザーが変更できる(<see cref="ShortcutRules"/>)。
/// 既定: Ctrl+N 新規タスク / Ctrl+F 検索 / Ctrl+V 添付の貼り付け / Delete 削除 / Space 完了切替 / Esc 検索語の消去。
/// </summary>
public sealed partial class MainWindow
{
    private Dictionary<ShortcutCommand, KeyChord> _shortcuts = ShortcutRules.Defaults();

    /// <summary>現在の割り当て(設定画面が編集の起点にする)。</summary>
    internal IReadOnlyDictionary<ShortcutCommand, KeyChord> Shortcuts => _shortcuts;

    // どこでも有効なコマンド。KeyboardAccelerator を使うと「Ctrl+V」などのツールヒントがマウス付近に出るため、
    // ルートの KeyDown(処理済みのキーも受け取る)で扱う。戻り値は「処理した(既定の動作を止める)か」。
    private readonly Dictionary<ShortcutCommand, Func<bool>> _globalShortcutActions = new();

    private void RegisterShortcuts()
    {
        _globalShortcutActions[ShortcutCommand.NewTask] = () =>
        {
            _ = NewTaskShortcutAsync();
            return true;
        };
        _globalShortcutActions[ShortcutCommand.Search] = () =>
        {
            SearchBox.Focus(FocusState.Keyboard);
            SearchBox.SelectAll();
            return true;
        };
        Root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(Root_ShortcutKeyDown), true);

        // 一覧のキー(Enter・削除・完了切替)。ListView / ListViewItem は Enter を先に処理済みにするため、XAML の KeyDown 属性では届かない。
        // 処理済みのキーも受け取る形で登録する(画面操作テストで、Enter で詳細が開かないことが分かった)
        TaskList.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(TaskList_KeyDown), true);
        // 複数選択中の Space / Delete / Esc は、一覧が先に処理して選択を 1 件に戻してしまう前に(トンネルで)受ける
        TaskList.PreviewKeyDown += TaskList_PreviewKeyDown;

        // 検索欄: 検索語の消去(既定 Esc)
        SearchBox.KeyDown += (_, e) =>
        {
            if (SearchBox.Text.Length == 0 || ChordOf(e.Key) != _shortcuts[ShortcutCommand.ClearSearch]) return;
            SearchBox.Text = "";
            e.Handled = true;
        };
    }

    private async Task NewTaskShortcutAsync()
    {
        if (!VM.CanQuickAdd)
        {
            await ShowMessageAsync("タスクを追加するグループまたはセクションを選択してください。");
            return;
        }
        QuickAddBox.Focus(FocusState.Keyboard);
    }

    /// <summary>押されたキーと、そのときの Ctrl / Shift / Alt の状態から、キーの組み合わせを作る。</summary>
    private static KeyChord ChordOf(VirtualKey key)
    {
        static bool Down(VirtualKey k) =>
            InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(CoreVirtualKeyStates.Down);
        return new KeyChord((int)key, Down(VirtualKey.Control), Down(VirtualKey.Shift), Down(VirtualKey.Menu));
    }

    private static bool ChordIs(VirtualKey key, bool ctrl) => ChordOf(key) is { Ctrl: var c, Shift: false, Alt: false } && c == ctrl;

    private void Root_ShortcutKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.Control or VirtualKey.Shift or VirtualKey.Menu or VirtualKey.LeftWindows or VirtualKey.RightWindows) return;
        if (TryGanttUndo(e)) { e.Handled = true; return; }
        var chord = ChordOf(e.Key);
        foreach (var (command, action) in _globalShortcutActions)
        {
            if (_shortcuts[command] != chord) continue;
            if (action()) e.Handled = true;
            return;
        }
    }

    /// <summary>割り当てを反映して保存する(設定画面から呼ぶ)。</summary>
    internal async Task SetShortcutsAsync(IReadOnlyDictionary<ShortcutCommand, KeyChord> map)
    {
        _shortcuts = new Dictionary<ShortcutCommand, KeyChord>(map);
        await VM.SaveShortcutsAsync(_shortcuts);
    }

    /// <summary>タスク一覧にフォーカスがあるとき: 削除(確認あり)・完了/未完了の切替。</summary>
    private async void TaskList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        // 行の中のチェックボックス・ボタン・入力欄の操作は、それぞれの標準の動作に任せる
        if (e.OriginalSource is CheckBox or Button or TextBox) return;
        if (VM.SelectedTask is not { } task) return;

        if (e.Key == VirtualKey.Enter && _detailPlacement == DetailPlacement.Hidden)
        {
            e.Handled = true;
            OpenDetail();
            return;
        }

        var chord = ChordOf(e.Key);
        if (chord == _shortcuts[ShortcutCommand.DeleteTask])
        {
            e.Handled = true;
            await DeleteTaskWithConfirmAsync(task);
        }
        else if (chord == _shortcuts[ShortcutCommand.ToggleDone])
        {
            e.Handled = true;
            var hadSuccessor = false;
            var ok = await Safe(async () => hadSuccessor = await VM.SetDoneAsync(task, !task.IsDone));
            if (ok && hadSuccessor)
                await ShowMessageAsync("このタスクの次回分は既に作成されています。次回タスクは自動では削除されないため、重複する場合は手動で削除してください。");
        }
    }
}