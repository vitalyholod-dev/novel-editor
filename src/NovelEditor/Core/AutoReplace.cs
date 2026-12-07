using System.Text;

namespace NovelEditor.Core;

/// <summary>Одно правило автозамены: текст «из» → текст «в», правило можно выключить.</summary>
public sealed class AutoReplaceRule
{
    public string From { get; set; } = string.Empty;
    public string To { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;

    public AutoReplaceRule() { }

    public AutoReplaceRule(string from, string to, bool enabled = true)
    {
        From = from;
        To = to;
        Enabled = enabled;
    }
}

/// <summary>
/// Автозамена символов при вводе — как в Google Docs и MS Word: «-- » превращается в «— »,
/// «...» в «…», a прямая кавычка в парную. Правила пользователь ведёт сам в окне «Замены».
/// Замена выполняется только в момент ввода (или вставки) и только в абзаце с курсором:
/// уже записанный файл при открытии книги не переписывается.
/// </summary>
public static class AutoReplace
{
    private const int MaxRuleTextLength = 80;
    private const int MaxRules = 200;

    /// <summary>После этих символов кавычка открывается. Точка, запятая и вопросительный знак тут не нужны:
    /// они чаще стоят перед закрывающей кавычкой («сказал «привет.»»).</summary>
    private static readonly char[] OpeningContext =
    {
        ' ', '\t', '\n', '\r', '\u00A0', '(', '[', '{', '«', '„', '“',
        '—', '–', '-', ':', ';'
    };

    /// <summary>Правила по умолчанию — то, что делают Google Docs и MS Word.</summary>
    public static List<AutoReplaceRule> DefaultRules() => new()
    {
        new AutoReplaceRule("-- ", "\u2014 "),
        new AutoReplaceRule("--", "\u2014"),
        new AutoReplaceRule("...", "\u2026"),
        new AutoReplaceRule("(c)", "\u00A9"),
        new AutoReplaceRule("(r)", "\u00AE"),
        new AutoReplaceRule("(tm)", "\u2122")
    };

    /// <summary>Правила, которые действительно работают: включённые, с непустым «из», самые длинные первыми.</summary>
    public static List<AutoReplaceRule> ActiveRules(IReadOnlyList<AutoReplaceRule>? rules)
    {
        if (rules is null) return new List<AutoReplaceRule>();

        return rules
            .Where(rule => rule is not null && rule.Enabled && !string.IsNullOrEmpty(rule.From))
            .OrderByDescending(rule => rule.From.Length)
            .ThenBy(rule => rule.From, StringComparer.Ordinal)
            .ToList();
    }

    public static void Normalize(List<AutoReplaceRule>? rules)
    {
        if (rules is null) return;

        rules.RemoveAll(rule => rule is null);

        foreach (var rule in rules)
        {
            rule.From = Clean(rule.From);
            rule.To = Clean(rule.To);
        }

        rules.RemoveAll(rule => rule.From.Length == 0);

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        rules.RemoveAll(rule => rule.From.Length > MaxRuleTextLength || !seen.Add(rule.From));

        while (rules.Count > MaxRules) rules.RemoveAt(rules.Count - 1);
    }

    /// <summary>Перевод строк правилу не нужен: правило работает внутри одной строки.</summary>
    private static string Clean(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
    }

    /// <summary>Замена во всём тексте (проверки, применение к выделенному фрагменту).</summary>
    public static string Apply(string text, IReadOnlyList<AutoReplaceRule>? rules, bool smartQuotes)
        => Replace(text, rules, smartQuotes, -1, out _);

    public static string Apply(string text, bool smartQuotes) => Apply(text, DefaultRules(), smartQuotes);

    /// <summary>Замена с переносом курсора: если каретка попала внутрь заменённого куска, она встаёт в его конец.</summary>
    public static (string Text, int Caret) ApplyWithCaret(
        string text, IReadOnlyList<AutoReplaceRule>? rules, bool smartQuotes, int caret)
    {
        var text2 = Replace(text, rules, smartQuotes, caret, out var mapped);
        return (text2, mapped);
    }

