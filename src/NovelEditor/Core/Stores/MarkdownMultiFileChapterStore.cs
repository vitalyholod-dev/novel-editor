namespace NovelEditor.Core;

/// <summary>Markdown: каждая глава — отдельный файл ch001.md.</summary>
public sealed class MarkdownMultiFileChapterStore : FilePerChapterStore
{
    public MarkdownMultiFileChapterStore(string folder, SettingsService settings, BookSettings book)
        : base(folder, settings, book)
    {
    }

    protected override string Extension => ".md";

    /// <summary>В файле главы лежит только её текст: шаблон названия используется при экспорте.</summary>
    protected override string ComposeFile(Chapter chapter) =>
        MarkdownChapterFile.Compose(null, chapter.Body);

    protected override Chapter ReadChapterFile(int number, string path)
    {
        var raw = ReadText(path);
        MarkdownChapterFile.Split(raw, Template, out var separator, out var body);

        return new Chapter(number, body, path, separator)
        {
            NewlineStyle = TextNewline.Detect(raw)
        };
    }

    public override string Describe() =>
        Loc.T("Store.DescribeMarkdownMulti", ChapterFiles.ChapterFileName(1, Extension));
}
