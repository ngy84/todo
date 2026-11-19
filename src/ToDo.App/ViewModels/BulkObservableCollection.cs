using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;

namespace ToDo.App.ViewModels;

/// <summary>
/// まとめて入れ替えられる ObservableCollection。
/// 1 件ずつ追加すると件数分の変更通知が飛び一覧の更新が遅くなるため、入れ替えは通知を 1 回(Reset)にまとめる(10,000 件対策)。
/// </summary>
public class BulkObservableCollection<T> : ObservableCollection<T>
{
    public void ReplaceAll(IEnumerable<T> items)
    {
        CheckReentrancy();
        Items.Clear();
        foreach (var item in items) Items.Add(item);

        OnPropertyChanged(new PropertyChangedEventArgs(nameof(Count)));
        OnPropertyChanged(new PropertyChangedEventArgs("Item[]"));
        OnCollectionChanged(new NotifyCollectionChangedEventArgs(NotifyCollectionChangedAction.Reset));
    }
}
