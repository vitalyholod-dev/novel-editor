using System.Windows;
using NovelEditor.Core;

namespace NovelEditor;

public enum InsertPosition
{
    Cancel,
    BeforeCurrent,
    AfterCurrent
}

/// <summary>Диалог вставки пустой главы: перед текущей, после текущей или отмена.</summary>
public partial class InsertChapterDialog : Window
{
    public InsertPosition Position { get; private set; } = InsertPosition.Cancel;

    internal string TitleForTest => TitleText.Text;
    internal string HintForTest => HintTextBlock.Text;

    public InsertChapterDialog(Chapter current, int totalChapters)
    {
        InitializeComponent();

        TitleText.Text = Loc.T("Insert.Heading", current.Number, totalChapters);
        HintTextBlock.Text = Loc.T("Insert.Hint");
    }

    private void OnBefore(object sender, RoutedEventArgs e)
    {
        Position = InsertPosition.BeforeCurrent;
        DialogResult = true;
    }

    private void OnAfter(object sender, RoutedEventArgs e)
    {
        Position = InsertPosition.AfterCurrent;
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        Position = InsertPosition.Cancel;
        Close();
    }
}
