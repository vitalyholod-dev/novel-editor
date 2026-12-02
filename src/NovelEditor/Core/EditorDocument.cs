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

/// <summary>
/// Перевод текста главы в FlowDocument и обратно.
/// Одна строка текста = один абзац, поэтому текст возвращается байт-в-байт (кроме стиля переноса строки).
/// </summary>
public static class EditorDocument
{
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
            var paragraph = NewParagraph(line, appearance);
            MarkdownInline.AddToParagraph(paragraph, line, parseMarkdownInline);
            document.Blocks.Add(paragraph);
        }

        if (document.Blocks.Count == 0)
        {
            document.Blocks.Add(NewParagraph(string.Empty, appearance));
        }

        return document;
    }

    private static Paragraph NewParagraph(string line, EditorAppearance appearance)
    {
        var paragraph = new Paragraph
        {
            TextIndent = appearance.IndentDip,
            LineHeight = appearance.FontSize * appearance.LineSpacing,
            Margin = new Thickness(0)
        };

        if (string.IsNullOrEmpty(line))
        {
            // Пустая строка должна занимать место, иначе «пустые абзацы» схлопнутся.
            paragraph.Inlines.Add(new Run(string.Empty));
        }

        return paragraph;
    }

    /// <summary>Извлекает текст документа. emitMarkers=true — оформляет жирный/курсив маркерами markdown.</summary>
    public static string Extract(FlowDocument document, bool emitMarkers)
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
                    AppendInlines(builder, paragraph.Inlines, emitMarkers);
                    break;
                case System.Windows.Documents.List list:
                    AppendList(builder, list, emitMarkers);
                    break;
                default:
                    break;
            }
        }

        return builder.ToString();
    }

    private static void AppendList(StringBuilder builder, System.Windows.Documents.List list, bool emitMarkers)
    {
        bool first = true;
        foreach (ListItem item in list.ListItems)
        {
            if (!first) builder.Append('\n');
            first = false;
            builder.Append("- ");
            foreach (var block in item.Blocks)
            {
                if (block is Paragraph p) AppendInlines(builder, p.Inlines, emitMarkers);
            }
        }
    }

    private static void AppendInlines(StringBuilder builder, InlineCollection inlines, bool emitMarkers)
    {
        foreach (Inline inline in inlines)
        {
            AppendInline(builder, inline, emitMarkers, false, false);
        }
    }

    private static void AppendInline(StringBuilder builder, Inline inline, bool emitMarkers, bool bold, bool italic)
    {
        switch (inline)
        {
            case Bold boldInline:
                foreach (var child in boldInline.Inlines) AppendInline(builder, child, emitMarkers, true, italic);
                return;
            case Italic italicInline:
                foreach (var child in italicInline.Inlines) AppendInline(builder, child, emitMarkers, bold, true);
                return;
            case Underline underlineInline:
                foreach (var child in underlineInline.Inlines) AppendInline(builder, child, emitMarkers, bold, italic);
                return;
            case Span span:
                foreach (var child in span.Inlines) AppendInline(builder, child, emitMarkers, bold, italic);
                return;
            case Run run:
                bool isBold = bold || run.FontWeight == FontWeights.Bold;
                bool isItalic = italic || run.FontStyle == FontStyles.Italic;
                EmitText(builder, run.Text, emitMarkers, isBold, isItalic);
                return;
            case System.Windows.Documents.LineBreak:
                builder.Append('\n');
                return;
            case System.Windows.Documents.InlineUIContainer:
                builder.Append(' ');
                return;
        }
    }

    private static void EmitText(StringBuilder builder, string text, bool emitMarkers, bool bold, bool italic)
    {
        if (string.IsNullOrEmpty(text)) return;

        if (!emitMarkers || (!bold && !italic))
        {
            builder.Append(text);
            return;
        }

        if (bold) builder.Append(MarkdownInline.BoldMarker);
        if (italic) builder.Append(MarkdownInline.ItalicMarker);
        builder.Append(text);
        if (italic) builder.Append(MarkdownInline.ItalicMarker);
        if (bold) builder.Append(MarkdownInline.BoldMarker);
    }

    /// <summary>
    /// Текст выделенного участка. Нужно, чтобы копирование в буфер обмена работало
    /// с markdown-текстом (с маркерами), а не с форматированным представлением редактора.
    /// </summary>
    public static string ExtractRange(FlowDocument document, TextPointer start, TextPointer end, bool emitMarkers)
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
                    AppendInlinesRange(builder, paragraph.Inlines, emitMarkers, start, end, false, false);
                    break;
                case System.Windows.Documents.List list:
                    AppendListRange(builder, list, emitMarkers, start, end);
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
        bool emitMarkers,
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
                    AppendInlinesRange(builder, paragraph.Inlines, emitMarkers, start, end, false, false);
                }
            }
        }
    }

    private static void AppendInlinesRange(
        StringBuilder builder,
        InlineCollection inlines,
        bool emitMarkers,
        TextPointer start,
        TextPointer end,
        bool bold,
        bool italic)
    {
        foreach (var inline in inlines)
        {
            AppendInlineRange(builder, inline, emitMarkers, bold, italic, start, end);
        }
    }

    private static void AppendInlineRange(
        StringBuilder builder,
        Inline inline,
        bool emitMarkers,
        bool bold,
        bool italic,
        TextPointer start,
        TextPointer end)
    {
        switch (inline)
        {
            case Bold boldInline:
                AppendInlinesRange(builder, boldInline.Inlines, emitMarkers, start, end, true, italic);
                return;
            case Italic italicInline:
                AppendInlinesRange(builder, italicInline.Inlines, emitMarkers, start, end, bold, true);
                return;
            case Underline underlineInline:
                AppendInlinesRange(builder, underlineInline.Inlines, emitMarkers, start, end, bold, italic);
                return;
            case Span span:
                AppendInlinesRange(builder, span.Inlines, emitMarkers, start, end, bold, italic);
                return;
            case Run run:
                var text = ClipRunText(run, start, end);
                if (text.Length == 0) return;

                bool isBold = bold || run.FontWeight == FontWeights.Bold;
                bool isItalic = italic || run.FontStyle == FontStyles.Italic;
                EmitText(builder, text, emitMarkers, isBold, isItalic);
                return;
            case System.Windows.Documents.LineBreak:
                builder.Append('\n');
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

    /// <summary>Меняет шрифт, межстрочный интервал и отступ абзаца без пересборки текста.</summary>
    public static void ApplyAppearance(FlowDocument document, EditorAppearance appearance)
    {
        document.FontFamily = appearance.FontFamily;
        document.FontSize = appearance.FontSize;
        document.LineHeight = appearance.FontSize * appearance.LineSpacing;
        document.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        document.Foreground = appearance.Foreground;

        foreach (var block in document.Blocks)
        {
            if (block is Paragraph paragraph)
            {
                paragraph.TextIndent = appearance.IndentDip;
                paragraph.LineHeight = appearance.FontSize * appearance.LineSpacing;
            }
        }
    }
}
