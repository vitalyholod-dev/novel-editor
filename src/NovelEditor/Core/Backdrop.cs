using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NovelEditor.Core;

/// <summary>
/// Фон редактора: цвет, картинка и её прозрачность.
/// Рисунок по умолчанию — заросли бамбука в правом нижнем углу, нарисованные вектором
/// в оттенок фона (темнее), поэтому подходят к любому выбранному цвету фона.
/// </summary>
public static class Backdrop
{
    /// <summary>Значение настройки «картинка в фоне», означающее рисунок по умолчанию.</summary>
    public const string DefaultImageToken = "default";

    public const double ArtWidth = 470;
    public const double ArtHeight = 560;

    public static bool IsDefaultToken(string? value) =>
        string.Equals((value ?? string.Empty).Trim(), DefaultImageToken, StringComparison.OrdinalIgnoreCase);

    public static bool IsEmpty(string? value) => string.IsNullOrWhiteSpace(value);

    /// <summary>Тот же цвет, но темнее: factor &lt; 1 затемняет, &gt; 1 осветляет.</summary>
    public static Color Darken(Color color, double factor)
    {
        factor = Math.Clamp(factor, 0.05, 2.0);

        byte Channel(double value) => (byte)Math.Clamp(Math.Round(value * factor), 0, 255);

        return Color.FromArgb(color.A, Channel(color.R), Channel(color.G), Channel(color.B));
    }

