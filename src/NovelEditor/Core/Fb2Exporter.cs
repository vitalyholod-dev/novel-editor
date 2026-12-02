using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace NovelEditor.Core;

public sealed class Fb2ExportOptions
{
    public string Author { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Genre { get; set; } = "roman";
    public string Annotation { get; set; } = string.Empty;
    public string OutputPath { get; set; } = string.Empty;
}

public static class Fb2Genres
{
    private static readonly (string Code, string Label)[] Known =
    {
        ("roman", "Роман"),
        ("romance_hist", "Исторический роман"),
        ("short_story", "Рассказ"),
        ("novel", "Повесть"),
        ("fantasy", "Фэнтези"),
        ("science_fiction", "Научная фантастика"),
        ("detective", "Детектив"),
        ("horror", "Ужасы"),
        ("adventure", "Приключения"),
        ("love_story", "Любовный роман"),
        ("humor", "Юмор"),
        ("children", "Детская литература"),
        ("nonfiction_fiction", "Нонфикшн"),
        ("philosophy", "Философия"),
        ("poetry", "Поэзия"),
        ("dramaturgy", "Драматургия"),
        ("fanfiction", "фанфик"),
        ("other", "Другое")
    };

    public static IReadOnlyList<(string Code, string Label)> All => Known;

    public static string LabelOf(string code)
    {
        foreach (var pair in Known)
        {
            if (string.Equals(pair.Code, code, StringComparison.OrdinalIgnoreCase)) return pair.Label;
        }

        return code;
    }
}

/// <summary>Сборка FB2 (FictionBook 2.0) из глав книги.</summary>
public static class Fb2Exporter
{
    private static readonly XNamespace Fb2 = "http://www.gribuser.ru/xml/fictionbook/2.0";
    private static readonly XNamespace Xlink = "http://www.w3.org/1999/xlink";

    public static string SuggestedFileName(string title)
    {
        var baseName = string.IsNullOrWhiteSpace(title) ? "book" : title.Trim();
        foreach (var invalid in Path.GetInvalidFileNameChars())
        {
            baseName = baseName.Replace(invalid, '-');
        }

        baseName = baseName.Trim();
        if (baseName.Length > 80) baseName = baseName.Substring(0, 80).Trim();
        if (string.IsNullOrWhiteSpace(baseName)) baseName = "book";
        return baseName + ".fb2";
    }

    public static XDocument Build(IReadOnlyList<Chapter> chapters, BookSettings book, AppSettings app)
    {
        var template = new ChapterTemplate(book.ChapterTitleTemplate);
        bool parseMarkers = book.TextFormat == TextFormatKind.Markdown || book.AllowMarkersInPlainText;

        var bookInfo = new XElement(Fb2 + "book-info");
        bookInfo.Add(new XElement(Fb2 + "book-title", NonEmpty(book.ExportTitle, "Без названия")));

        if (!string.IsNullOrWhiteSpace(book.ExportAuthor))
        {
            bookInfo.Add(new XElement(Fb2 + "author", new XElement(Fb2 + "nickname", book.ExportAuthor.Trim())));
        }

        bookInfo.Add(new XElement(Fb2 + "genre", string.IsNullOrWhiteSpace(book.ExportGenre) ? "roman" : book.ExportGenre.Trim()));
        bookInfo.Add(new XElement(Fb2 + "date", DateTime.Now.Year.ToString(CultureInfo.InvariantCulture)));

        if (!string.IsNullOrWhiteSpace(book.ExportAnnotation))
        {
            var annotation = new XElement(Fb2 + "annotation");
            foreach (var line in TextNewline.Normalize(book.ExportAnnotation).Split('\n'))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                annotation.Add(Paragraph(line, parseMarkers));
            }

            bookInfo.Add(annotation);
        }

