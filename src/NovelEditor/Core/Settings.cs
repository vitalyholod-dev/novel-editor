using System.Text.Json;
using System.Text.Json.Serialization;

namespace NovelEditor.Core;

/// <summary>Глобальные настройки приложения (в %APPDATA%\NovelEditor\settings.json).</summary>
public sealed class AppSettings
{
    public string WorkingFolder { get; set; } = string.Empty;
    public List<string> RecentFolders { get; set; } = new();

    /// <summary>Язык интерфейса: «en» (по умолчанию), «uk» или «ru».</summary>
    public string Language { get; set; } = Loc.DefaultLanguageCode;

    // Внешний вид редактора
    public string FontFamily { get; set; } = "Georgia";
    public double FontSize { get; set; } = 17;
    public double ParagraphIndentChars { get; set; } = 5;
    public double LineSpacing { get; set; } = 1.45;
    public double EditorWidthPercent { get; set; } = 0.25;
    public double EditorHeightPercent { get; set; } = 1.0;
    public string TextColor { get; set; } = "#1B1B1B";
    public string BackgroundColor { get; set; } = "#FBFAF6";

    /// <summary>Фон: пустая строка — без картинки, «default» — рисунок по умолчанию (заросли бамбука
    /// справа внизу), иначе — путь к файлу картинки.</summary>
    public string BackgroundImage { get; set; } = Backdrop.DefaultImageToken;
    public double BackgroundImageOpacity { get; set; } = 0.45;

    public bool Fullscreen { get; set; } = true;
    public bool HideCursorWhenIdle { get; set; } = true;
    public bool HideStatusBar { get; set; }

    /// <summary>
    /// Показывать разметку markdown форматированной: **жирный**, *курсив*, # заголовки.
    /// Символы разметки остаются на виду; выключено — весь текст обычный.
    /// </summary>
    public bool ShowMarkdownMarkup { get; set; } = true;

    /// <summary>Автосохранение работает всегда: настраивается только пауза после последнего изменения.</summary>
    public int AutoSaveDelaySeconds { get; set; } = 4;

    /// <summary>Постраничный режим: одна страница за раз, размер страницы = размер колонки ввода.</summary>
    public bool PaginateMode { get; set; }

    public Dictionary<string, string> Hotkeys { get; set; } = HotkeyMap.Defaults();

    /// <summary>Автозамена символов при вводе («-- » → «— » и так далее).</summary>
    public bool AutoReplaceEnabled { get; set; } = true;

    /// <summary>Прямые кавычки " и ' становятся парными (как в Google Docs и MS Word).</summary>
    public bool AutoReplaceQuotes { get; set; } = true;

    /// <summary>Правила автозамены: порядок в списке — порядок применения (самые длинные «из» всё равно первыми).</summary>
    public List<AutoReplaceRule> AutoReplaceRules { get; set; } = AutoReplace.DefaultRules();

    public AppSettings Clone()
    {
        var json = JsonSerializer.Serialize(this, JsonOptions.Default);
        return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions.Default) ?? new AppSettings();
    }

    public void Normalize()
    {
        Language = Loc.Code(Loc.FromCode(Language));
        FontFamily = string.IsNullOrWhiteSpace(FontFamily) ? "Georgia" : FontFamily.Trim();
        FontSize = Math.Clamp(FontSize, 8, 72);
        ParagraphIndentChars = Math.Clamp(ParagraphIndentChars, 0, 20);
        LineSpacing = Math.Clamp(LineSpacing, 1.0, 3.0);
        EditorWidthPercent = Math.Clamp(EditorWidthPercent, 0.10, 0.90);
        EditorHeightPercent = Math.Clamp(EditorHeightPercent, 0.35, 1.0);
        TextColor = Backdrop.LooksLikeColor(TextColor) ? TextColor.Trim() : "#1B1B1B";
        BackgroundColor = Backdrop.LooksLikeColor(BackgroundColor) ? BackgroundColor.Trim() : "#FBFAF6";
        BackgroundImage = string.IsNullOrWhiteSpace(BackgroundImage) ? string.Empty : BackgroundImage.Trim();
        BackgroundImageOpacity = Math.Clamp(BackgroundImageOpacity, 0.05, 1.0);
        AutoSaveDelaySeconds = Math.Clamp(AutoSaveDelaySeconds, 1, 120);
        if (Hotkeys is null) Hotkeys = HotkeyMap.Defaults();
        HotkeyMap.Normalize(Hotkeys);

        if (AutoReplaceRules is null) AutoReplaceRules = AutoReplace.DefaultRules();
        AutoReplace.Normalize(AutoReplaceRules);
    }
}

