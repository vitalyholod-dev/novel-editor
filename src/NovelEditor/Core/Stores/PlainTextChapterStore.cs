namespace NovelEditor.Core;

/// <summary>Plain text: каждая глава — отдельный файл ch001.txt.</summary>
public sealed class PlainTextChapterStore : FilePerChapterStore
{
    public PlainTextChapterStore(string folder, SettingsService settings, BookSettings book)
        : base(folder, settings, book)
    {
    }

    protected override string Extension => ".txt";

    protected override string ComposeFile(Chapter chapter) =>
        TextNewline.AddTerminator(TextNewline.Normalize(chapter.Body));

    protected override Chapter ReadChapterFile(int number, string path)
    {
        var raw = ReadText(path);

        return new Chapter(number, TextNewline.StripTerminator(TextNewline.Normalize(raw)), path, null)
        {
            NewlineStyle = TextNewline.Detect(raw)
        };
    }

    public override string Describe() =>
        Loc.T("Store.DescribePlainText", ChapterFiles.ChapterFileName(1, Extension));
}
