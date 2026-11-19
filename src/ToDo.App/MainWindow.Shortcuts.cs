using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace ToDo.App;

/// <summary>キーボードショートカット(仕様 5 章): Ctrl+N 新規タスク / Ctrl+F 検索 / Del 削除 / Space 完了切替。</summary>
public sealed partial class MainWindow
{
    private void RegisterShortcuts()
    {
        AddShortcut(VirtualKey.N, async () =>
        {
            if (!VM.CanQuickAdd)
            {
                await ShowMessageAsync("タスクを追加するセクションを選択してください。");
                return;
            }
            QuickAddBox.Focus(FocusState.Keyboard);
        });

        AddShortcut(VirtualKey.F, () =>
        {
            SearchBox.Focus(FocusState.Keyboard);
            SearchBox.SelectAll();
            return Task.CompletedTask;
        });

        // 検索欄で Esc を押すと検索語を消す
        SearchBox.KeyDown += (_, e) =>
        {
            if (e.Key != VirtualKey.Escape || SearchBox.Text.Length == 0) return;
            SearchBox.Text = "";
            e.Handled = true;
        };
    }

    // Ctrl+キーのショートカット。KeyboardAccelerator を使うと「Ctrl+V」などのツールヒントがマウス付近に出るため、
    // ルートの KeyDown(処理済みのキーも受け取る)で扱う。戻り値は「処理した(既定の動作を止める)か」。
    private readonly Dictionary<VirtualKey, Func<bool>> _ctrlShortcuts = new();

    private void AddShortcut(VirtualKey key, Func<Task> action) =>
        AddCtrlShortcut(key, () => { _ = action(); return true; });

    private void AddCtrlShortcut(VirtualKey key, Func<bool> handler)
    {
        if (_ctrlShortcuts.Count == 0)
            Root.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(Root_ShortcutKeyDown), true);
        _ctrlShortcuts[key] = handler;
    }

    private void Root_ShortcutKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!_ctrlShortcuts.TryGetValue(e.Key, out var handler)) return;
        var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        var alt = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
        if (!ctrl || alt) return;
        if (handler()) e.Handled = true;
    }

    /// <summary>タスク一覧にフォーカスがあるとき: Delete で削除(確認あり)、Space で完了/未完了の切替。</summary>
    private async void TaskList_KeyDown(object sender, KeyRoutedEventArgs e)
    {
        // 行の中のチェックボックス・ボタン・入力欄の操作は、それぞれの標準の動作に任せる
        if (e.OriginalSource is CheckBox or Button or TextBox) return;
        if (VM.SelectedTask is not { } task) return;

        if (e.Key == VirtualKey.Delete)
        {
            e.Handled = true;
            await DeleteTaskWithConfirmAsync(task);
        }
        else if (e.Key == VirtualKey.Space)
        {
            e.Handled = true;
            var hadSuccessor = false;
            var ok = await Safe(async () => hadSuccessor = await VM.SetDoneAsync(task, !task.IsDone));
            if (ok && hadSuccessor)
                await ShowMessageAsync("このタスクの次回分は既に作成されています。次回タスクは自動では削除されないため、重複する場合は手動で削除してください。");
        }
    }
}
