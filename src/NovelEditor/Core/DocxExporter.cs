using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace NovelEditor.Core;

/// <summary>
/// Сборка DOCX (WordprocessingML) из глав книги. Внешних библиотек нет: docx — это обычный
/// zip-пакет с xml-частями, а ZipArchive входит в .NET. Заголовки markdown становятся
/// настоящими стилями Heading1…Heading6, **жирный** и *курсив* — настоящими признаками
/// жирности и курсива в Word, абзацы получают тот же отступ, что и в редакторе.
/// </summary>
public static class DocxExporter
{
    private const string WordNamespace = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string ProgramName = "Novel Editor";

    private const string TitleStyle = "Title";
    private const string SeriesStyle = "Subtitle";
    private const string BodyStyle = "BodyText";

    public static string SuggestedFileName(string title) => ExportNames.BaseName(title) + ".docx";

    public static void Export(string path, IReadOnlyList<Chapter> chapters, BookSettings book, AppSettings app)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        // Как и сохранение глав: пишем во временный файл и только потом подменяем им прежний.
        var temp = path + ".tmp";
        WriteZip(temp, BuildParts(chapters, book, app));

        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }

    private static void WriteZip(string path, List<(string Name, string Xml)> parts)
    {
        using (var stream = File.Create(path))
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            foreach (var part in parts)
            {
                var entry = zip.CreateEntry(part.Name, CompressionLevel.Optimal);
                using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
                writer.Write(part.Xml);
            }
        }
    }

    private static List<(string Name, string Xml)> BuildParts(IReadOnlyList<Chapter> chapters, BookSettings book, AppSettings app) =>
        new()
        {
            ("[Content_Types].xml", BuildContentTypes()),
            ("_rels/.rels", BuildPackageRelationships()),
            ("word/document.xml", BuildDocument(chapters, book, app)),
            ("word/_rels/document.xml.rels", BuildDocumentRelationships()),
            ("word/styles.xml", BuildStyles(app)),
            ("docProps/core.xml", BuildCoreProperties(book))
        };

    // ---- части пакета -------------------------------------------------------------

    private static string BuildContentTypes() =>
        Doc("Types", "http://schemas.openxmlformats.org/package/2006/content-types",
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
            + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>"
            + "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>"
            + "<Override PartName=\"/word/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml\"/>"
            + "<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/>");

    private static string BuildPackageRelationships() =>
        Doc("Relationships", "http://schemas.openxmlformats.org/package/2006/relationships",
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>"
            + "<Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/>");

    private static string BuildDocumentRelationships() =>
        Doc("Relationships", "http://schemas.openxmlformats.org/package/2006/relationships",
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");

    private static string BuildCoreProperties(BookSettings book)
    {
        var xml = new StringBuilder();
        xml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        xml.Append("<cp:coreProperties");
        xml.Append(" xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\"");
        xml.Append(" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"");
        xml.Append(" xmlns:dcterms=\"http://purl.org/dc/terms/\"");
        xml.Append(" xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\">");

        xml.Append("<dc:title>").Append(Escape(NonEmpty(book.ExportTitle, Loc.T("Export.Untitled")))).Append("</dc:title>");

        var author = ExportNames.AuthorLine(book.ExportAuthorFirst, book.ExportAuthorLast);
        if (author.Length > 0) xml.Append("<dc:creator>").Append(Escape(author)).Append("</dc:creator>");

        var series = ExportNames.SeriesLine(book.ExportSequenceName, book.ExportSequenceNumber);
        // Серия пишется элементом dc:subject: в пакете docx нет элемента cp:subject,
        // и Word на нём объявляет весь файл повреждённым.
        if (series.Length > 0) xml.Append("<dc:subject>").Append(Escape(series)).Append("</dc:subject>");

        if (!string.IsNullOrWhiteSpace(book.ExportAnnotation))
        {
            xml.Append("<dc:description>").Append(Escape(book.ExportAnnotation.Trim())).Append("</dc:description>");
        }

        var today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        xml.Append("<cp:revision>1</cp:revision>");
        xml.Append("<dcterms:created xsi:type=\"dcterms:W3CDTF\">").Append(today).Append("T00:00:00Z</dcterms:created>");
        xml.Append("<dcterms:modified xsi:type=\"dcterms:W3CDTF\">").Append(today).Append("T00:00:00Z</dcterms:modified>");
        xml.Append("</cp:coreProperties>");
        return xml.ToString();
    }

    private static string BuildStyles(AppSettings app)
    {
        var font = Escape(string.IsNullOrWhiteSpace(app.FontFamily) ? "Georgia" : app.FontFamily.Trim());
        int baseSize = HalfPoints(app.FontSize);

        var xml = new StringBuilder();
        xml.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        xml.Append("<w:styles xmlns:w=\"").Append(WordNamespace).Append("\">");

        // Шрифт и кегль те же, что в редакторе: так книга в Word выглядит примерно как на экране.
        xml.Append("<w:docDefaults><w:rPrDefault><w:rPr>");
        xml.Append("<w:rFonts w:ascii=\"").Append(font).Append("\" w:eastAsia=\"").Append(font)
           .Append("\" w:hAnsi=\"").Append(font).Append("\" w:cs=\"").Append(font).Append("\"/>");
        xml.Append("<w:sz w:val=\"").Append(baseSize).Append("\"/><w:szCs w:val=\"").Append(baseSize).Append("\"/>");
        xml.Append("</w:rPr></w:rPrDefault><w:pPrDefault><w:pPr><w:spacing w:after=\"120\"/></w:pPr></w:pPrDefault></w:docDefaults>");

        xml.Append(StyleXml(BodyStyle, "Body Text", app.FontSize, bold: false, align: null, outlineLevel: -1));
        xml.Append(StyleXml(TitleStyle, "Title", app.FontSize * 1.6, bold: true, align: "center", outlineLevel: -1));
        xml.Append(StyleXml(SeriesStyle, "Subtitle", app.FontSize * 1.15, bold: false, align: "center", outlineLevel: -1));

        // Кегли заголовков — те же пропорции, что в редакторе (HeadingFontScales).
        for (int level = 1; level <= EditorDocument.HeadingFontScales.Length; level++)
        {
            var scale = EditorDocument.HeadingFontScales[level - 1];
            xml.Append(StyleXml(HeadingStyle(level), "heading " + level, app.FontSize * scale, bold: true, align: null, outlineLevel: level - 1));
        }

        xml.Append("</w:styles>");
        return xml.ToString();
    }

    private static string StyleXml(string styleId, string displayName, double sizePoints, bool bold, string? align, int outlineLevel)
    {
        var xml = new StringBuilder();
        xml.Append("<w:style w:type=\"paragraph\" w:styleId=\"").Append(styleId).Append("\">");
        xml.Append("<w:name w:val=\"").Append(displayName).Append("\"/>");
        if (styleId != BodyStyle) xml.Append("<w:basedOn w:val=\"").Append(BodyStyle).Append("\"/>");

        xml.Append("<w:pPr>");
        if (align is not null) xml.Append("<w:jc w:val=\"").Append(align).Append("\"/>");
        if (outlineLevel >= 0) xml.Append("<w:keepNext/><w:outlineLvl w:val=\"").Append(outlineLevel).Append("\"/>");
        xml.Append("</w:pPr>");

        xml.Append("<w:rPr>");
        if (bold) xml.Append("<w:b/><w:bCs/>");
        xml.Append("<w:sz w:val=\"").Append(HalfPoints(sizePoints)).Append("\"/>");
        xml.Append("<w:szCs w:val=\"").Append(HalfPoints(sizePoints)).Append("\"/>");
        xml.Append("</w:rPr>");

        xml.Append("</w:style>");
        return xml.ToString();
    }

    // ---- тело документа -----------------------------------------------------------

    private static string BuildDocument(IReadOnlyList<Chapter> chapters, BookSettings book, AppSettings app)
    {
        bool parseMarkers = book.TextFormat == TextFormatKind.Markdown || book.AllowMarkersInPlainText;
        var template = new ChapterTemplate(book.ChapterTitleTemplate);

        var body = new StringBuilder();

        body.Append(ParagraphXml(NonEmpty(book.ExportTitle, Loc.T("Export.Untitled")), parseMarkers: false, TitleStyle, app));

        var series = ExportNames.SeriesLine(book.ExportSequenceName, book.ExportSequenceNumber);
        if (series.Length > 0) body.Append(ParagraphXml(series, parseMarkers: false, SeriesStyle, app));

        foreach (var line in TextNewline.Normalize(book.ExportAnnotation).Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            body.Append(ParagraphXml(line.Trim(), parseMarkers, BodyStyle, app));
        }

        foreach (var chapter in chapters)
        {
            if (string.IsNullOrWhiteSpace(chapter.Body))
            {
                // пустые главы в экспорт не попадают — как и в FB2
                continue;
            }

            body.Append(ParagraphXml(chapter.ResolveTitle(template, book.TitleFromFirstLine), parseMarkers: false, HeadingStyle(1), app));
            AppendChapterBody(body, chapter.Body, parseMarkers, app);
        }

        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
             + "<w:document xmlns:w=\"" + WordNamespace + "\"><w:body>"
             + body
             + "<w:sectPr><w:pgSz w:w=\"11906\" w:h=\"16838\"/>"
             + "<w:pgMar w:top=\"1134\" w:right=\"1134\" w:bottom=\"1134\" w:left=\"1418\" w:header=\"708\" w:footer=\"708\" w:gutter=\"0\"/>"
             + "</w:sectPr></w:body></w:document>";
    }

    private static void AppendChapterBody(StringBuilder body, string text, bool parseMarkers, AppSettings app)
    {
        foreach (var raw in TextNewline.Normalize(text).Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Trim().Length == 0) continue;

            int level = MarkdownInline.HeadingLevel(line);
            if (level > 0)
            {
                body.Append(ParagraphXml(MarkdownInline.HeadingText(line, level), parseMarkers, HeadingStyle(level), app));
                continue;
            }

            body.Append(ParagraphXml(line.Trim(), parseMarkers, BodyStyle, app));
        }
    }

    private static string ParagraphXml(string text, bool parseMarkers, string style, AppSettings app)
    {
        var xml = new StringBuilder();
        xml.Append("<w:p><w:pPr><w:pStyle w:val=\"").Append(style).Append("\"/>");

        if (style == BodyStyle && app.ParagraphIndentChars > 0)
        {
            // w:firstLineChars считается в сотых долях символа: пять символов отступа = 500.
            var indent = ((int)Math.Round(app.ParagraphIndentChars * 100)).ToString(CultureInfo.InvariantCulture);
            xml.Append("<w:ind w:firstLineChars=\"").Append(indent).Append("\"/>");
        }

        xml.Append("</w:pPr>");

        if (!parseMarkers)
        {
            xml.Append(RunXml(text, bold: false, italic: false));
        }
        else
        {
            foreach (var token in MarkdownInline.Parse(text))
            {
                if (token.Text.Length == 0) continue;
                xml.Append(RunXml(token.Text, token.Bold, token.Italic));
            }
        }

        xml.Append("</w:p>");
        return xml.ToString();
    }

    private static string RunXml(string text, bool bold, bool italic)
    {
        var xml = new StringBuilder("<w:r>");
        if (bold || italic)
        {
            xml.Append("<w:rPr>");
            if (bold) xml.Append("<w:b/><w:bCs/>");
            if (italic) xml.Append("<w:i/><w:iCs/>");
            xml.Append("</w:rPr>");
        }

        // xml:space="preserve" нужен, чтобы Word не съел пробелы на концах кусков текста.
        xml.Append("<w:t xml:space=\"preserve\">").Append(Escape(text)).Append("</w:t></w:r>");
        return xml.ToString();
    }

    // ---- мелочи --------------------------------------------------------------------

    private static string HeadingStyle(int level) => "Heading" + Math.Clamp(level, 1, 6);

    /// <summary>В Word кегль пишется в половинных пунктах: 17 pt — это 34.</summary>
    private static int HalfPoints(double sizePoints) => Math.Max(1, (int)Math.Round(sizePoints * 2));

    private static string Doc(string rootName, string namespaceUri, string content) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>"
        + "<" + rootName + " xmlns=\"" + namespaceUri + "\">" + content + "</" + rootName + ">";

    private static string NonEmpty(string value, string fallback) =>
        string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static string Escape(string value)
    {
        var xml = new StringBuilder(value.Length);
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '&': xml.Append("&amp;"); break;
                case '<': xml.Append("&lt;"); break;
                case '>': xml.Append("&gt;"); break;
                case '"': xml.Append("&quot;"); break;
                case '\t': xml.Append(' '); break;
                default:
                    // Управляющие символы в xml писать нельзя: Word такой файл не откроет.
                    if (ch < ' ') continue;
                    xml.Append(ch);
                    break;
            }
        }

        return xml.ToString();
    }
}
