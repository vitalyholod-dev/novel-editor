using System.Text;
using System.Windows;
using System.Windows.Documents;

namespace NovelEditor.Core;

/// <summary>Один фрагмент строки с признаками жирного/курсива.</summary>
public readonly record struct InlineToken(string Text, bool Bold, bool Italic);

/// <summary>
/// Минимальный разбор markdown-разметки: **жирный** и *курсив*.
/// Используется и для показа в редакторе, и для экспорта в FB2.
/// </summary>
public static class MarkdownInline
{
    public const string BoldMarker = "**";
    public const string ItalicMarker = "*";

    public static List<InlineToken> Parse(string line)
    {
        var tokens = new List<InlineToken>();
        if (string.IsNullOrEmpty(line)) return tokens;
        Collect(line, false, false, tokens);
        return tokens;
    }

    private static void Collect(string text, bool bold, bool italic, List<InlineToken> output)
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
            if (text[i] == '*' && i + 1 < text.Length && text[i + 1] == '*')
            {
                int end = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                if (end > i + 1)
                {
                    Flush();
                    Collect(text.Substring(i + 2, end - i - 2), true, italic, output);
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
                    Collect(text.Substring(i + 1, end - i - 1), bold, true, output);
                    i = end + 1;
                    continue;
                }
            }

            plain.Append(text[i]);
            i++;
        }

        Flush();
    }

    /// <summary>Добавляет строку в абзац: с форматированием (markdown) или как обычный текст.</summary>
    public static void AddToParagraph(Paragraph paragraph, string line, bool parseMarkers)
    {
        if (!parseMarkers)
        {
            paragraph.Inlines.Add(new Run(line));
            return;
        }

        foreach (var token in Parse(line))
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
}
