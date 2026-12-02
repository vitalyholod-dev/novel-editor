using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NovelEditor.Core;

public static class Metrics
{
    public const double DipPerMm = 96.0 / 25.4;

    public static double MmToDip(double millimeters) => millimeters * DipPerMm;

    public static double DipToMm(double dip) => dip / DipPerMm;

    /// <summary>
    /// Ширина поля ввода: доля ширины монитора (по умолчанию 1/4), с разумными границами.
    /// </summary>
    public static double EditorWidthDip(MonitorHelper.MonitorRect monitor, double dpiScale, double percent)
    {
        double monitorWidthDip = monitor.Width / Math.Max(0.25, dpiScale);
        double target = monitorWidthDip * Math.Clamp(percent, 0.10, 0.90);
        double max = Math.Max(320, monitorWidthDip - 80);
        return Math.Clamp(target, 320, max);
    }

    /// <summary>Отступ первой строки абзаца в DIP: ширина символа «0» умноженная на число знаков.</summary>
    public static double ParagraphIndentDip(FontFamily family, double fontSize, double indentChars, double pixelsPerDip)
    {
        if (indentChars <= 0) return 0;

        try
        {
            var typeface = new Typeface(family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            var probe = new FormattedText(
                new string('0', 10),
                CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,
                typeface,
                fontSize,
                Brushes.Black,
                pixelsPerDip);

            if (probe.Width <= 1) return fontSize * 0.5 * indentChars;
            return probe.Width / 10.0 * indentChars;
        }
        catch (Exception)
        {
            return fontSize * 0.5 * indentChars;
        }
    }

    public static double GetDpiScale(Visual visual)
    {
        try
        {
            return VisualTreeHelper.GetDpi(visual).PixelsPerDip;
        }
        catch (Exception)
        {
            return 1.0;
        }
    }
}
