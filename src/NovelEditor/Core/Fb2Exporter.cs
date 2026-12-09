using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace NovelEditor.Core;

public static class Fb2Genres
{
    private static readonly string[] Codes =
    {
        "roman", "romance_hist", "short_story", "novel", "fantasy", "science_fiction",
        "detective", "horror", "adventure", "love_story", "humor", "children",
        "nonfiction_fiction", "philosophy", "poetry", "dramaturgy", "fanfiction", "other"
    };

    /// <summary>Метки жанров читаются из таблицы текущего языка при каждом обращении.</summary>
    public static IReadOnlyList<(string Code, string Label)> All =>
        Codes.Select(code => (code, Loc.T("Genre." + code))).ToList();

    public static string LabelOf(string code)
    {
        foreach (var known in Codes)
        {
            if (string.Equals(known, code, StringComparison.OrdinalIgnoreCase)) return Loc.T("Genre." + known);
        }

        return code;
    }
}

/// <summary>Сборка FB2 (FictionBook 2.0) из глав книги.</summary>
public static class Fb2Exporter
{
    private static readonly XNamespace Fb2 = "http://www.gribuser.ru/xml/fictionbook/2.0";
    private static readonly XNamespace Xlink = "http://www.w3.org/1999/xlink";

    public static string SuggestedFileName(string title) => ExportNames.BaseName(title) + ".fb2";

    public static XDocument Build(IReadOnlyList<Chapter> chapters, BookSettings book, AppSettings app)
    {
        var template = new ChapterTemplate(book.ChapterTitleTemplate);
        bool parseMarkers = book.TextFormat == TextFormatKind.Markdown || book.AllowMarkersInPlainText;

        // Как расположено в схеме FB2 2.0: description > title-info (жанр, автор, название,
        // аннотация, дата, язык, серия) и document-info (кем и когда собран этот файл).
        var titleInfo = new XElement(Fb2 + "title-info");
        titleInfo.Add(new XElement(Fb2 + "genre", string.IsNullOrWhiteSpace(book.ExportGenre) ? "roman" : book.ExportGenre.Trim()));

        var author = AuthorElement(book);
        if (author is not null) titleInfo.Add(author);

        titleInfo.Add(new XElement(Fb2 + "book-title", NonEmpty(book.ExportTitle, Loc.T("Export.Untitled"))));

        if (!string.IsNullOrWhiteSpace(book.ExportAnnotation))
        {
            var annotation = new XElement(Fb2 + "annotation");
            foreach (var line in TextNewline.Normalize(book.ExportAnnotation).Split('\n'))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                annotation.Add(Paragraph(line, parseMarkers));
            }

            titleInfo.Add(annotation);
        }

        titleInfo.Add(new XElement(Fb2 + "date", DateTime.Now.Year.ToString(CultureInfo.InvariantCulture)));
        titleInfo.Add(new XElement(Fb2 + "lang", NonEmpty(app.Language, Loc.DefaultLanguageCode)));

        // По схеме <sequence> идёт после lang: name обязателен, number — номер книги в серии.
        var sequenceName = (book.ExportSequenceName ?? string.Empty).Trim();
        if (sequenceName.Length > 0)
        {
            var sequence = new XElement(Fb2 + "sequence", new XAttribute("name", sequenceName));
            if (book.ExportSequenceNumber > 0)
            {
                sequence.Add(new XAttribute("number", book.ExportSequenceNumber.ToString(CultureInfo.InvariantCulture)));
            }

            titleInfo.Add(sequence);
        }

        var documentInfo = new XElement(Fb2 + "document-info");
        documentInfo.Add(AuthorElement(book) ?? new XElement(Fb2 + "author", new XElement(Fb2 + "nickname", ProgramName)));
        documentInfo.Add(new XElement(Fb2 + "program-used", ProgramName));
        documentInfo.Add(new XElement(Fb2 + "date", DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        documentInfo.Add(new XElement(Fb2 + "id", DocumentId(book)));
        documentInfo.Add(new XElement(Fb2 + "version", "1.0"));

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
                new XElement(Fb2 + "description", titleInfo, documentInfo),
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

    private const string ProgramName = "Novel Editor";

    /// <summary>
    /// Автор по схеме FB2: либо «first-name + last-name», либо одна строка в «nickname» —
    /// так попадают книги, где автор был записан одной строкой или заполнено только одно поле.
    /// </summary>
    private static XElement? AuthorElement(BookSettings book)
    {
        var first = (book.ExportAuthorFirst ?? string.Empty).Trim();
        var last = (book.ExportAuthorLast ?? string.Empty).Trim();

        if (first.Length > 0 && last.Length > 0)
        {
            return new XElement(Fb2 + "author",
                new XElement(Fb2 + "first-name", first),
                new XElement(Fb2 + "last-name", last));
        }

        var single = first.Length > 0
            ? first
            : (last.Length > 0 ? last : (book.ExportAuthor ?? string.Empty).Trim());

        return single.Length > 0 ? new XElement(Fb2 + "author", new XElement(Fb2 + "nickname", single)) : null;
    }

    private static string DocumentId(BookSettings book) =>
        string.IsNullOrWhiteSpace(book.ExportDocumentId) ? Guid.NewGuid().ToString("N") : book.ExportDocumentId.Trim();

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
