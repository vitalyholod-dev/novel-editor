using System.Text.Json;
using System.Text.Json.Serialization;

namespace NovelEditor.Core;

/// <summary>
/// Содержимое файла перевода (loc/&lt;код&gt;.json): короткое и полное название языка,
/// парные кавычки для автозамены и строки интерфейса.
/// </summary>
internal sealed class LanguageFile
{
    [JsonPropertyName("code")] public string? Code { get; set; }
    [JsonPropertyName("shortName")] public string? ShortName { get; set; }
    [JsonPropertyName("fullName")] public string? FullName { get; set; }
    [JsonPropertyName("quotes")] public QuotePairFile? Quotes { get; set; }
    [JsonPropertyName("strings")] public Dictionary<string, string>? Strings { get; set; }
}

internal sealed class QuotePairFile
{
    [JsonPropertyName("open")] public string? Open { get; set; }
    [JsonPropertyName("close")] public string? Close { get; set; }
}

/// <summary>Языковые данные одного языка: как его показывать, какие у него кавычки и чем он говорит.</summary>
public sealed class LanguageInfo
{
    public LanguageInfo(string code, string shortName, string fullName,
                        string openQuote, string closeQuote, IReadOnlyDictionary<string, string> strings)
    {
        Code = code;
        ShortName = shortName;
        FullName = fullName;
        OpenQuote = openQuote;
        CloseQuote = closeQuote;
        Strings = strings;
    }

    public string Code { get; }
    public string ShortName { get; }
    public string FullName { get; }
    public string OpenQuote { get; }
    public string CloseQuote { get; }
    public IReadOnlyDictionary<string, string> Strings { get; }

    public (string Open, string Close) Quotes => (OpenQuote, CloseQuote);
}

/// <summary>
/// Чтение файлов перевода. Файл правится человеком, поэтому чтение терпимое:
/// лишняя запятая в конце списка и комментарии «//» допустимы, порядок строк произвольный,
/// отсутствие ключа не ошибка — берётся английская строка.
/// </summary>
internal static class LocFiles
{
    public const string FolderName = "loc";

    /// <summary>Кавычки по умолчанию, если файл перевода их не задал.</summary>
    public const string DefaultOpenQuote = "\u201C";
    public const string DefaultCloseQuote = "\u201D";

    private static readonly Dictionary<AppLanguage, LanguageInfo?> Cache = new();

    private static readonly JsonSerializerOptions ReadOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static string FolderPath() => Path.Combine(AppContext.BaseDirectory, FolderName);

    /// <summary>Файл перевода языка; у английского файла нет — он в исходниках.</summary>
    public static string? FilePath(AppLanguage language)
        => language == AppLanguage.English
            ? null
            : Path.Combine(FolderPath(), Loc.Code(language) + ".json");

    /// <summary>Прочитанный язык или null, если файла нет/он испорчен. Результат держим в кэше.</summary>
    public static LanguageInfo? Load(AppLanguage language)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(language, out var cached)) return cached;

            var info = Read(language);
            Cache[language] = info;
            return info;
        }
    }

    /// <summary>Забыть прочитанное — нужно автотестам, которые меняют файлы перевода.</summary>
    public static void ForgetCache()
    {
        lock (Cache) Cache.Clear();
    }

    private static LanguageInfo? Read(AppLanguage language)
    {
        string? path = FilePath(language);
        if (path is null || !File.Exists(path)) return null;

        LanguageFile? model;
        try
        {
            using var stream = File.OpenRead(path);
            model = JsonSerializer.Deserialize<LanguageFile>(stream, ReadOptions);
        }
        catch (JsonException) { return null; }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }

        if (model?.Strings is null || model.Strings.Count == 0) return null;

        string shortName = Named(model.ShortName);
        string fullName = Named(model.FullName);
        if (shortName.Length == 0 || fullName.Length == 0) return null;

        var strings = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var pair in model.Strings)
        {
            if (string.IsNullOrWhiteSpace(pair.Key)) continue;
            if (string.IsNullOrEmpty(pair.Value)) continue;
            strings[pair.Key] = pair.Value;
        }
        if (strings.Count == 0) return null;

        string open = Named(model.Quotes?.Open);
        string close = Named(model.Quotes?.Close);
        if (open.Length == 0) open = DefaultOpenQuote;
        if (close.Length == 0) close = DefaultCloseQuote;

        string code = Named(model.Code);
        if (code.Length == 0) code = Loc.Code(language);

        return new LanguageInfo(code, shortName, fullName, open, close, strings);
    }

    private static string Named(string? value) => (value ?? string.Empty).Trim();
}
