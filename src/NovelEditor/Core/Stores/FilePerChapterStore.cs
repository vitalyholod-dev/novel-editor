namespace NovelEditor.Core;

/// <summary>
/// Общая часть хранилищ «файл на главу». Имена файлов канонические: ch001.txt или ch001.md.
/// Старые имена («Глава 001.md» и подобные) распознаются при загрузке и переводятся
/// на канонические при первом сохранении.
/// </summary>
public abstract class FilePerChapterStore : ChapterStoreBase
{
    protected FilePerChapterStore(string folder, SettingsService settings, BookSettings book)
        : base(folder, settings, book)
    {
    }

    /// <summary>Расширение файлов главы: .txt или .md.</summary>
    protected abstract string Extension { get; }

    /// <summary>Содержимое файла главы (служебных строк, зависящих от шаблона названия, тут нет).</summary>
    protected abstract string ComposeFile(Chapter chapter);

    /// <summary>Читает файл главы и превращает его в главу.</summary>
    protected abstract Chapter ReadChapterFile(int number, string path);

    protected string ChapterPath(int number) => Path.Combine(Folder, ChapterFiles.ChapterFileName(number, Extension));

    protected bool TryNumber(string nameWithoutExtension, out int number) =>
        ChapterFiles.TryChapterNumber(nameWithoutExtension, Template, out number);

    public override IReadOnlyList<Chapter> Load()
    {
        var chapters = new List<Chapter>();

        if (Directory.Exists(Folder))
        {
            foreach (var file in Directory.EnumerateFiles(Folder, "*" + Extension))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                if (!TryNumber(name, out var number))
                {
                    NoteSkipped(file);
                    continue;
                }

                chapters.Add(ReadChapterFile(number, file));
            }
        }

        SortChapters(chapters);
        return chapters;
    }

    public override void Save(Chapter chapter)
    {
        UseCanonicalName(chapter);
        AtomicFile.Write(chapter.Key, TextNewline.Apply(ComposeFile(chapter), chapter.NewlineStyle), Backups);
    }

    public override Chapter CreateChapter(int number)
    {
        var path = ChapterPath(number);
        if (File.Exists(path)) throw new IOException($"Файл уже существует: {Path.GetFileName(path)}");

        AtomicFile.Write(path, TextNewline.Apply(ComposeFile(new Chapter(number, string.Empty, path, null)), TextNewline.Lf), Backups);
        return new Chapter(number, string.Empty, path, null);
    }

    public override Chapter InsertChapter(int number)
    {
        var shifting = Load()
            .Where(c => c.Number >= number)
            .OrderByDescending(c => c.Number)
            .ToList();

        foreach (var chapter in shifting)
        {
            var target = ChapterPath(chapter.Number + 1);
            if (File.Exists(target))
                throw new IOException($"Не удалось сдвинуть нумерацию: {Path.GetFileName(target)} уже существует");

            chapter.Number += 1;
            AtomicFile.Rename(chapter.Key, target);
            chapter.Key = target;
        }

        return CreateChapter(number);
    }

    public override void DeleteChapter(Chapter chapter)
    {
        AtomicFile.MoveToTrash(chapter.Key, Trash);

        int removed = chapter.Number;
        var shifting = Load()
            .Where(c => c.Number > removed)
            .OrderBy(c => c.Number)
            .ToList();

        foreach (var other in shifting)
        {
            var target = ChapterPath(other.Number - 1);
            if (File.Exists(target)) continue;

            other.Number -= 1;
            AtomicFile.Rename(other.Key, target);
            other.Key = target;
        }
    }

    /// <summary>Переводит старый файл главы на каноническое имя, содержимое сохраняется.</summary>
    protected void UseCanonicalName(Chapter chapter)
    {
        var canonical = ChapterPath(chapter.Number);
        if (string.Equals(Path.GetFullPath(chapter.Key), Path.GetFullPath(canonical), StringComparison.OrdinalIgnoreCase))
        {
            chapter.Key = canonical;
            return;
        }

        if (!File.Exists(chapter.Key))
        {
            chapter.Key = canonical;
            return;
        }

        if (File.Exists(canonical))
        {
            // Канонический файл уже есть: старый экземпляр убираем в корзину, дублирующихся глав не будет.
            AtomicFile.MoveToTrash(chapter.Key, Trash);
            chapter.Key = canonical;
            return;
        }

        AtomicFile.Rename(chapter.Key, canonical);
        chapter.Key = canonical;
    }

    protected static string ReadText(string path)
    {
        using var reader = new StreamReader(
            path,
            new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            detectEncodingFromByteOrderMarks: true);

        return reader.ReadToEnd();
    }
}
