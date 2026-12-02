namespace NovelEditor.Core;

/// <summary>
/// Проверка и перестройка файлов книги без окна: NovelEditor.exe --fix "папка книги".
/// Полезно, чтобы глазами увидеть, как папка приводится к ch001.txt / ch001.md / book.md.
/// </summary>
public static class BookFileCheck
{
    public static int Run(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            Console.WriteLine("Папки книги нет: " + folder);
            return 2;
        }

        var service = new SettingsService();
        var book = service.LoadBook(folder);

        Console.WriteLine("Папка книги: " + folder);
        Console.WriteLine("Формат: " + book.TextFormat + ", раскладка markdown: " + book.MarkdownLayout +
                          ", шаблон названия: " + book.ChapterTitleTemplate +
                          ", название из первой строки: " + book.TitleFromFirstLine);

        var outcome = BookMigrator.EnsureCanonical(folder, service, book);

        Console.WriteLine(outcome.Problem is not null
            ? "Проблема: " + outcome.Problem
            : outcome.Changed ? "Перестроено: " + outcome.Message : "Файлы книги уже названы правильно.");

        var chapters = ChapterStoreFactory.Create(folder, service, book).Load();

        Console.WriteLine("Глав: " + chapters.Count);
        foreach (var chapter in chapters)
        {
            string preview = Chapter.FirstNonEmptyLine(chapter.Body);
            if (preview.Length > 60) preview = preview[..60] + "…";

            Console.WriteLine($"  №{chapter.Number}  {Path.GetFileName(chapter.Key)}  {chapter.Body.Length} символов  начало: {preview}");
        }

        foreach (var issue in BookFolderInspector.Inspect(folder, book, service))
            Console.WriteLine("  " + issue.Severity + ": " + issue.Message);

        var session = service.LoadSession(folder);
        Console.WriteLine("Сохранённая позиция: глава " + session.ActiveChapterNumber + ", записанных позиций: " + session.Positions.Count);

        return outcome.Problem is not null ? 1 : 0;
    }
}
