namespace NovelEditor.Core;

/// <summary>
/// Проверяет рабочую папку: в ней должна лежать ровно одна книга выбранного формата.
/// Файлы книги должны называться ch001.txt, ch001.md или book.md.
/// </summary>
public static class BookFolderInspector
{
    private static readonly string[] IgnoredFileNames =
    {
        "thumbs.db", "desktop.ini", "ntfs_ea.ini", ".ds_store"
    };

    private static readonly string[] ExportExtensions =
    {
        ".fb2", ".epub", ".docx", ".doc", ".pdf", ".zip", ".rtf"
    };

    public static IReadOnlyList<FolderIssue> Inspect(string folder, BookSettings book, SettingsService settings)
    {
        var issues = new List<FolderIssue>();

        if (string.IsNullOrWhiteSpace(folder))
        {
            issues.Add(new FolderIssue(IssueSeverity.Error, Loc.T("Inspect.NoFolder")));
            return issues;
        }

        if (!Directory.Exists(folder))
        {
            issues.Add(new FolderIssue(IssueSeverity.Error, Loc.T("Inspect.FolderMissing", folder)));
            return issues;
        }

        var files = Directory.GetFiles(folder);
        var textFiles = files.Where(f => Path.GetExtension(f).Equals(".txt", StringComparison.OrdinalIgnoreCase)).ToList();
        var markdownFiles = files.Where(f =>
            Path.GetExtension(f).Equals(".md", StringComparison.OrdinalIgnoreCase) ||
            Path.GetExtension(f).Equals(".markdown", StringComparison.OrdinalIgnoreCase)).ToList();

        var otherFiles = files
            .Where(f => !textFiles.Contains(f) && !markdownFiles.Contains(f))
            .Where(f => !IgnoredFileNames.Contains(Path.GetFileName(f), StringComparer.OrdinalIgnoreCase))
            .ToList();

        var exportFiles = otherFiles.Where(f => ExportExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())).ToList();
        var unknownFiles = otherFiles.Except(exportFiles).ToList();

        var template = new ChapterTemplate(book.ChapterTitleTemplate);

        if (settings.HasMarker(folder))
        {
            issues.Add(new FolderIssue(IssueSeverity.Info, Loc.T("Inspect.Marked")));
        }

        // Смешанные форматы — почти всегда две разные книги в одной папке.
        if (textFiles.Count > 0 && markdownFiles.Count > 0)
        {
            issues.Add(new FolderIssue(
                IssueSeverity.Error,
                Loc.T("Inspect.TwoFormats", textFiles.Count, markdownFiles.Count)));
        }

        var bookFiles = markdownFiles.Where(ChapterFiles.IsBookFile).ToList();
        var chapterFiles = markdownFiles.Where(f => !ChapterFiles.IsBookFile(f)).ToList();

        switch (book.TextFormat)
        {
            case TextFormatKind.PlainText:
                if (markdownFiles.Count > 0)
                {
                    issues.Add(new FolderIssue(
                        IssueSeverity.Error,
                        Loc.T("Inspect.PlainButMd", markdownFiles.Count)));
                }

                AddChapterNamingIssues(issues, textFiles, template, ".txt");
                break;

            case TextFormatKind.Markdown when book.MarkdownLayout == MarkdownLayoutKind.MultipleFiles:
                if (textFiles.Count > 0)
                {
                    issues.Add(new FolderIssue(
                        IssueSeverity.Error,
                        Loc.T("Inspect.MdButTxt", textFiles.Count)));
                }

                if (bookFiles.Count > 0)
                {
                    issues.Add(new FolderIssue(
                        IssueSeverity.Error,
                        Loc.T("Inspect.SingleModeBookFiles", bookFiles.Count, ChapterFiles.BookFileName)));
                }

                AddChapterNamingIssues(issues, chapterFiles, template, ".md");
                break;

            case TextFormatKind.Markdown:
                if (textFiles.Count > 0)
                {
                    issues.Add(new FolderIssue(
                        IssueSeverity.Error,
                        Loc.T("Inspect.SingleButTxt", textFiles.Count)));
                }

                if (bookFiles.Count > 1)
                {
                    issues.Add(new FolderIssue(
                        IssueSeverity.Error,
                        Loc.T("Inspect.DuplicateBookFiles", bookFiles.Count, ChapterFiles.BookFileName)));
                }
                else if (bookFiles.Count == 1 && chapterFiles.Count > 0)
                {
                    issues.Add(new FolderIssue(
                        IssueSeverity.Error,
                        Loc.T("Inspect.BookFilePlusChapters", ChapterFiles.BookFileName, Join(chapterFiles.Select(Path.GetFileName)))));
                }
                else if (bookFiles.Count == 1)
                {
                    issues.Add(new FolderIssue(IssueSeverity.Info, Loc.T("Inspect.SingleFileInfo", ChapterFiles.BookFileName)));
                }
                else if (chapterFiles.Count > 0)
                {
                    issues.Add(new FolderIssue(
                        IssueSeverity.Warning,
                        Loc.T("Inspect.WillMerge", Join(chapterFiles.Select(Path.GetFileName)), ChapterFiles.BookFileName)));
                }
                else if (markdownFiles.Count == 1)
                {
                    issues.Add(new FolderIssue(
                        IssueSeverity.Warning,
                        Loc.T("Inspect.BookFileName", ChapterFiles.BookFileName, Path.GetFileName(markdownFiles[0]))));
                }
                else
                {
                    issues.Add(new FolderIssue(IssueSeverity.Info, Loc.T("Inspect.NewBookSingle", ChapterFiles.BookFileName)));
                }

                break;
        }

