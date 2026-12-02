using System.Globalization;
using System.Text.RegularExpressions;

namespace NovelEditor.Core;

/// <summary>
/// Шаблон названия главы для автонумерации.
/// Токеном номера считается подряд идущая группа X (например «Глава XXX» — 3 цифры)
/// либо запись {n} (3 цифры по умолчанию).
/// </summary>
public sealed class ChapterTemplate
{
    /// <summary>Шаблон названия главы по умолчанию зависит от языка интерфейса
    /// (Chapter XXX / Розділ XXX / Глава XXX).</summary>
    public static string DefaultTemplate => Loc.DefaultChapterTemplate();

    private static readonly Regex TokenPattern = new("X{2,}|\\{n\\}", RegexOptions.Compiled);

    private readonly Regex _parser;

    public ChapterTemplate(string template)
    {
        if (string.IsNullOrWhiteSpace(template)) template = DefaultTemplate;
        Template = template;

        var match = TokenPattern.Match(template);
        if (match.Success)
        {
            Prefix = template.Substring(0, match.Index);
            Suffix = template.Substring(match.Index + match.Value.Length);
            Digits = match.Value == "{n}" ? 3 : match.Value.Length;
        }
        else
        {
            // Шаблон без токена: дописываем номер в конец, чтобы главы не теряли порядок.
            Prefix = template.TrimEnd() + " ";
            Suffix = string.Empty;
            Digits = 3;
        }

        HasExplicitToken = match.Success;
        _parser = new Regex(
            "^" + Regex.Escape(Prefix) + @"(\d{1,9})" + Regex.Escape(Suffix) + "$",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
    }

    public string Template { get; }
    public string Prefix { get; }
    public string Suffix { get; }
    public int Digits { get; }
    public bool HasExplicitToken { get; }

    public string Render(int number)
    {
        return Prefix + number.ToString("D" + Digits, CultureInfo.InvariantCulture) + Suffix;
    }

    public bool Matches(string nameWithoutExtension)
    {
        return !string.IsNullOrEmpty(nameWithoutExtension) && _parser.IsMatch(nameWithoutExtension);
    }

    /// <summary>Пытается вытащить номер главы из имени файла.</summary>
    public bool TryParseNumber(string nameWithoutExtension, out int number)
    {
        number = 0;
        if (string.IsNullOrEmpty(nameWithoutExtension)) return false;

        var match = _parser.Match(nameWithoutExtension);
        if (match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            number = parsed;
            return true;
        }

        // Запасной вариант: первое число в имени.
        var loose = Regex.Match(nameWithoutExtension, @"\d+");
        if (loose.Success && int.TryParse(loose.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
        {
            number = parsed;
            return true;
        }

        return false;
    }

    public static bool IsValid(string template)
    {
        return !string.IsNullOrWhiteSpace(template) && TokenPattern.IsMatch(template);
    }
}
