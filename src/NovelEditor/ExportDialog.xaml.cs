using System.Globalization;
using System.Windows;
using NovelEditor.Core;

namespace NovelEditor;

public partial class ExportDialog : Window
{
    private readonly string _workingFolder;

    /// <summary>Форматы в том же порядке, в каком они показаны в списке.</summary>
    private readonly ExportFormatKind[] _formats = { ExportFormatKind.Fb2, ExportFormatKind.Docx };

    private ExportFormatKind _format = ExportFormatKind.Fb2;
    private readonly IReadOnlyList<string> _formatItems;
    private bool _fieldsReady;

    public ExportOptions? Result { get; private set; }

    public ExportDialog(BookSettings book, IReadOnlyList<Chapter> chapters, string workingFolder)
    {
        InitializeComponent();

        _workingFolder = workingFolder;

        AuthorFirstBox.Text = book.ExportAuthorFirst;
        AuthorLastBox.Text = book.ExportAuthorLast;
        SeriesBox.Text = book.ExportSequenceName;
        SeriesNumberBox.Text = book.ExportSequenceNumber > 0
            ? book.ExportSequenceNumber.ToString(CultureInfo.InvariantCulture)
            : string.Empty;
        TitleBox.Text = string.IsNullOrWhiteSpace(book.ExportTitle) ? SuggestedTitle(chapters) : book.ExportTitle;
        AnnotationBox.Text = book.ExportAnnotation;

        var options = Fb2Genres.All.Select(g => new SettingsWindow.GenreOption(g.Code, g.Label)).ToList();
        GenreCombo.ItemsSource = options;
        GenreCombo.SelectedItem = options.FirstOrDefault(o => string.Equals(o.Code, book.ExportGenre, StringComparison.OrdinalIgnoreCase))
                                  ?? options.FirstOrDefault();

        int words = chapters.Sum(c => c.WordCount);
        SummaryText.Text = Loc.T("Export.Summary", chapters.Count, words);

        _formatItems = new[] { Loc.T("Export.FormatFb2"), Loc.T("Export.FormatDocx") };
        FormatCombo.ItemsSource = _formatItems;
        FormatCombo.SelectedIndex = 0;

        PathBox.Text = System.IO.Path.Combine(_workingFolder, Fb2Exporter.SuggestedFileName(TitleBox.Text));
        UpdateFormatHint();

        _fieldsReady = true;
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

    private void OnFormatChanged(object sender, RoutedEventArgs e)
    {
        if (!_fieldsReady) return;

        var next = FormatCombo.SelectedIndex >= 0 && FormatCombo.SelectedIndex < _formats.Length
            ? _formats[FormatCombo.SelectedIndex]
            : ExportFormatKind.Fb2;
        if (next == _format) return;

        // расширение меняем только если путь действительно заканчивается прежним расширением
        var oldExtension = "." + _format.ExtensionOf();
        var path = PathBox.Text.Trim();
        if (path.EndsWith(oldExtension, StringComparison.OrdinalIgnoreCase))
        {
            path = path.Substring(0, path.Length - oldExtension.Length) + "." + next.ExtensionOf();
        }

        PathBox.Text = path;
        _format = next;
        UpdateFormatHint();
    }

    private void UpdateFormatHint() =>
        PathHint.Text = _format == ExportFormatKind.Docx ? Loc.T("Export.FormatHintDocx") : Loc.T("Export.FormatHint");

    private string SuggestedFileName() =>
        _format == ExportFormatKind.Docx ? DocxExporter.SuggestedFileName(TitleBox.Text) : Fb2Exporter.SuggestedFileName(TitleBox.Text);

    private void OnBrowse(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Title = Loc.T("Export.SaveDialogTitle"),
            Filter = _format == ExportFormatKind.Docx ? Loc.T("Export.FileFilterDocx") : Loc.T("Export.FileFilter"),
            DefaultExt = _format.ExtensionOf(),
            AddExtension = true,
            FileName = SuggestedFileName()
        };

        if (!string.IsNullOrWhiteSpace(_workingFolder) && System.IO.Directory.Exists(_workingFolder))
        {
            dialog.InitialDirectory = _workingFolder;
        }

        if (dialog.ShowDialog(this) != true) return;

        PathBox.Text = dialog.FileName;
        ValidationText.Text = string.Empty;
    }

    /// <summary>Собирает выбранные значения; при ошибке подписывает подсказку и возвращает null.</summary>
    private ExportOptions? BuildOptions()
    {
        var path = PathBox.Text.Trim();

        if (string.IsNullOrWhiteSpace(path))
        {
            ValidationText.Text = Loc.T("Export.NeedPath");
            return null;
        }

        var numberText = SeriesNumberBox.Text.Trim();
        int number = 0;
        if (numberText.Length > 0
            && (!int.TryParse(numberText, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) || number < 0))
        {
            ValidationText.Text = Loc.T("Export.BadSeriesNumber");
            return null;
        }

        var fileExtension = "." + _format.ExtensionOf();
        if (!path.EndsWith(fileExtension, StringComparison.OrdinalIgnoreCase)) path += fileExtension;

        return new ExportOptions
        {
            Format = _format,
            AuthorFirst = AuthorFirstBox.Text.Trim(),
            AuthorLast = AuthorLastBox.Text.Trim(),
            Title = TitleBox.Text.Trim(),
            Genre = GenreCombo.SelectedItem is SettingsWindow.GenreOption option ? option.Code : "roman",
            Annotation = AnnotationBox.Text,
            SequenceName = SeriesBox.Text.Trim(),
            SequenceNumber = number,
            OutputPath = path
        };
    }

    private void OnExport(object sender, RoutedEventArgs e)
    {
        var options = BuildOptions();
        if (options is null) return;

        Result = options;
        DialogResult = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    // ---- вход для автотеста интерфейса: окно не показывают, но поля проверять надо ----

    internal string SeriesNumberBoxForTest
    {
        get => SeriesNumberBox.Text;
        set => SeriesNumberBox.Text = value;
    }

    internal IReadOnlyList<string> FormatItemsForTest => _formatItems;

    internal void SetFieldsForTest(string first, string last, string series, string number)
    {
        AuthorFirstBox.Text = first;
        AuthorLastBox.Text = last;
        SeriesBox.Text = series;
        SeriesNumberBox.Text = number;
    }

    internal ExportFormatKind FormatForTest => _format;

    internal string PathForTest => PathBox.Text;

    internal string PathHintForTest => PathHint.Text;

    internal void ChooseFormatForTest(ExportFormatKind format)
    {
        int index = Array.IndexOf(_formats, format);
        if (index >= 0) FormatCombo.SelectedIndex = index;
    }

    internal ExportOptions? BuildOptionsForTest() => BuildOptions();
}
