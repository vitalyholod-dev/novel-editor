namespace NovelEditor.Core;

/// <summary>
/// Markdown: вся книга в одном файле book.md, главы разделены строкой «# ch001».
/// Разделитель не зависит от шаблона названия главы.
/// </summary>
public sealed class MarkdownSingleFileChapterStore : ChapterStoreBase
{
    private string _filePath = Path.Combine(".", ChapterFiles.BookFileName);
    private string _newlineStyle = TextNewline.Lf;
    private readonly List<Chapter> _cache = new();

    public MarkdownSingleFileChapterStore(string folder, SettingsService settings, BookSettings book)
        : base(folder, settings, book)
    {
        _filePath = Path.Combine(folder, ChapterFiles.BookFileName);
    }

    public override IReadOnlyList<Chapter> Load()
    {
        _filePath = Path.Combine(Folder, ChapterFiles.BookFileName);
        _cache.Clear();

        if (!File.Exists(_filePath))
        {
            _newlineStyle = TextNewline.Lf;
            return _cache;
        }

        var raw = ReadFile(_filePath);
        _newlineStyle = TextNewline.Detect(raw);

        var lines = TextNewline.Normalize(raw).Split('\n');
        string? separator = null;
        var body = new List<string>();
        bool started = false;
        int assigned = 0;

        void Flush()
        {
            if (!started) return;

            int number = assigned + 1;
            if (separator is not null && ChapterFiles.TryChapterNumber(separator, Template, out var parsed))
            {
                number = Math.Max(parsed, assigned + 1);
            }

            assigned = number;
            _cache.Add(new Chapter(number, TextNewline.StripTerminator(string.Join("\n", body)), MakeKey(number), separator));
        }

        foreach (var line in lines)
        {
            if (MarkdownInline.HeadingLevel(line) == 1 &&
                ChapterFiles.IsSeparatorHeading(MarkdownInline.HeadingText(line, 1), Template))
            {
                Flush();
                separator = MarkdownInline.HeadingText(line, 1);
                body.Clear();
                started = true;
                continue;
            }

            if (!started && string.IsNullOrWhiteSpace(line) && separator is null) continue;

            started = true;
            body.Add(line);
        }

        Flush();
        return _cache;
    }

    public override void Save(Chapter chapter)
    {
        var index = _cache.FindIndex(c => c.Key == chapter.Key);
        if (index < 0) index = _cache.FindIndex(c => c.Number == chapter.Number);

        if (index >= 0) _cache[index] = chapter;
        else
        {
            _cache.Add(chapter);
            SortChapters(_cache);
        }

        WriteBook();
    }

    public override Chapter CreateChapter(int number)
    {
        if (_cache.Count == 0) Load();

        if (_cache.Any(c => c.Number == number))
            throw new IOException(Loc.T("Store.ChapterAlreadyThere", number, ChapterFiles.BookFileName));

        return AddChapter(number);
    }

    public override Chapter InsertChapter(int number)
    {
        if (_cache.Count == 0) Load();

        foreach (var chapter in _cache.Where(c => c.Number >= number).OrderByDescending(c => c.Number).ToList())
        {
            chapter.Number += 1;
            chapter.Key = MakeKey(chapter.Number);
        }

        return AddChapter(number);
    }

    public override void DeleteChapter(Chapter chapter)
    {
        if (_cache.Count == 0) Load();

        _cache.RemoveAll(c => c.Key == chapter.Key || c.Number == chapter.Number);

        int removed = chapter.Number;
        foreach (var other in _cache.Where(c => c.Number > removed).OrderBy(c => c.Number).ToList())
        {
            other.Number -= 1;
            other.Key = MakeKey(other.Number);
        }

        WriteBook();
    }

    public override string Describe() => Loc.T("Store.DescribeMarkdownSingle", ChapterFiles.BookFileName);

    private Chapter AddChapter(int number)
    {
        // В режиме одного файла разделитель обязателен, иначе главы склеятся.
        var chapter = new Chapter(number, string.Empty, MakeKey(number), SeparatorOf(number));

        _cache.Add(chapter);
        SortChapters(_cache);
        WriteBook();
        return chapter;
    }

    private string MakeKey(int number) => _filePath + "#" + ChapterFiles.ChapterBase(number);

    private void WriteBook()
    {
        SortChapters(_cache);

        var builder = new System.Text.StringBuilder();

        foreach (var chapter in _cache)
        {
            builder.Append(MarkdownChapterFile.Compose(SeparatorOf(chapter.Number), chapter.Body));

            if (builder.Length > 0 && builder[builder.Length - 1] != '\n') builder.Append('\n');
            builder.Append('\n');
        }

        var content = TextNewline.Apply(builder.ToString().TrimEnd('\n') + "\n", _newlineStyle);
        AtomicFile.Write(_filePath, content, Backups);
    }

    private static string ReadFile(string path)
    {
        using var reader = new StreamReader(
            path,
            new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            detectEncodingFromByteOrderMarks: true);

        return reader.ReadToEnd();
    }
}
