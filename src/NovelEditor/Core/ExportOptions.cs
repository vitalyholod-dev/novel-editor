namespace NovelEditor.Core;

/// <summary>Формат файла, который создаёт окно «Экспорт».</summary>
public enum ExportFormatKind
{
    Fb2,
    Docx
}

/// <summary>Признаки формата: расширение файла без точки.</summary>
public static class ExportFormats
{
    public static string ExtensionOf(this ExportFormatKind format) => format == ExportFormatKind.Docx ? "docx" : "fb2";
}

/// <summary>Что выбрал пользователь в окне экспорта: эти значения попадают в настройки книги.</summary>
public sealed class ExportOptions
{
    public ExportFormatKind Format { get; set; } = ExportFormatKind.Fb2;
    public string AuthorFirst { get; set; } = string.Empty;
    public string AuthorLast { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Genre { get; set; } = "roman";
    public string Annotation { get; set; } = string.Empty;

    /// <summary>Название серии (цикла), в которую входит книга.</summary>
    public string SequenceName { get; set; } = string.Empty;

    /// <summary>Номер книги в серии; 0 — номер не указан.</summary>
    public int SequenceNumber { get; set; }

    public string OutputPath { get; set; } = string.Empty;

    public string Extension => Format.ExtensionOf();
}

/// <summary>Мелочи, общие для всех форматов: имя файла, автор и серия одной строкой.</summary>
public static class ExportNames
{
    /// <summary>Имя файла без запрещённых символов и длиннее 80 знаков не предлагается.</summary>
    public static string BaseName(string title)
    {
        var baseName = string.IsNullOrWhiteSpace(title) ? "book" : title.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            baseName = baseName.Replace(invalid, '-');
        }

        baseName = baseName.Trim();
        if (baseName.Length > 80) baseName = baseName.Substring(0, 80).Trim();
        return string.IsNullOrWhiteSpace(baseName) ? "book" : baseName;
    }

    /// <summary>Автор одной строкой: «Имя Фамилия». Пусто, если оба поля пустые.</summary>
    public static string AuthorLine(string first, string last)
    {
        var parts = new[] { (first ?? string.Empty).Trim(), (last ?? string.Empty).Trim() };
        return string.Join(' ', parts.Where(part => part.Length > 0));
    }

    /// <summary>Серия одной строкой: «Цикл, № 3»; без номера — только название серии.</summary>
    public static string SeriesLine(string name, int number)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0) return string.Empty;
        return number > 0 ? $"{trimmed}, \u2116 {number}" : trimmed;
    }
}