        var body = new XElement(Fb2 + "body");
        int index = 0;
        foreach (var chapter in chapters)
        {
            index++;
            if (string.IsNullOrWhiteSpace(chapter.Body))
            {
                // пустые главы в экспорт не попадают
                continue;
            }

            var chapterId = $"ch{chapter.Number:D4}-{index:D2}";
            var section = new XElement(Fb2 + "section", new XAttribute("id", chapterId));
            section.Add(new XElement(Fb2 + "title", new XElement(Fb2 + "p", chapter.ResolveTitle(template, book.TitleFromFirstLine))));
            AppendChapterBody(section, chapter.Body, parseMarkers, chapterId);
            body.Add(section);
        }

        var document = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(Fb2 + "FictionBook",
                new XAttribute(XNamespace.Xmlns + "l", Xlink.NamespaceName),
                new XElement(Fb2 + "stylesheet", new XAttribute("id", "stylesheet")),
                bookInfo,
                body,
                BuildStyles(app)));

        return document;
    }

    public static void Export(string path, IReadOnlyList<Chapter> chapters, BookSettings book, AppSettings app)
    {
        var document = Build(chapters, book, app);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        var temp = path + ".tmp";
        document.Save(temp);
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }

    private static XElement BuildStyles(AppSettings app)
    {
        var indentEm = Math.Round(app.ParagraphIndentChars * 0.5, 2).ToString("0.##", CultureInfo.InvariantCulture);
        if (app.ParagraphIndentChars <= 0) indentEm = "0";

        return new XElement(Fb2 + "styles",
            new XElement(Fb2 + "style",
                new XAttribute("name", "text"),
                new XElement(Fb2 + "p",
                    new XElement(Fb2 + "text-align", "left"),
                    new XElement(Fb2 + "text-indent", indentEm + "em"))),
            new XElement(Fb2 + "style",
                new XAttribute("name", "title"),
                new XElement(Fb2 + "p",
                    new XElement(Fb2 + "text-align", "center"),
                    new XElement(Fb2 + "font-weight", "bold"))));
    }

    private static void AppendChapterBody(XElement parent, string body, bool parseMarkers, string idPrefix)
    {
        // Стек секций: заголовки markdown (#, ##) превращаются во вложенные <section>.
        // Заголовок самой главы уже занимает уровень 1, поэтому ## — это прямой потомок секции главы.
        var stack = new List<XElement> { parent };
        var nestedIndex = 0;

        foreach (var raw in TextNewline.Normalize(body).Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Trim().Length == 0) continue;

            int level = MarkdownInline.HeadingLevel(line);
            if (level > 0)
            {
                int depth = Math.Max(1, level - 1);

                while (stack.Count > depth) stack.RemoveAt(stack.Count - 1);

                while (stack.Count < depth)
                {
                    var wrapper = new XElement(Fb2 + "section", new XAttribute("id", $"{idPrefix}-gap{stack.Count}"));
                    stack[stack.Count - 1].Add(wrapper);
                    stack.Add(wrapper);
                }

                nestedIndex++;
                var nested = new XElement(Fb2 + "section",
                    new XAttribute("id", $"{idPrefix}-{nestedIndex:D2}"),
                    new XElement(Fb2 + "title", new XElement(Fb2 + "p", MarkdownInline.HeadingText(line, level))));

                stack[stack.Count - 1].Add(nested);
                stack.Add(nested);
                continue;
            }

            stack[stack.Count - 1].Add(Paragraph(line, parseMarkers));
        }
    }

    private static XElement Paragraph(string line, bool parseMarkers)
    {
        var paragraph = new XElement(Fb2 + "p");

        if (!parseMarkers)
        {
            paragraph.Add(new XText(line));
            return paragraph;
        }

        foreach (var token in MarkdownInline.Parse(line))
        {
            if (token.Text.Length == 0) continue;

            object node = new XText(token.Text);
            if (token.Italic) node = new XElement(Fb2 + "emphasis", node);
            if (token.Bold) node = new XElement(Fb2 + "strong", node);
            paragraph.Add(node);
        }

        return paragraph;
    }

    private static string NonEmpty(string value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
}
