using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NovelEditor.Core;

public sealed record PageSlice(int Start, int End)
{
    public int Length => End - Start;
}

/// <summary>Как строка выглядит в редакторе: кегль и жирность. У заголовков markdown они больше обычного текста.</summary>
public readonly record struct LineStyle(double FontSize, bool Bold);

public sealed class PageBreakResult
{
    public List<PageSlice> Pages { get; } = new();
    public int LinesPerPage { get; init; }
    public double LineHeightDip { get; init; }
    public double ContentWidthDip { get; init; }
    public double ContentHeightDip { get; init; }

    public int PageIndexAt(int caretIndex)
    {
        for (int i = 0; i < Pages.Count; i++)
        {
            if (caretIndex >= Pages[i].Start && caretIndex < Pages[i].End) return i;
        }

        return Pages.Count == 0 ? 0 : Pages.Count - 1;
    }
}

/// <summary>
/// Разбивка текста главы на страницы. Границы считаются по реальным метрикам шрифта,
/// при этом строка исходного текста никогда не разрывается между страницами.
/// </summary>
public static class PageBreaker
{
    public static PageBreakResult Break(
        string normalizedText,
        FontFamily fontFamily,
        double fontSize,
        double indentDip,
        double lineSpacing,
        double contentWidthDip,
        double contentHeightDip,
        double pixelsPerDip,
        Func<string, LineStyle>? lineStyle = null)
    {
        var typeface = SafeTypeface(fontFamily);
        var boldTypeface = SafeTypeface(fontFamily, FontWeights.Bold);
        double lineHeight = Math.Max(fontSize * 1.05, fontSize * lineSpacing);
        int linesPerPage = Math.Max(1, (int)Math.Floor(contentHeightDip / lineHeight));

        var result = new PageBreakResult
        {
            LinesPerPage = linesPerPage,
            LineHeightDip = lineHeight,
            ContentWidthDip = contentWidthDip,
            ContentHeightDip = contentHeightDip
        };

        var lines = normalizedText.Split('\n');
        var ranges = new List<(int Start, int End, double Units)>(lines.Length);
        int position = 0;

        foreach (var line in lines)
        {
            int start = position;
            int end = start + line.Length;

            var style = lineStyle?.Invoke(line) ?? new LineStyle(fontSize, false);
            double size = style.FontSize > 0 ? style.FontSize : fontSize;
            int visual = CountVisualLines(
                line,
                style.Bold ? boldTypeface : typeface,
                size,
                contentWidthDip,
                indentDip,
                pixelsPerDip);

            // крупная строка стоит больше места по высоте, поэтому она считается долями строки
            ranges.Add((start, end, visual * (size / Math.Max(1.0, fontSize))));

            // символ перевода строки остаётся «между» страницами и не попадает ни в один срез
            position = end + (end < normalizedText.Length ? 1 : 0);
        }

        int firstLineOfPage = 0;
        double unitsInPage = 0;

        for (int i = 0; i < ranges.Count; i++)
        {
            var range = ranges[i];

            if (unitsInPage > 0 && unitsInPage + range.Units > linesPerPage)
            {
                result.Pages.Add(new PageSlice(ranges[firstLineOfPage].Start, ranges[i - 1].End));
                firstLineOfPage = i;
                unitsInPage = 0;
            }

            unitsInPage += range.Units;
        }

        if (ranges.Count > 0)
        {
            result.Pages.Add(new PageSlice(ranges[firstLineOfPage].Start, ranges[ranges.Count - 1].End));
        }
        else
        {
            result.Pages.Add(new PageSlice(0, 0));
        }

        return result;
    }

    public static int CountVisualLines(
        string line,
        Typeface typeface,
        double fontSize,
        double contentWidthDip,
        double indentDip,
        double pixelsPerDip)
    {
        if (line.Length == 0) return 1;

        int count = 0;
        int consumed = 0;
        double width = Math.Max(40, contentWidthDip);

        while (consumed < line.Length && count < 4000)
        {
            double available = count == 0 ? Math.Max(40, width - indentDip) : width;
            int taken = LongestFittingPrefix(line, consumed, available, typeface, fontSize, pixelsPerDip);
            consumed += Math.Max(1, taken);
            count++;
        }

        return Math.Max(1, count);
    }

    /// <summary>Самая длинная часть строки, которая помещается в заданную ширину (с разрывом по слову).</summary>
    private static int LongestFittingPrefix(
        string line,
        int from,
        double availableWidth,
        Typeface typeface,
        double fontSize,
        double pixelsPerDip)
    {
        int remaining = line.Length - from;

        if (MeasureWidth(line, from, remaining, typeface, fontSize, pixelsPerDip) <= availableWidth) return remaining;

        int low = 1;
        int high = remaining;
        int best = 1;

        while (low <= high)
        {
            int middle = (low + high) / 2;

            if (MeasureWidth(line, from, middle, typeface, fontSize, pixelsPerDip) <= availableWidth)
            {
                best = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        // перенос по слову: режем после последнего пробела внутри помещающейся части
        int breakAt = line.LastIndexOf(' ', from + best - 1, Math.Min(best, Math.Max(1, line.Length - from)));
        if (breakAt > from) best = breakAt - from + 1;

        return best;
    }

    private static double MeasureWidth(
        string line,
        int from,
        int length,
        Typeface typeface,
        double fontSize,
        double pixelsPerDip)
    {
        try
        {
            var text = new FormattedText(
                line.Substring(from, length),
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                typeface,
                fontSize,
                Brushes.Black,
                pixelsPerDip);

            return text.WidthIncludingTrailingWhitespace;
        }
        catch (Exception)
        {
            // грубая оценка на случай проблем со шрифтом
            return length * Math.Max(1.0, fontSize * 0.55);
        }
    }

    public static Typeface SafeTypeface(FontFamily fontFamily) => SafeTypeface(fontFamily, FontWeights.Normal);

    public static Typeface SafeTypeface(FontFamily fontFamily, FontWeight weight)
    {
        try
        {
            return new Typeface(fontFamily, FontStyles.Normal, weight, FontStretches.Normal);
        }
        catch (Exception)
        {
            return new Typeface("Segoe UI");
        }
    }
}
