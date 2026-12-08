using System.Text;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace NovelEditor.Core;

/// <summary>Параметры внешнего вида редактора, применимые к документу без пересборки.</summary>
public sealed record EditorAppearance(
    FontFamily FontFamily,
    double FontSize,
    double IndentDip,
    double LineSpacing,
    Brush Foreground,
    Brush Background);

/// <summary>Как собран абзац: уровень заголовка и строка текста, из которой он собран.</summary>
public sealed record ParagraphMarkup(int Level, string Line);

/// <summary>
/// Перевод текста главы в FlowDocument и обратно.
/// Одна строка текста = один абзац, поэтому текст возвращается байт-в-байт (кроме стиля переноса строки).
/// Разметка в редакторе форматируется, но её символы остаются частью текста.
/// </summary>
public static class EditorDocument
{
    /// <summary>
    /// Размер заголовков относительно обычного текста: H1 чуть крупнее, дальше по убыванию,
    /// H5 и H6 — меньше обычного шрифта.
    /// </summary>
    public static readonly double[] HeadingFontScales = { 1.25, 1.15, 1.05, 1.0, 0.9, 0.85 };

    /// <summary>Кегль строки по уровню заголовка. 0 — обычный текст.</summary>
    public static double HeadingFontSize(double baseSize, int level)
    {
        if (level < 1 || level > HeadingFontScales.Length) return baseSize;
        return baseSize * HeadingFontScales[level - 1];
    }

    public static FlowDocument Build(string text, EditorAppearance appearance, bool parseMarkdownInline)
    {
        var document = new FlowDocument
        {
            FontFamily = appearance.FontFamily,
            FontSize = appearance.FontSize,
            LineHeight = appearance.FontSize * appearance.LineSpacing,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
            Foreground = appearance.Foreground,
            Background = Brushes.Transparent,
            PagePadding = new Thickness(0),
            TextAlignment = TextAlignment.Left
        };

        var lines = TextNewline.Normalize(text).Split('\n');
        foreach (var line in lines)
        {
            var paragraph = NewParagraph(line, appearance, parseMarkdownInline);
            document.Blocks.Add(paragraph);
        }

        if (document.Blocks.Count == 0)
        {
            document.Blocks.Add(NewParagraph(string.Empty, appearance, parseMarkdownInline));
        }

        return document;
    }

    private static Paragraph NewParagraph(string line, EditorAppearance appearance, bool parseMarkdownInline)
    {
        var paragraph = new Paragraph { Margin = new Thickness(0) };
        FillParagraph(paragraph, line, appearance, parseMarkdownInline);
        return paragraph;
    }

    /// <summary>
    /// Заполняет абзац строкой текста: жирный/курсив внутри строки и уровень заголовка
    /// (жирный кегль по шкале). Символы разметки при этом остаются в тексте абзаца.
    /// </summary>
    private static void FillParagraph(Paragraph paragraph, string line, EditorAppearance appearance, bool parseMarkdownInline)
    {
        int level = parseMarkdownInline ? MarkdownInline.HeadingLevel(line) : 0;
        double fontSize = HeadingFontSize(appearance.FontSize, level);

        paragraph.Tag = new ParagraphMarkup(level, line);
        paragraph.TextIndent = appearance.IndentDip;
        paragraph.FontSize = fontSize;
        paragraph.FontWeight = level > 0 ? FontWeights.Bold : FontWeights.Normal;
        paragraph.LineHeight = level > 0
            ? Math.Max(fontSize * 1.05, fontSize * appearance.LineSpacing)
            : appearance.FontSize * appearance.LineSpacing;

        if (string.IsNullOrEmpty(line))
        {
            // Пустая строка должна занимать место, иначе «пустые абзацы» схлопнутся.
            paragraph.Inlines.Add(new Run(string.Empty));
            return;
        }

        MarkdownInline.AddToParagraph(paragraph, line, parseMarkdownInline);
    }

    /// <summary>
    /// Перерисовывает абзац по его собственному тексту. Нужно, чтобы форматирование
    /// появлялось сразу при наборе, не дожидаясь пересборки главы.
    /// </summary>
    public static void RebuildParagraph(Paragraph paragraph, string line, EditorAppearance appearance, bool parseMarkdownInline)
    {
        paragraph.Inlines.Clear();
        FillParagraph(paragraph, line, appearance, parseMarkdownInline);
    }

    /// <summary>Извлекает текст документа: ровно те символы, что в нём лежат.</summary>
    public static string Extract(FlowDocument document)
    {
        var builder = new StringBuilder();
        bool firstBlock = true;

        foreach (var block in document.Blocks)
        {
            if (!firstBlock) builder.Append('\n');
            firstBlock = false;

            switch (block)
            {
                case Paragraph paragraph:
                    AppendInlines(builder, paragraph.Inlines);
                    break;
                case System.Windows.Documents.List list:
                    AppendList(builder, list);
                    break;
                default:
                    break;
            }
        }

        return builder.ToString();
    }

    private static void AppendList(StringBuilder builder, System.Windows.Documents.List list)
    {
        bool first = true;
        foreach (ListItem item in list.ListItems)
        {
            if (!first) builder.Append('\n');
            first = false;
            builder.Append("- ");
            foreach (var block in item.Blocks)
            {
                if (block is Paragraph p) AppendInlines(builder, p.Inlines);
            }
        }
    }

    private static void AppendInlines(StringBuilder builder, InlineCollection inlines)
    {
        foreach (Inline inline in inlines)
        {
            AppendInline(builder, inline);
        }
    }

