using System.Globalization;
using System.Windows;

namespace NovelEditor.Core;

/// <summary>Язык интерфейса. Английский — по умолчанию, дальше украинский и русский.</summary>
public enum AppLanguage
{
    English,
    Ukrainian,
    Russian
}

/// <summary>
/// Словарь строк интерфейса. Английская таблица лежит в исходниках (Strings.en.cs),
/// остальные языки читаются из файлов перевода: loc/&lt;код&gt;.json рядом с программой.
/// В них же короткое и полное название языка и парные кавычки для автозамены.
/// Таблица текущего языка публикуется в Application.Resources, поэтому XAML читает строки
/// через {DynamicResource «ключ»} и переключается на лету.
/// </summary>
public static partial class Loc
{
    public const string DefaultLanguageCode = "en";
    private const string TemplateDefaultKey = "Chapter.Template.Default";

    private static ResourceDictionary? _resources;

    public static AppLanguage Language { get; private set; } = AppLanguage.English;

    /// <summary>Языки, которые программа умеет показывать.</summary>
    public static IReadOnlyList<AppLanguage> AllLanguages { get; } =
        new[] { AppLanguage.English, AppLanguage.Ukrainian, AppLanguage.Russian };

    /// <summary>Языки, строки которых на месте: английский всегда, остальные — если рядом файл перевода.</summary>
    public static IReadOnlyList<AppLanguage> Languages => AllLanguages.Where(IsAvailable).ToList();

    public static AppLanguage FromCode(string? code) => (code ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "uk" or "ua" => AppLanguage.Ukrainian,
        "ru" => AppLanguage.Russian,
        _ => AppLanguage.English
    };

    public static string Code(AppLanguage language) => language switch
    {
        AppLanguage.Ukrainian => "uk",
        AppLanguage.Russian => "ru",
        _ => DefaultLanguageCode
    };

    /// <summary>Файл перевода языка; у английского файла нет — его строки в исходниках.</summary>
    public static string? StringsFile(AppLanguage language) => LocFiles.FilePath(language);

    public static bool IsAvailable(AppLanguage language)
        => language == AppLanguage.English || LocFiles.Load(language) is not null;

    /// <summary>Данные языка: как его называть, какие у него кавычки и чем он говорит.</summary>
    public static LanguageInfo Info(AppLanguage language)
        => language == AppLanguage.English ? EnglishInfo : LocFiles.Load(language) ?? EnglishInfo;

    /// <summary>Полное название языка на самом языке: его показываем в настройках.</summary>
    public static string NativeName(AppLanguage language) => Info(language).FullName;

    /// <summary>Короткое название языка — туда, где места мало.</summary>
    public static string ShortName(AppLanguage language) => Info(language).ShortName;

    /// <summary>Парные кавычки этого языка: их подставляет автозамена.</summary>
    public static (string Open, string Close) QuotePair(AppLanguage language) => Info(language).Quotes;

    public static IReadOnlyDictionary<string, string> StringsFor(AppLanguage language) => Info(language).Strings;

    /// <summary>Строка текущего языка. Если ключа нет — берём английскую версию, иначе сам ключ.</summary>
    public static string T(string key) => Lookup(Language, key);

    /// <summary>Строка языка на выбор. Тот же порядок поиска, что и у T(key).</summary>
    public static string T(AppLanguage language, string key) => Lookup(language, key);

    private static string Lookup(AppLanguage language, string key)
    {
        var table = StringsFor(language);
        if (table.TryGetValue(key, out var value)) return value;
        if (English.TryGetValue(key, out var fallback)) return fallback;
        return key;
    }

    /// <summary>Строка с подстановкой. Значения с фигурными скобками (например «{n}») читают T(key) без аргументов.</summary>
    public static string T(string key, params object[] args)
    {
        string value = T(key);
        return args.Length == 0 ? value : string.Format(CultureInfo.CurrentCulture, value, args);
    }

    public static void SetLanguage(string? code) => SetLanguage(FromCode(code));

    public static void SetLanguage(AppLanguage language)
    {
        // Языка без строк показывать не будем: возвращаемся к английскому.
        Language = IsAvailable(language) ? language : AppLanguage.English;
        PublishResources();
    }

    /// <summary>Таблица текущего языка в Application.Resources: XAML видит её через DynamicResource.</summary>
    private static void PublishResources()
    {
        var application = Application.Current;
        if (application is null) return;

        var dictionary = new ResourceDictionary();
        foreach (var pair in StringsFor(Language)) dictionary[pair.Key] = pair.Value;

        var merged = application.Resources.MergedDictionaries;
        int index = _resources is null ? -1 : merged.IndexOf(_resources);
        if (index >= 0) merged[index] = dictionary;
        else merged.Add(dictionary);

        _resources = dictionary;
    }

    // ------------------------------------------------------------------ шаблон названия главы

    /// <summary>Шаблон по умолчанию для текущего языка («Chapter XXX», «Розділ XXX», «Глава XXX»).</summary>
    public static string DefaultChapterTemplate() => Lookup(Language, TemplateDefaultKey);

    public static string DefaultChapterTemplate(AppLanguage language) => Lookup(language, TemplateDefaultKey);

    public static IReadOnlyList<string> DefaultChapterTemplates() => Languages.Select(DefaultChapterTemplate).ToList();

    /// <summary>Значение совпадает с чьим-то шаблоном по умолчанию — значит пользователь его не менял.</summary>
    public static bool IsDefaultChapterTemplate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        string candidate = value.Trim();
        return Languages.Any(language => string.Equals(candidate, DefaultChapterTemplate(language), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Привести шаблон к текущему языку: пустое или типовое значение заменяется на шаблон этого языка,
    /// самодельный шаблон («Раздел {n}») остаётся как есть.
    /// </summary>
    public static string LocalizeChapterTemplate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return DefaultChapterTemplate();
        return IsDefaultChapterTemplate(value) ? DefaultChapterTemplate() : value.Trim();
    }
}
