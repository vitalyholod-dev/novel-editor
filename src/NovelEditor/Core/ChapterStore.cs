namespace NovelEditor.Core;

/// <summary>Хранилище глав книги: загрузка, сохранение, создание, вставка и удаление.</summary>
public interface IChapterStore
{
    IReadOnlyList<Chapter> Load();
    void Save(Chapter chapter);

    /// <summary>Создаёт главу в конце книги.</summary>
    Chapter CreateChapter(int number);

    /// <summary>
    /// Вставляет пустую главу с указанным номером, сдвигая нумерацию всех последующих глав
    /// (в том числе имена файлов).
    /// </summary>
    Chapter InsertChapter(int number);

    /// <summary>Удаляет главу и сдвигает нумерацию последующих глав (имена файлов тоже меняются).</summary>
    void DeleteChapter(Chapter chapter);

    string Describe();
}

public abstract class ChapterStoreBase : IChapterStore
{
    protected readonly string Folder;
    protected readonly SettingsService Settings;
    protected readonly BookSettings Book;
    protected readonly ChapterTemplate Template;

    protected ChapterStoreBase(string folder, SettingsService settings, BookSettings book)
    {
        Folder = folder;
        Settings = settings;
        Book = book;
        Template = new ChapterTemplate(book.ChapterTitleTemplate);
    }

    public abstract IReadOnlyList<Chapter> Load();
    public abstract void Save(Chapter chapter);
    public abstract Chapter CreateChapter(int number);
    public abstract Chapter InsertChapter(int number);
    public abstract void DeleteChapter(Chapter chapter);
    public abstract string Describe();

    private readonly List<string> _skipped = new();

    /// <summary>Файлы, которые хранилище не стало считать главами (о них сообщает проверка папки).</summary>
    public IReadOnlyList<string> SkippedFiles => _skipped;

    protected void NoteSkipped(string file) => _skipped.Add(file);

    protected string Backups => Settings.BackupsDirectory(Folder);
    protected string Trash => Settings.TrashDirectory(Folder);

    /// <summary>
    /// Название главы. Шаблон и «брать название из первой строки» работают только здесь,
    /// то есть нужны для экспорта в FB2 и для списка глав, но не влияют на файлы книги.
    /// </summary>
    public string TitleOf(Chapter chapter) => chapter.ResolveTitle(Template, Book.TitleFromFirstLine);

    /// <summary>Заголовок-разделитель главы в файле книги (markdown, один файл).</summary>
    protected static string SeparatorOf(int number) => ChapterFiles.ChapterBase(number);

    protected static int NextNumber(IEnumerable<Chapter> chapters)
    {
        int max = 0;
        foreach (var chapter in chapters) max = Math.Max(max, chapter.Number);
        return max + 1;
    }

    protected static void SortChapters(List<Chapter> chapters)
    {
        chapters.Sort((a, b) =>
        {
            int byNumber = a.Number.CompareTo(b.Number);
            return byNumber != 0 ? byNumber : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
        });
    }
}

public static class ChapterStoreFactory
{
    public static IChapterStore Create(string folder, SettingsService settings, BookSettings book)
    {
        return book.TextFormat switch
        {
            TextFormatKind.PlainText => new PlainTextChapterStore(folder, settings, book),
            TextFormatKind.Markdown when book.MarkdownLayout == MarkdownLayoutKind.SingleFile
                => new MarkdownSingleFileChapterStore(folder, settings, book),
            TextFormatKind.Markdown => new MarkdownMultiFileChapterStore(folder, settings, book),
            _ => new PlainTextChapterStore(folder, settings, book)
        };
    }
}