    public static bool Changes(string text, IReadOnlyList<AutoReplaceRule>? rules, bool smartQuotes)
        => Apply(text, rules, smartQuotes) != text;

    private static string Replace(
        string text, IReadOnlyList<AutoReplaceRule>? rules, bool smartQuotes, int caret, out int newCaret)
    {
        newCaret = caret;
        if (string.IsNullOrEmpty(text)) return text ?? string.Empty;

        var active = ActiveRules(rules);
        if (active.Count == 0 && !smartQuotes) return text;

        var builder = new StringBuilder(text.Length + 8);
        int mapped = -1;
        int index = 0;

        while (index < text.Length)
        {
            string replacement;
            int consumed;

            var rule = MatchRule(text, index, active);
            if (rule is not null)
            {
                replacement = rule.To;
                consumed = rule.From.Length;
            }
            else if (smartQuotes && IsStraightQuote(text[index]))
            {
                replacement = QuoteFor(text, index);
                consumed = 1;
            }
            else
            {
                replacement = text[index].ToString();
                consumed = 1;
            }

            int start = builder.Length;
            builder.Append(replacement);

            // Каретка обычно стоит ровно после того, что пользователь набрал, то есть на границе
            // заменённого куска: тогда она встаёт в конец нового куска, а не улетает в конец абзаца.
            if (mapped < 0 && caret >= index && caret <= index + consumed)
            {
                int offset = caret == index + consumed
                    ? replacement.Length
                    : Math.Min(caret - index, replacement.Length);
                mapped = start + offset;
            }

            index += consumed;
        }

        if (mapped < 0) mapped = builder.Length;
        newCaret = caret < 0 ? -1 : mapped;

        return builder.ToString();
    }

    private static AutoReplaceRule? MatchRule(string text, int index, List<AutoReplaceRule> active)
    {
        foreach (var rule in active)
        {
            if (MatchesAt(text, index, rule.From)) return rule;
        }

        return null;
    }

    private static bool MatchesAt(string text, int index, string needle)
    {
        if (needle.Length > text.Length - index) return false;

        for (int offset = 0; offset < needle.Length; offset++)
        {
            if (char.ToUpperInvariant(text[index + offset]) != char.ToUpperInvariant(needle[offset])) return false;
        }

        return true;
    }

    private static bool IsStraightQuote(char value) => value == '"' || value == '\'';

    /// <summary>Открывающая или закрывающая кавычка по соседнему символу: пробел/начало строки — открываем.</summary>
    private static string QuoteFor(string text, int index)
    {
        char previous = index > 0 ? text[index - 1] : '\0';
        bool opening = previous == '\0' || char.IsWhiteSpace(previous) || OpeningContext.Contains(previous);

        var (open, close) = QuotePair(Loc.Language);
        return text[index] == '"' ? (opening ? open : close) : opening ? "\u2018" : "\u2019";
    }

    /// <summary>Парные кавычки по языку интерфейса: английские «лапки» или «ёлочки» для uk/ru.</summary>
    public static (string Open, string Close) QuotePair(AppLanguage language) => language switch
    {
        AppLanguage.Ukrainian or AppLanguage.Russian => ("\u00AB", "\u00BB"),
        _ => ("\u201C", "\u201D")
    };

    /// <summary>Вид правила для подсказки: пробелы показаны точкой, чтобы их было видно.</summary>
    public static string Preview(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;

        var builder = new StringBuilder(value.Length + 4);
        foreach (char c in value)
        {
            builder.Append(c switch
            {
                ' ' => "\u00B7",
                '\t' => "\u21E5",
                '\u00A0' => "\u00B7",
                _ => c.ToString()
            });
        }

        return builder.ToString();
    }

    public static string Describe(AutoReplaceRule rule)
        => Loc.T("Replacements.RulePreview", Preview(rule.From), Preview(rule.To));

    public static int CountEnabled(IReadOnlyList<AutoReplaceRule>? rules)
        => rules is null ? 0 : rules.Count(rule => rule is not null && rule.Enabled && rule.From.Length > 0);
}
