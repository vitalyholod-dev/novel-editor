using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Documents;

namespace NovelEditor.Core;

/// <summary>Один фрагмент строки с признаками жирного/курсива.</summary>
public readonly record struct InlineToken(string Text, bool Bold, bool Italic);

/// <summary>Вид списка: маркированный (-, *, +) или нумерованный (1., 1)).</summary>
public enum ListKind
{
    Bullet,
    Numbered
}

/// <summary>
/// Строка-элемент списка: вид, номер (0 для маркированных), ширина ведущего отступа в колонках
/// и текст без маркера.
/// </summary>
public readonly record struct ListMarker(ListKind Kind, int Number, int Indent, string Text);

/// <summary>
/// Минимальный разбор markdown-разметки: **жирный**, *курсив* и ***жирный курсив***.
/// Используется и для показа в редакторе, и для экспорта в FB2.
/// </summary>
public static class MarkdownInline
{
    public const string BoldMarker = "**";
    public const string ItalicMarker = "*";

    /// <summary>Жирный и курсив сразу: «***текст***».</summary>
    public const string BoldItalicMarker = "***";

    public static List<InlineToken> Parse(string line)
    {
        var tokens = new List<InlineToken>();
        if (string.IsNullOrEmpty(line)) return tokens;
        Collect(line, false, false, tokens, keepMarkers: false);
        return tokens;
    }

    /// <summary>
    /// Тот же разбор, но символы разметки остаются отдельными частями строки:
    /// редактор показывает и форматирование, и сами символы «**» и «*».
    /// </summary>
    public static List<InlineToken> ParseKeepingMarkers(string line)
    {
        var tokens = new List<InlineToken>();
        if (string.IsNullOrEmpty(line)) return tokens;
        Collect(line, false, false, tokens, keepMarkers: true);
        return tokens;
    }

    private static void Collect(string text, bool bold, bool italic, List<InlineToken> output, bool keepMarkers)
    {
        var plain = new StringBuilder();

        void Flush()
        {
            if (plain.Length > 0)
            {
                output.Add(new InlineToken(plain.ToString(), bold, italic));
                plain.Clear();
            }
        }

        int i = 0;
        while (i < text.Length)
        {
            // «***текст***» — жирный и курсив сразу. Без этого случая тройная звёздочка
            // разобралась бы как жирный с осиротевшей звёздочкой внутри.
            if (text[i] == '*' && i + 2 < text.Length && text[i + 1] == '*' && text[i + 2] == '*')
            {
                int end = text.IndexOf("***", i + 3, StringComparison.Ordinal);
                if (end > i + 2)
                {
                    Flush();
                    if (keepMarkers) output.Add(new InlineToken(BoldItalicMarker, bold, italic));
                    Collect(text.Substring(i + 3, end - i - 3), true, true, output, keepMarkers);
                    if (keepMarkers) output.Add(new InlineToken(BoldItalicMarker, bold, italic));
                    i = end + 3;
                    continue;
                }
            }

            if (text[i] == '*' && i + 1 < text.Length && text[i + 1] == '*')
            {
                int end = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                if (end > i + 1)
                {
                    Flush();
                    if (keepMarkers) output.Add(new InlineToken(BoldMarker, bold, italic));
                    Collect(text.Substring(i + 2, end - i - 2), true, italic, output, keepMarkers);
                    if (keepMarkers) output.Add(new InlineToken(BoldMarker, bold, italic));
                    i = end + 2;
                    continue;
                }
            }

            if (text[i] == '*')
            {
                int end = text.IndexOf('*', i + 1);
                if (end > i + 1)
                {
                    Flush();
                    if (keepMarkers) output.Add(new InlineToken(ItalicMarker, bold, italic));
                    Collect(text.Substring(i + 1, end - i - 1), bold, true, output, keepMarkers);
                    if (keepMarkers) output.Add(new InlineToken(ItalicMarker, bold, italic));
                    i = end + 1;
                    continue;
                }
            }

            plain.Append(text[i]);
            i++;
        }

        Flush();
    }

    /// <summary>
    /// Добавляет строку в абзац: с форматированием (markdown) или как обычный текст.
    /// При форматировании символы разметки остаются в абзаце — их не нужно ни прятать,
    /// ни восстанавливать при сохранении.
    /// </summary>
    public static void AddToParagraph(Paragraph paragraph, string line, bool parseMarkers)
    {
        if (!parseMarkers)
        {
            paragraph.Inlines.Add(new Run(line));
            return;
        }

        foreach (var token in ParseKeepingMarkers(line))
        {
            Inline inline = new Run(token.Text);
            if (token.Italic) inline = new Italic(inline);
            if (token.Bold) inline = new Bold(inline);
            paragraph.Inlines.Add(inline);
        }
    }

    /// <summary>Уровень заголовка markdown (#, ##, ...). 0 — не заголовок.</summary>
    public static int HeadingLevel(string line)
    {
        if (string.IsNullOrEmpty(line)) return 0;
        int level = 0;
        while (level < line.Length && line[level] == '#' && level < 6) level++;
        if (level == 0) return 0;
        if (level >= line.Length) return 0;
        if (line[level] != ' ' && line[level] != '\t') return 0;
        return level;
    }

    public static string HeadingText(string line, int level) => line.Substring(level).Trim();

    /// <summary>Признаки маркера элемента списка.</summary>
    private static readonly char[] BulletMarkers = { '-', '*', '+' };
    private static readonly char[] OrderedMarkers = { '.', ')' };

    /// <summary>Ширина ведущего отступа строки в колонках: пробел — 1, табуляция — 4.</summary>
    public static int IndentWidth(string line)
    {
        if (string.IsNullOrEmpty(line)) return 0;

        int width = 0;
        foreach (var c in line)
        {
            if (c == ' ') width++;
            else if (c == '\t') width += 4;
            else break;
        }

        return width;
    }

    /// <summary>
    /// Распознаёт строку-пункт списка: «- текст», «* текст», «+ текст», «1. текст», «1) текст».
    /// Маркер обязан стоять в начале строки (после отступа) и отделяться пробелом, поэтому
    /// «*курсив* в начале» списком не считается.
    /// </summary>
    public static bool TryListMarker(string line, out ListMarker marker)
    {
        marker = default;
        if (string.IsNullOrEmpty(line)) return false;

        int indent = IndentWidth(line);
        int i = indent;
        if (i >= line.Length) return false;

        if (Array.IndexOf(BulletMarkers, line[i]) >= 0 && DelimiterFollows(line, i + 1))
        {
            var text = line.Substring(i + 1).TrimStart();
            if (text.Length == 0) return false;

            marker = new ListMarker(ListKind.Bullet, 0, indent, text);
            return true;
        }

        int digitsStart = i;
        while (i < line.Length && char.IsDigit(line[i])) i++;
        int digits = i - digitsStart;

        if (digits == 0 || digits > 9) return false;
        if (i >= line.Length || Array.IndexOf(OrderedMarkers, line[i]) < 0) return false;
        if (!DelimiterFollows(line, i + 1)) return false;

        var content = line.Substring(i + 1).TrimStart();
        if (content.Length == 0) return false;

        if (!int.TryParse(line.Substring(digitsStart, digits), NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            return false;

        marker = new ListMarker(ListKind.Numbered, number, indent, content);
        return true;
    }

    private static bool DelimiterFollows(string line, int index) =>
        index < line.Length && (line[index] == ' ' || line[index] == '\t');
}
