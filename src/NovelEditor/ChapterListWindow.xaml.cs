using System.Windows;
using System.Windows.Input;
using NovelEditor.Core;

namespace NovelEditor;

public partial class ChapterListWindow : Window
{
    private readonly MainWindow _owner;

    public sealed record ChapterRow(int Index, string Display);

    public ChapterListWindow(MainWindow owner)
    {
        InitializeComponent();
        _owner = owner;
        Refresh();
    }

    private void Refresh()
    {
        var template = _owner.ChapterTitles;
        var book = _owner.Book;
        var rows = new List<ChapterRow>();

        int index = 0;
        int totalWords = 0;

        foreach (var chapter in _owner.Chapters)
        {
            int words = chapter.WordCount;
            totalWords += words;

            rows.Add(new ChapterRow(
                index,
                $"{chapter.Number,3}  {chapter.ResolveTitle(template, book.TitleFromFirstLine)}  ·  {words} {ChapterTextTools.FormatWords(words)}"));

            index++;
        }

        ChapterList.ItemsSource = rows;
        SummaryText.Text = $"Глав: {_owner.Chapters.Count} · слов в книге: {totalWords} · двойной клик — перейти к главе";

        if (_owner.CurrentIndex >= 0 && _owner.CurrentIndex < rows.Count)
        {
            ChapterList.SelectedIndex = _owner.CurrentIndex;
            ChapterList.ScrollIntoView(ChapterList.SelectedItem);
        }
    }

    private ChapterRow? Selected() => ChapterList.SelectedItem as ChapterRow;

    private void OnGo(object sender, RoutedEventArgs e)
    {
        var row = Selected();
        if (row is null) return;

        _owner.GoToChapter(row.Index);
        Close();
    }

    private void OnDelete(object sender, RoutedEventArgs e)
    {
        var row = Selected();
        if (row is null) return;

        _owner.DeleteChapterAt(row.Index);
        Refresh();
    }

    private void OnDoubleClick(object sender, MouseButtonEventArgs e) => OnGo(sender, e);

    private void OnClose(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
