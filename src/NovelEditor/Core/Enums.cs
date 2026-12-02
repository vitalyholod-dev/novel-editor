namespace NovelEditor.Core;

/// <summary>Формат исходного текста книги.</summary>
public enum TextFormatKind
{
    /// <summary>Каждая глава — отдельный .txt файл.</summary>
    PlainText,

    /// <summary>Разметка Markdown: один файл или глава-в-файле.</summary>
    Markdown
}

/// <summary>Как хранятся markdown-главы.</summary>
public enum MarkdownLayoutKind
{
    /// <summary>Вся книга в одном .md файле, главы разделены заголовком #.</summary>
    SingleFile,

    /// <summary>Каждая глава — отдельный .md файл.</summary>
    MultipleFiles
}

public enum IssueSeverity
{
    Info,
    Warning,
    Error
}

public sealed record FolderIssue(IssueSeverity Severity, string Message);
