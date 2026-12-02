using System.Globalization;
using System.Text.RegularExpressions;

namespace NovelEditor.Core;

/// <summary>
/// Имена файлов данных книги всегда канонические: ch001.txt, ch001.md или book.md.
/// Шаблон названия главы на имена файлов не влияет.
/// </summary>
public static class ChapterFiles
{
    /// <summary>Имя файла книги в режиме «один файл».</summary>
    public const string BookFileName = "book.md";

    /// <summary>Минимальная ширина номера: ch001, ch010, ch1000.</summary>
    public const int MinDigits = 3;

    private const string ChapterPrefix = "ch";

    private static readonly Regex CanonicalPattern = new(
        "^" + ChapterPrefix + @"(?<n>\d{3,})$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    private static readonly Regex DigitsOnlyPattern = new(@"^\d{1,9}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    // Старые имена глав («Глава 001», «Chapter 001», «Розділ 001») распознаются при любом языке интерфейса.
    private static AppLanguage _defaultsLanguage;
    private static ChapterTemplate[]? _defaultTemplates;

    private static ChapterTemplate[] DefaultTemplates()
    {
        if (_defaultTemplates is null || _defaultsLanguage != Loc.Language)
        {
            _defaultsLanguage = Loc.Language;
            _defaultTemplates = Loc.DefaultChapterTemplates().Select(t => new ChapterTemplate(t)).ToArray();
        }

        return _defaultTemplates;
    }

    private static bool MatchesDefaultTemplate(string nameWithoutExtension)
    {
        foreach (var template in DefaultTemplates())
        {
            if (template.Matches(nameWithoutExtension)) return true;
        }

        return false;
    }

    /// <summary>Каноническое имя главы без расширения: ch001.</summary>
    public static string ChapterBase(int number) =>
        ChapterPrefix + Math.Max(1, number).ToString("D" + MinDigits, CultureInfo.InvariantCulture);

    /// <summary>Имя файла главы: ch001.txt / ch001.md.</summary>
    public static string ChapterFileName(int number, string extension) => ChapterBase(number) + extension;

    public static bool IsCanonical(string? nameWithoutExtension) =>
        !string.IsNullOrEmpty(nameWithoutExtension) && CanonicalPattern.IsMatch(nameWithoutExtension!);

    public static bool TryCanonicalNumber(string? nameWithoutExtension, out int number)
    {
        number = 0;
        if (string.IsNullOrEmpty(nameWithoutExtension)) return false;

        var match = CanonicalPattern.Match(nameWithoutExtension!);
        if (!match.Success) return false;

        return int.TryParse(match.Groups["n"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out number);
    }

    public static bool IsBookFile(string path) =>
        string.Equals(Path.GetFileName(path), BookFileName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Файл похож на главу: каноническое имя, старое имя по шаблону («Глава 001») или просто номер.</summary>
    public static bool LooksLikeChapter(string nameWithoutExtension, ChapterTemplate template)
    {
        if (string.IsNullOrEmpty(nameWithoutExtension)) return false;
        return IsCanonical(nameWithoutExtension) || template.Matches(nameWithoutExtension) || MatchesDefaultTemplate(nameWithoutExtension) || DigitsOnlyPattern.IsMatch(nameWithoutExtension);
    }

    /// <summary>Номер главы из имени файла (канонического, старого или «просто цифра»).</summary>
    public static bool TryChapterNumber(string nameWithoutExtension, ChapterTemplate template, out int number)
    {
        number = 0;
        if (string.IsNullOrEmpty(nameWithoutExtension)) return false;

        if (TryCanonicalNumber(nameWithoutExtension, out number)) return true;

        if (template.Matches(nameWithoutExtension) && template.TryParseNumber(nameWithoutExtension, out number)) return true;

        foreach (var known in DefaultTemplates())
        {
            if (known.Matches(nameWithoutExtension) && known.TryParseNumber(nameWithoutExtension, out number)) return true;
        }

        if (DigitsOnlyPattern.IsMatch(nameWithoutExtension) &&
            int.TryParse(nameWithoutExtension, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
        {
            return true;
        }

        return false;
    }

    /// <summary>Заголовок-разделитель в book.md: # ch001 (не зависит от шаблона названия главы).</summary>
    public static bool IsSeparatorHeading(string? headingText, ChapterTemplate template)
    {
        if (string.IsNullOrWhiteSpace(headingText)) return false;

        var text = headingText.Trim();
        return IsCanonical(text) || template.Matches(text) || MatchesDefaultTemplate(text);
    }
}
