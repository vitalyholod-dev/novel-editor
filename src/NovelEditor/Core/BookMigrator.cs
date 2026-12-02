using System.Text;

namespace NovelEditor.Core;

/// <summary>Результат приведения папки к схеме файлов книги.</summary>
public sealed record MigrationOutcome(bool Changed, string? Message, string? Problem)
{
    public static readonly MigrationOutcome Nothing = new(false, null, null);
}

/// <summary>
/// Приводит файлы папки к канонической схеме: ch001.txt, ch001.md или book.md.
/// Содержимое сохраняется, старые файлы переименовываются или уходят в .novel-editor\trash.
/// </summary>
public static class BookMigrator
{
    public static MigrationOutcome EnsureCanonical(string folder, SettingsService settings, BookSettings book)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return MigrationOutcome.Nothing;

        folder = Path.GetFullPath(folder);
        book.Normalize();

        var all = Directory.GetFiles(folder);
        var textFiles = all.Where(f => Path.GetExtension(f).Equals(".txt", StringComparison.OrdinalIgnoreCase)).ToList();
        var mdFiles = all.Where(f => Path.GetExtension(f).Equals(".md", StringComparison.OrdinalIgnoreCase)).ToList();

        if (textFiles.Count == 0 && mdFiles.Count == 0) return MigrationOutcome.Nothing;

        // Две разные книги в одной папке не перепутываем.
        if (textFiles.Count > 0 && mdFiles.Count > 0)
            return new MigrationOutcome(false, null,
                Loc.T("Migrate.MixedFormats"));

        var bookFile = mdFiles.FirstOrDefault(ChapterFiles.IsBookFile);
        var chapterFiles = mdFiles.Where(f => !ChapterFiles.IsBookFile(f)).Concat(textFiles).ToList();

        if (bookFile is not null && chapterFiles.Count > 0)
            return new MigrationOutcome(false, null,
                Loc.T("Migrate.BookFilePlusChapters", ChapterFiles.BookFileName));

        var sourceFormat = mdFiles.Count > 0 ? TextFormatKind.Markdown : TextFormatKind.PlainText;
        var sourceLayout = bookFile is not null ? MarkdownLayoutKind.SingleFile : MarkdownLayoutKind.MultipleFiles;

        var targetFormat = book.TextFormat;
        var targetLayout = targetFormat == TextFormatKind.PlainText ? MarkdownLayoutKind.MultipleFiles : book.MarkdownLayout;

        var extension = targetFormat == TextFormatKind.PlainText ? ".txt" : ".md";
        bool singleTarget = targetLayout == MarkdownLayoutKind.SingleFile;
        var bookPath = Path.GetFullPath(Path.Combine(folder, ChapterFiles.BookFileName));

        var sourceBook = book.Clone();
        sourceBook.TextFormat = sourceFormat;
        sourceBook.MarkdownLayout = sourceLayout;

        IReadOnlyList<Chapter> chapters;
        try
        {
            chapters = ChapterStoreFactory.Create(folder, settings, sourceBook).Load();
        }
        catch (Exception error)
        {
            return new MigrationOutcome(false, null, Loc.T("Migrate.CannotRead", error.Message));
        }

        if (chapters.Count == 0) return MigrationOutcome.Nothing;

        var originalPaths = chapters.Select(c => c.Key).ToList();

        if (sourceFormat == targetFormat && sourceLayout == targetLayout &&
            originalPaths.All(p => IsTargetPath(p, folder, chapters, extension, singleTarget ? bookPath : null)))
        {
            return MigrationOutcome.Nothing;
        }

        var targetBook = book.Clone();
        targetBook.TextFormat = targetFormat;
        targetBook.MarkdownLayout = targetLayout;

        try
        {
            var target = ChapterStoreFactory.Create(folder, settings, targetBook);

            foreach (var chapter in chapters) target.Save(chapter);

            // Что стало файлами книги — всё остальное убираем в корзину (копии остаются в backups).
            var keep = singleTarget
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase) { bookPath }
                : chapters.Select(c => Path.GetFullPath(c.Key)).ToHashSet(StringComparer.OrdinalIgnoreCase);

            var trash = settings.TrashDirectory(folder);
            int trashed = 0;

            foreach (var path in mdFiles.Concat(textFiles))
            {
                if (!File.Exists(path)) continue;
                if (keep.Contains(Path.GetFullPath(path))) continue;

                AtomicFile.MoveToTrash(path, trash);
                trashed++;
            }
        }
        catch (Exception error)
        {
            return new MigrationOutcome(false, null, Loc.T("Migrate.CannotRebuild", error.Message));
        }

        return new MigrationOutcome(true, Describe(originalPaths, chapters, sourceLayout, targetLayout), null);
    }

    private static bool IsTargetPath(
        string key,
        string folder,
        IReadOnlyList<Chapter> chapters,
        string extension,
        string? bookPath)
    {
        if (bookPath is not null)
            return Path.GetFullPath(key).StartsWith(bookPath + "#", StringComparison.OrdinalIgnoreCase);

        var number = 0;
        var hash = key.LastIndexOf('#');
        if (hash > 0) int.TryParse(key[(hash + 1)..], out number);
        if (number <= 0)
        {
            var match = chapters.FirstOrDefault(c => string.Equals(c.Key, key, StringComparison.OrdinalIgnoreCase));
            if (match is not null) number = match.Number;
        }

        if (number <= 0) return false;

        var expected = Path.GetFullPath(Path.Combine(folder, ChapterFiles.ChapterFileName(number, extension)));
        return string.Equals(Path.GetFullPath(key), expected, StringComparison.OrdinalIgnoreCase);
    }

    private static string Describe(List<string> before, IReadOnlyList<Chapter> after, MarkdownLayoutKind from, MarkdownLayoutKind to)
    {
        var builder = new StringBuilder();

        var beforeNames = before.Select(Path.GetFileName).ToList();
        var afterNames = after.Select(c => Path.GetFileName(c.Key)).Distinct().ToList();

        if (from != to)
        {
            var fromNames = from == MarkdownLayoutKind.SingleFile ? ChapterFiles.BookFileName : Join(beforeNames);
            var toNames = to == MarkdownLayoutKind.SingleFile ? ChapterFiles.BookFileName : Join(afterNames);
            builder.Append(Loc.T("Migrate.Rebuilt", fromNames + " → " + toNames));
        }
        else
        {
            var pairs = beforeNames.Zip(afterNames, (a, b) => (a, b)).Where(p => !string.Equals(p.a, p.b, StringComparison.OrdinalIgnoreCase)).ToList();
            builder.Append(pairs.Count > 0
                ? Loc.T("Migrate.Renamed", Join(pairs.Select(p => p.a + " → " + p.b).ToList()))
                : Loc.T("Migrate.Updated"));
        }

        return builder.ToString();
    }

    private static string Join(IReadOnlyList<string> names) =>
        names.Count <= 4 ? string.Join(", ", names) : Loc.T("Migrate.ManyNames", string.Join(", ", names.Take(3)), names.Count);
}