    public static Color ParseColor(string? hex, Color fallback)
    {
        try
        {
            var value = ColorConverter.ConvertFromString((hex ?? string.Empty).Trim());
            return value is Color color ? color : fallback;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    public static bool LooksLikeColor(string? text)
    {
        text = (text ?? string.Empty).Trim();
        if (text.Length is not (4 or 5 or 7 or 9)) return false;
        if (text[0] != '#') return false;
        return text.Skip(1).All(Uri.IsHexDigit);
    }

    // ------------------------------------------------------------------ картинка пользователя

    /// <summary>Читает файл картинки так, чтобы не держать его заблокированным.</summary>
    public static ImageSource? LoadImage(string? path)
    {
        try
        {
            if (IsEmpty(path) || IsDefaultToken(path)) return null;
            if (!File.Exists(path)) return null;

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
            bitmap.UriSource = new Uri(Path.GetFullPath(path), UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();

            return bitmap;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ рисунок по умолчанию

    /// <summary>Заросли бамбука: стебли с коленцами и листья, в двух оттенках глубины.</summary>
    public static DrawingImage CreateDefaultArt(Color background)
    {
        var deep = new SolidColorBrush(Darken(background, 0.46));
        var mid = new SolidColorBrush(Darken(background, 0.60));
        var soft = new SolidColorBrush(Darken(background, 0.74));
        var ring = new SolidColorBrush(Darken(background, 0.36));

        deep.Freeze();
        mid.Freeze();
        soft.Freeze();
        ring.Freeze();

        var stalksDeep = new List<Geometry>();
        var stalksMid = new List<Geometry>();
        var stalksSoft = new List<Geometry>();
        var leaves = new List<Geometry>();
        var rings = new List<Geometry>();

        foreach (var culm in Culms)
        {
            var bucket = culm.Tone switch
            {
                0 => stalksDeep,
                1 => stalksMid,
                _ => stalksSoft
            };

            bucket.Add(Stalk(culm.X, culm.Top, culm.Width, culm.Lean));

            for (int i = 0; i < LeafCount; i++)
            {
                double t = 0.12 + i * 0.22;
                double y = culm.Top + (ArtHeight - culm.Top) * t;
                double lean = culm.Lean * (1.0 - t);
                double side = (culm.Index + i) % 2 == 0 ? -1 : 1;

                // листья смотрят вверх и в стороны от стебля
                double angle = side > 0 ? -22.0 - (i * 13.0) : 198.0 + (i * 11.0);
                double length = 70.0 + 22.0 * ((culm.Index * 2 + i * 3) % 4);
                double width = 16.0 + 6.0 * ((culm.Index + i) % 3);

                leaves.Add(Leaf(culm.X + lean, y, angle, length, width));
            }

            foreach (var ringY in NodePositions(culm.Top, culm.Width)) rings.Add(NodeRing(culm.X, culm.Top, culm.Width, culm.Lean, ringY));
        }

        // нижняя поросль: короткие листья у земли, чтобы край не был «голым»
        for (int i = 0; i < GroundLeaves.Length; i++)
        {
            var sprout = GroundLeaves[i];
            leaves.Add(Leaf(sprout.X, ArtHeight - sprout.Lift, sprout.Angle, sprout.Length, sprout.Width));
        }

        var group = new DrawingGroup();

        AddFill(group, soft, stalksSoft);
        AddFill(group, mid, stalksMid);
        AddFill(group, deep, stalksDeep);
        AddFill(group, mid, leaves);
        AddFill(group, ring, rings);

        var image = new DrawingImage(group);
        image.Freeze();
        return image;
    }

    private static void AddFill(DrawingGroup group, Brush brush, List<Geometry> geometries)
    {
        if (geometries.Count == 0) return;

        var merged = new GeometryGroup { FillRule = FillRule.Nonzero };
        foreach (var geometry in geometries) merged.Children.Add(geometry);
        merged.Freeze();

        group.Children.Add(new GeometryDrawing(brush, null, merged));
    }

    private static Geometry Stalk(double x, double top, double width, double lean)
    {
        double topWidth = width * 0.78;

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(new Point(x - width / 2, ArtHeight), true, true);
            context.LineTo(new Point(x - topWidth / 2 + lean, top), true, false);
            context.LineTo(new Point(x + topWidth / 2 + lean, top), true, false);
            context.LineTo(new Point(x + width / 2, ArtHeight), true, false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static Geometry NodeRing(double x, double top, double width, double lean, double y)
    {
        double t = (ArtHeight - y) / Math.Max(1, ArtHeight - top);
        double localWidth = width + (width * 0.78 - width) * t + 3.0;
        double localLean = lean * t;
        double thickness = Math.Max(4.0, width * 0.30);

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(new Point(x - localWidth / 2 + localLean, y), true, true);
            context.LineTo(new Point(x + localWidth / 2 + localLean, y), true, false);
            context.LineTo(new Point(x + localWidth / 2 + localLean, y + thickness), true, false);
            context.LineTo(new Point(x - localWidth / 2 + localLean, y + thickness), true, false);
        }

        geometry.Freeze();
        return geometry;
    }

    private static IEnumerable<double> NodePositions(double top, double width)
    {
        double internode = Math.Max(38.0, width * 4.5);
        int count = Math.Max(2, (int)Math.Round((ArtHeight - top) / internode));
        double step = (ArtHeight - top) / (count + 1);

        for (int i = 1; i <= count; i++) yield return ArtHeight - step * i;
    }

    private static Geometry Leaf(double baseX, double baseY, double angleDegrees, double length, double width)
    {
        double angle = angleDegrees * Math.PI / 180.0;
        double dirX = Math.Cos(angle);
        double dirY = Math.Sin(angle);
        double perpX = -dirY;
        double perpY = dirX;

        var start = new Point(baseX, baseY);
        var tip = new Point(baseX + dirX * length, baseY + dirY * length);

        var first = new Point(
            baseX + dirX * length * 0.40 + perpX * width * 0.5,
            baseY + dirY * length * 0.40 + perpY * width * 0.5);

        var second = new Point(
            baseX + dirX * length * 0.65 - perpX * width * 0.5,
            baseY + dirY * length * 0.65 - perpY * width * 0.5);

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(start, true, true);
            context.QuadraticBezierTo(first, tip, true, false);
            context.QuadraticBezierTo(second, start, true, false);
        }

        geometry.Freeze();
        return geometry;
    }

    private const int LeafCount = 5;

    /// <summary>Состав зарослей: от дальних тонких стеблей к ближним толстым, плюс молодые побеги.</summary>
    private static readonly Culm[] Culms =
    {
        new(0, 26, 250, 14, -14, 2),
        new(1, 72, 170, 20, -10, 2),
        new(2, 120, 96, 26, -6, 1),
        new(3, 160, 330, 13, 5, 2),
        new(4, 200, 236, 17, 6, 2),
        new(5, 246, 62, 32, -4, 0),
        new(6, 290, 360, 14, 10, 2),
        new(7, 330, 170, 22, 12, 1),
        new(8, 372, 104, 28, 16, 0),
        new(9, 410, 252, 17, 22, 2),
        new(10, 444, 140, 23, 26, 1)
    };

    /// <summary>Поросль у нижнего края: короткие листья, наклонённые то в одну, то в другую сторону.</summary>
    private static readonly Sprout[] GroundLeaves =
    {
        new(8, 6, -78, 96, 22), new(52, 4, -48, 74, 18), new(96, 8, -104, 88, 20),
        new(140, 4, -42, 70, 17), new(186, 7, -128, 84, 20), new(232, 3, -66, 92, 22),
        new(278, 8, -112, 80, 19), new(322, 4, -40, 72, 17), new(366, 6, -134, 90, 22),
        new(410, 3, -56, 82, 19), new(452, 7, -120, 78, 20)
    };

    private readonly record struct Culm(int Index, double X, double Top, double Width, double Lean, int Tone);
    private readonly record struct Sprout(double X, double Lift, double Angle, double Length, double Width);
}