/// <summary>Настройки конкретной книги (лежат в папке книги в .novel-editor\book.json).</summary>
public sealed class BookSettings
{
    public TextFormatKind TextFormat { get; set; } = TextFormatKind.PlainText;
    public MarkdownLayoutKind MarkdownLayout { get; set; } = MarkdownLayoutKind.MultipleFiles;
    public string ChapterTitleTemplate { get; set; } = ChapterTemplate.DefaultTemplate;
    public bool TitleFromFirstLine { get; set; }

    /// <summary>Разрешить в plain text вставлять маркеры ** и * (по умолчанию да).</summary>
    public bool AllowMarkersInPlainText { get; set; } = true;

    // Настройки экспорта (FB2 и DOCX)
    public string ExportAuthorFirst { get; set; } = string.Empty;
    public string ExportAuthorLast { get; set; } = string.Empty;

    /// <summary>Серия (цикл), в которую входит книга, и номер книги в этой серии; 0 — номер не указан.</summary>
    public string ExportSequenceName { get; set; } = string.Empty;
    public int ExportSequenceNumber { get; set; }

    public string ExportTitle { get; set; } = string.Empty;
    public string ExportGenre { get; set; } = "roman";
    public string ExportAnnotation { get; set; } = string.Empty;

    /// <summary>Id документа для FB2: один и тот же при повторном экспорте одной и той же книги.</summary>
    public string ExportDocumentId { get; set; } = string.Empty;

    /// <summary>Прежнее поле «автор одной строкой»: нужно, чтобы старые book.json не потеряли автора.</summary>
    public string ExportAuthor { get; set; } = string.Empty;

    public BookSettings Clone()
    {
        var json = JsonSerializer.Serialize(this, JsonOptions.Default);
        return JsonSerializer.Deserialize<BookSettings>(json, JsonOptions.Default) ?? new BookSettings();
    }

    public void Normalize()
    {
        ChapterTitleTemplate = string.IsNullOrWhiteSpace(ChapterTitleTemplate)
            ? ChapterTemplate.DefaultTemplate
            : ChapterTitleTemplate.Trim();
        ExportAuthor ??= string.Empty;
        ExportAuthorFirst ??= string.Empty;
        ExportAuthorLast ??= string.Empty;
        ExportSequenceName ??= string.Empty;
        ExportSequenceNumber = Math.Max(0, ExportSequenceNumber);
        ExportDocumentId ??= string.Empty;
        ExportTitle ??= string.Empty;
        ExportGenre = string.IsNullOrWhiteSpace(ExportGenre) ? "roman" : ExportGenre.Trim();
        ExportAnnotation ??= string.Empty;

        // В старых книгах автор хранился одной строкой: переносим его в «имя» и «фамилию» ровно один раз.
        if (ExportAuthorFirst.Length == 0 && ExportAuthorLast.Length == 0 && ExportAuthor.Trim().Length > 0)
        {
            var parts = ExportAuthor.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            ExportAuthorFirst = parts.Length > 1 ? parts[0] : string.Empty;
            ExportAuthorLast = parts.Length > 1 ? string.Join(' ', parts.Skip(1)) : parts[0];
            ExportAuthor = string.Empty;
        }

        if (string.IsNullOrWhiteSpace(ExportDocumentId)) ExportDocumentId = Guid.NewGuid().ToString("N");
    }
}

internal static class JsonOptions
{
    public static readonly JsonSerializerOptions Default = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };
}
