using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using ToDo.App.ViewModels;

namespace ToDo.App;

/// <summary>かんばんのカード 1 枚(タイトル・フラグ・タグ・期限・サブタスク進捗)。</summary>
public sealed partial class KanbanCard : UserControl
{
    public KanbanCard(TaskVM task)
    {
        Task = task;
        InitializeComponent();
    }

    public TaskVM Task { get; }

    public event Action<TaskVM>? FlagClicked;

    private void FlagButton_Click(object sender, RoutedEventArgs e) => FlagClicked?.Invoke(Task);

    /// <summary>選択中のカードを枠線で強調する。</summary>
    public void SetSelected(bool selected)
    {
        Frame.BorderThickness = new Thickness(selected ? 2 : 1);
        Frame.BorderBrush = selected
            ? UiColors.ThemeBrush("AccentFillColorDefaultBrush", new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.DodgerBlue))
            : UiColors.ThemeBrush("CardStrokeColorDefaultBrush", new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.Gray));
    }
}
