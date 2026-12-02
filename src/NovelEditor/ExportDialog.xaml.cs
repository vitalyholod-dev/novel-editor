using System.Windows;
using NovelEditor.Core;

namespace NovelEditor;

public partial class ExportDialog : Window
{
    private readonly string _workingFolder;

    public Fb2ExportOptions? Result { get; private set; }

    public ExportDialog(BookSettings book, IReadOnlyList<Chapter> chapters, string workingFolder)
    {
        InitializeComponent();

        _workingFolder = workingFolder;

        AuthorBox.Text = book.ExportAuthor;
        TitleBox.Text = string.IsNullOrWhiteSpace(book.ExportTitle) ? SuggestedTitle(chapters) : book.ExportTitle;
        AnnotationBox.Text = book.ExportAnnotation;

        var options = Fb2Genres.All.Select(g => new SettingsWindow.GenreOption(g.Code, g.Label)).ToList();
        GenreCombo.ItemsSource = options;
        GenreCombo.SelectedItem = options.FirstOrDefault(o => string.Equals(o.Code, book.ExportGenre, StringComparison.OrdinalIgnoreCase))
                                  ?? options.FirstOrDefault();

        int words = chapters.Sum(c => c.WordCount);
        SummaryText.Text = $"Глав: {chapters.Count} · слов: {words}";

        PathBox.Text = System.IO.Path.Combine(_workingFolder, Fb2Exporter.SuggestedFileName(TitleBox.Text));
        PathHint.Text = "FB2 (FictionBook 2.0): заголовок главы, абзацы, **жирный** и *курсив* сохраняются как strong/emphasis.";
    }

    private static string SuggestedTitle(IReadOnlyList<Chapter> chapters)
    {
        var first = chapters.FirstOrDefault();
        if (first is null) return "book";

        // название предлагаем по первой непустой строке текста первой главы
        var line = Chapter.FirstNonEmptyLine(first.Body).Trim();

        int level = MarkdownInline.HeadingLevel(line);
        if (level > 0) line = MarkdownInline.HeadingText(line, level).Trim();

        return string.IsNullOrWhiteSpace(line) ? "book" : line;
    }

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Сохранить FB2",
            Filter = "FictionBook (*.fb2)|*.fb2|Все файлы (*.*)|*.*",
            DefaultExt = "fb2",
            AddExtension = true,
            FileName = Fb2Exporter.SuggestedFileName(TitleBox.Text)
        };

        if (!string.IsNullOrWhiteSpace(_workingFolder) && System.IO.Directory.Exists(_workingFolder))
        {
            dialog.InitialDirectory = _workingFolder;
        }

        if (dialog.ShowDialog(this) != true) return;

        PathBox.Text = dialog.FileName;
        ValidationText.Text = string.Empty;
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var path = PathBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(path))
        {
            ValidationText.Text = "Укажите, куда сохранять файл.";
            return;
        }

        if (!path.EndsWith(".fb2", StringComparison.OrdinalIgnoreCase)) path += ".fb2";

        Result = new Fb2ExportOptions
        {
            Author = AuthorBox.Text.Trim(),
            Title = TitleBox.Text.Trim(),
            Genre = GenreCombo.SelectedItem is SettingsWindow.GenreOption option ? option.Code : "roman",
            Annotation = AnnotationBox.Text,
            OutputPath = path
        };

        DialogResult = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
