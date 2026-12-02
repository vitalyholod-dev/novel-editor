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
/// Словарь строк интерфейса. Строки живут в трёх таблицах (Strings.en/uk/ru.cs), а
/// Application.Resources получает таблицу текущего языка — поэтому XAML читает их через
/// {DynamicResource «ключ»} и переключается на лету.
/// </summary>
public static partial class Loc
{
    public const string DefaultLanguageCode = "en";
    private const string TemplateDefaultKey = "Chapter.Template.Default";

    private static ResourceDictionary? _resources;

    public static AppLanguage Language { get; private set; } = AppLanguage.English;

    public static IReadOnlyList<AppLanguage> Languages { get; } =
        new[] { AppLanguage.English, AppLanguage.Ukrainian, AppLanguage.Russian };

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

    /// <summary>Название языка на самом языке: его показываем в настройках.</summary>
    public static string NativeName(AppLanguage language) => language switch
    {
        AppLanguage.Ukrainian => "Українська",
        AppLanguage.Russian => "Русский",
        _ => "English"
    };

    public static IReadOnlyDictionary<string, string> StringsFor(AppLanguage language) => language switch
    {
        AppLanguage.Ukrainian => Ukrainian,
        AppLanguage.Russian => Russian,
        _ => English
    };

    /// <summary>Строка текущего языка. Если ключа нет — берём английскую версию, иначе сам ключ.</summary>
    public static string T(string key)
    {
        var table = StringsFor(Language);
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
        Language = language;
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
    public static string DefaultChapterTemplate() => StringsFor(Language)[TemplateDefaultKey];

    public static string DefaultChapterTemplate(AppLanguage language) => StringsFor(language)[TemplateDefaultKey];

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

    // ------------------------------------------------------------------ единицы измерения

    /// <summary>Склонение счётчика слов («1 word», «5 слів», «5 слов»).</summary>
    public static string WordUnit(int words)
    {
        if (Language == AppLanguage.English) return words == 1 ? "word" : "words";

        int last2 = words % 100;
        int last1 = words % 10;
        bool russian = Language == AppLanguage.Russian;

        if (last2 >= 11 && last2 <= 14) return russian ? "слов" : "слів";
        if (last1 == 1) return "слово";
        if (last1 >= 2 && last1 <= 4) return "слова";
        return russian ? "слов" : "слів";
    }
}
