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
            Console.WriteLine(Loc.T("Check.FolderMissing", folder));
            return 2;
        }

        var service = new SettingsService();
        var book = service.LoadBook(folder);

        Console.WriteLine(Loc.T("Check.FolderLine", folder));
        Console.WriteLine(Loc.T("Check.FormatLine", book.TextFormat, book.MarkdownLayout, book.ChapterTitleTemplate, book.TitleFromFirstLine ? Loc.T("Common.Yes") : Loc.T("Common.No")));

        var outcome = BookMigrator.EnsureCanonical(folder, service, book);

        Console.WriteLine(outcome.Problem is not null
            ? Loc.T("Check.ProblemLine", outcome.Problem)
            : outcome.Changed ? Loc.T("Check.RebuiltLine", outcome.Message) : Loc.T("Check.AlreadyOk"));

        var chapters = ChapterStoreFactory.Create(folder, service, book).Load();

        Console.WriteLine(Loc.T("Check.ChaptersLine", chapters.Count));
        foreach (var chapter in chapters)
        {
            string preview = Chapter.FirstNonEmptyLine(chapter.Body);
            if (preview.Length > 60) preview = preview[..60] + "…";

            Console.WriteLine(Loc.T("Check.ChapterLine", chapter.Number, Path.GetFileName(chapter.Key), chapter.Body.Length, preview));
        }

        foreach (var issue in BookFolderInspector.Inspect(folder, book, service))
            Console.WriteLine("  " + issue.Severity + ": " + issue.Message);

        var session = service.LoadSession(folder);
        Console.WriteLine(Loc.T("Check.SessionLine", session.ActiveChapterNumber, session.Positions.Count));

        return outcome.Problem is not null ? 1 : 0;
    }
}