    /// <summary>Текст inline-элементов без изменений: форматирование ничего не добавляет и не убирает.</summary>
    private static void AppendInline(StringBuilder builder, Inline inline)
    {
        switch (inline)
        {
            case Run run:
                builder.Append(run.Text);
                return;
            case System.Windows.Documents.LineBreak:
                builder.Append('\n');
                return;
            case System.Windows.Documents.InlineUIContainer:
                builder.Append(' ');
                return;
            case Span span:
                foreach (var child in span.Inlines) AppendInline(builder, child);
                return;
        }
    }

    /// <summary>
    /// Текст выделенного участка. Копирование в буфер обмена получает те же символы,
    /// что видит писатель: разметка в редакторе не прячется.
    /// </summary>
    public static string ExtractRange(FlowDocument document, TextPointer start, TextPointer end)
    {
        if (start.CompareTo(end) >= 0) return string.Empty;

        var builder = new StringBuilder();
        bool firstBlock = true;

        foreach (var block in document.Blocks)
        {
            if (!Intersects(block, start, end)) continue;

            if (!firstBlock) builder.Append('\n');
            firstBlock = false;

            switch (block)
            {
                case Paragraph paragraph:
                    AppendInlinesRange(builder, paragraph.Inlines, start, end);
                    break;
                case System.Windows.Documents.List list:
                    AppendListRange(builder, list, start, end);
                    break;
            }
        }

        return builder.ToString();
    }

    private static bool Intersects(Block block, TextPointer start, TextPointer end) =>
        block.ContentEnd.CompareTo(start) > 0 && block.ContentStart.CompareTo(end) < 0;

    private static void AppendListRange(
        StringBuilder builder,
        System.Windows.Documents.List list,
        TextPointer start,
        TextPointer end)
    {
        bool first = true;

        foreach (ListItem item in list.ListItems)
        {
            if (!item.Blocks.Cast<Block>().Any(block => Intersects(block, start, end))) continue;

            if (!first) builder.Append('\n');
            first = false;
            builder.Append("- ");

            foreach (var block in item.Blocks)
            {
                if (block is Paragraph paragraph)
                {
                    AppendInlinesRange(builder, paragraph.Inlines, start, end);
                }
            }
        }
    }

    private static void AppendInlinesRange(StringBuilder builder, InlineCollection inlines, TextPointer start, TextPointer end)
    {
        foreach (var inline in inlines)
        {
            AppendInlineRange(builder, inline, start, end);
        }
    }

    private static void AppendInlineRange(StringBuilder builder, Inline inline, TextPointer start, TextPointer end)
    {
        switch (inline)
        {
            case Run run:
                var text = ClipRunText(run, start, end);
                if (text.Length > 0) builder.Append(text);
                return;
            case System.Windows.Documents.LineBreak:
                builder.Append('\n');
                return;
            case Span span:
                foreach (var child in span.Inlines) AppendInlineRange(builder, child, start, end);
                return;
        }
    }

    private static string ClipRunText(Run run, TextPointer start, TextPointer end)
    {
        var text = run.Text;
        if (string.IsNullOrEmpty(text)) return string.Empty;

        int cutFront = run.ContentStart.CompareTo(start) < 0 ? LengthBetween(run.ContentStart, start) : 0;
        int cutBack = run.ContentEnd.CompareTo(end) > 0 ? LengthBetween(end, run.ContentEnd) : 0;

        if (cutFront + cutBack >= text.Length) return string.Empty;
        return text.Substring(cutFront, text.Length - cutFront - cutBack);
    }

    private static int LengthBetween(TextPointer from, TextPointer to)
    {
        if (from.CompareTo(to) >= 0) return 0;
        return (new TextRange(from, to).Text ?? string.Empty).Length;
    }

    /// <summary>Меняет шрифт, межстрочный интервал, отступ и кегль заголовков без пересборки текста.</summary>
    public static void ApplyAppearance(FlowDocument document, EditorAppearance appearance, bool parseMarkdownInline)
    {
        document.FontFamily = appearance.FontFamily;
        document.FontSize = appearance.FontSize;
        document.LineHeight = appearance.FontSize * appearance.LineSpacing;
        document.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        document.Foreground = appearance.Foreground;

        // Перечисляем снимок абзацев, а не живой Blocks: смену формата абзаца RichTextBox
        // может обработать собственным TextChanged, и тот вправе добавить или убрать блок —
        // по живому перечислению такое падает («Семейство изменено…»).
        foreach (var block in document.Blocks.ToArray())
        {
            if (block is not Paragraph paragraph) continue;

            // уровень заголовка сохранён в абзаце, поэтому его кегль пересчитывается вместе с базовым
            int level = parseMarkdownInline && paragraph.Tag is ParagraphMarkup markup ? markup.Level : 0;
            double fontSize = HeadingFontSize(appearance.FontSize, level);

            paragraph.TextIndent = appearance.IndentDip;
            paragraph.FontSize = fontSize;
            paragraph.FontWeight = level > 0 ? FontWeights.Bold : FontWeights.Normal;
            paragraph.LineHeight = level > 0
                ? Math.Max(fontSize * 1.05, fontSize * appearance.LineSpacing)
                : appearance.FontSize * appearance.LineSpacing;
        }
    }

    /// <summary>Как редактор рисует строку: кегль и жирность. Нужно, чтобы страницы считались по настоящему виду текста.</summary>
    public static LineStyle LineStyle(string line, EditorAppearance appearance, bool parseMarkdownInline)
    {
        int level = parseMarkdownInline ? MarkdownInline.HeadingLevel(line) : 0;
        return new LineStyle(HeadingFontSize(appearance.FontSize, level), level > 0);
    }
}