        var foreignDirectories = Directory.GetDirectories(folder)
            .Where(d =>
            {
                var name = Path.GetFileName(d);
                if (name == ".novel-editor") return false;
                if (name.StartsWith(".") || name.Equals("node_modules", StringComparison.OrdinalIgnoreCase)) return false;
                return HasTextFiles(d);
            })
            .ToList();

        if (foreignDirectories.Count > 0)
        {
            issues.Add(new FolderIssue(
                IssueSeverity.Error,
                Loc.T("Inspect.Subfolders", Join(foreignDirectories.Select(Path.GetFileName)))));
        }

        if (unknownFiles.Count > 0)
        {
            issues.Add(new FolderIssue(
                IssueSeverity.Warning,
                Loc.T("Inspect.IgnoredFiles", Join(unknownFiles.Select(Path.GetFileName)))));
        }

        if (!ChapterTemplate.IsValid(book.ChapterTitleTemplate))
        {
            issues.Add(new FolderIssue(
                IssueSeverity.Warning,
                Loc.T("Inspect.TemplateNoToken", book.ChapterTitleTemplate)));
        }

        if (issues.Count == 0)
        {
            issues.Add(new FolderIssue(IssueSeverity.Info, Loc.T("Inspect.FolderOk")));
        }

        return issues;
    }

    /// <summary>Файлы глав: ch001… ; старые имена будут переименованы, посторонние — игнорируются.</summary>
    private static void AddChapterNamingIssues(List<FolderIssue> issues, List<string> files, ChapterTemplate template, string extension)
    {
        if (files.Count == 0)
        {
            issues.Add(new FolderIssue(IssueSeverity.Info, Loc.T("Inspect.NewBookChapter", ChapterFiles.ChapterFileName(1, extension))));
            return;
        }

        var names = files.Select(Path.GetFileNameWithoutExtension).ToList();

        var foreign = names.Where(name => !ChapterFiles.LooksLikeChapter(name!, template)).ToList();
        if (foreign.Count > 0)
        {
            issues.Add(new FolderIssue(
                IssueSeverity.Warning,
                Loc.T("Inspect.NotChapters", foreign.Count, extension, ChapterFiles.ChapterBase(1) + extension, Join(foreign))));
        }

        var legacy = names.Where(name => !ChapterFiles.IsCanonical(name!)).ToList();
        if (legacy.Count > 0)
        {
            issues.Add(new FolderIssue(
                IssueSeverity.Info,
                Loc.T("Inspect.WillRename", legacy.Count, ChapterFiles.ChapterBase(1) + extension, Join(legacy))));
        }
    }

    public static bool HasErrors(IReadOnlyList<FolderIssue> issues) =>
        issues.Any(i => i.Severity == IssueSeverity.Error);

    public static string Summarize(IReadOnlyList<FolderIssue> issues) =>
        string.Join(" | ", issues.Select(i => i.Message));

    private static bool HasTextFiles(string directory)
    {
        try
        {
            return Directory.EnumerateFiles(directory, "*.*", SearchOption.AllDirectories)
                .Any(f => f.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
                          f.EndsWith(".md", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string Join(IEnumerable<string> names)
    {
        var list = names.Take(6).ToList();
        var text = string.Join(", ", list);
        return list.Count < names.Distinct().Count() ? text + "…" : text;
    }
}
