using System.Text;
using System.Windows;

namespace NovelEditor.Core;

/// <summary>
/// Копирование markdown-текста в буфер обмена в формате HTML: так текст вставляется на сайт.
 /// В буфер кладутся и HTML, и обычный текст — принимающая сторона сама выбирает формат.
/// </summary>
public static class HtmlClipboard
{
    private const string Header = "Version:0.9\r\nStartHTML:XXXXXXXX\r\nEndHTML:XXXXXXXX\r\nStartFragment:XXXXXXXX\r\nEndFragment:XXXXXXXX\r\n";
    private const string OpenBody = "<html><body><!--StartFragment-->";
    private const string CloseBody = "<!--EndFragment--></body></html>";

    /// <summary>
    /// Markdown-строки → HTML: абзацы в &lt;p&gt;, заголовки в &lt;h1&gt;…&lt;h6&gt;, пункты списков
    /// в &lt;ul&gt;/&lt;ol&gt;, **жирный** и *курсив* внутри любого блока.
    /// </summary>
    public static string ToHtml(string markdownText)
    {
        var builder = new StringBuilder();
        var open = new List<OpenList>();

        void CloseItem(OpenList list)
        {
            if (!list.ItemOpen) return;
            builder.Append("</li>");
            list.ItemOpen = false;
        }

        void CloseTop()
        {
            int last = open.Count - 1;
            CloseItem(open[last]);
            builder.Append(open[last].Kind == ListKind.Numbered ? "</ol>" : "</ul>");
            open.RemoveAt(last);
        }

        void CloseAll()
        {
            while (open.Count > 0) CloseTop();
        }

        void StartList(ListMarker marker, bool nested)
        {
            if (nested && open.Count > 0 && !open[open.Count - 1].ItemOpen)
            {
                // Вложенному списку не во что встроиться: начинаем отдельный список.
                CloseAll();
            }

            if (marker.Kind == ListKind.Numbered)
            {
                builder.Append("<ol");
                if (marker.Number != 1) builder.Append(" start=\"").Append(marker.Number).Append('"');
                builder.Append('>');
            }
            else
            {
                builder.Append("<ul>");
            }

            open.Add(new OpenList { Kind = marker.Kind, Indent = marker.Indent });
        }

        foreach (var raw in TextNewline.Normalize(markdownText).Split('\n'))
        {
            var line = raw.TrimEnd();

            // Пустая строка список не закрывает: рыхлые списки остаются одним списком.
            if (line.Trim().Length == 0) continue;

            int level = MarkdownInline.HeadingLevel(line);
            if (level > 0)
            {
                CloseAll();
                var heading = InlineToHtml(MarkdownInline.HeadingText(line, level));
                builder.Append("<h").Append(level).Append('>').Append(heading).Append("</h").Append(level).Append('>');
                continue;
            }

            if (MarkdownInline.TryListMarker(line, out var marker))
            {
                while (open.Count > 0 && open[open.Count - 1].Indent > marker.Indent) CloseTop();

                if (open.Count == 0)
                {
                    StartList(marker, nested: false);
                }
                else if (open[open.Count - 1].Indent < marker.Indent)
                {
                    StartList(marker, nested: true);
                }
                else if (open[open.Count - 1].Kind != marker.Kind)
                {
                    CloseTop();
                    StartList(marker, nested: false);
                }

                var list = open[open.Count - 1];
                CloseItem(list);
                builder.Append("<li>").Append(InlineToHtml(marker.Text));
                list.ItemOpen = true;
                continue;
            }

            // Строка глубже последнего списка — продолжение его пункта, а не новый абзац.
            if (open.Count > 0)
            {
                var last = open[open.Count - 1];
                if (last.ItemOpen && MarkdownInline.IndentWidth(line) > last.Indent)
                {
                    builder.Append(' ').Append(InlineToHtml(line.TrimStart()));
                    continue;
                }
            }

            CloseAll();
            builder.Append("<p>").Append(InlineToHtml(line)).Append("</p>");
        }

        CloseAll();
        return builder.ToString();
    }

    /// <summary>Ещё не закрытый список: его вид, отступ строк и открытый &lt;li&gt;.</summary>
    private sealed class OpenList
    {
        public ListKind Kind;
        public int Indent;
        public bool ItemOpen;
    }

    private static string InlineToHtml(string text)
    {
        var builder = new StringBuilder();

        foreach (var token in MarkdownInline.Parse(text))
        {
            var escaped = Escape(token.Text);

            if (token.Bold) builder.Append("<strong>");
            if (token.Italic) builder.Append("<em>");
            builder.Append(escaped);
            if (token.Italic) builder.Append("</em>");
            if (token.Bold) builder.Append("</strong>");
        }

        return builder.ToString();
    }

    private static string Escape(string text) => text
        .Replace("&", "&amp;")
        .Replace("<", "&lt;")
        .Replace(">", "&gt;");

    /// <summary>Обёртка по формату HTML Format (CF_HTML): с границами фрагмента и верными смещениями.</summary>
    public static string WrapFragment(string fragmentHtml)
    {
        int startHtml = Encoding.UTF8.GetByteCount(Header);
        int startFragment = startHtml + Encoding.UTF8.GetByteCount(OpenBody);
        int endFragment = startFragment + Encoding.UTF8.GetByteCount(fragmentHtml);
        int endHtml = endFragment + Encoding.UTF8.GetByteCount(CloseBody);

        var header = "Version:0.9\r\n" +
                     "StartHTML:" + startHtml.ToString("D8") + "\r\n" +
                     "EndHTML:" + endHtml.ToString("D8") + "\r\n" +
                     "StartFragment:" + startFragment.ToString("D8") + "\r\n" +
                     "EndFragment:" + endFragment.ToString("D8") + "\r\n";

        return header + OpenBody + fragmentHtml + CloseBody;
    }

    /// <summary>Пакет для буфера обмена: HTML + обычный текст.</summary>
    public static DataObject BuildDataObject(string markdownText)
    {
        var html = WrapFragment(ToHtml(markdownText));
        var data = new DataObject();

        data.SetData(DataFormats.Html, html);
        data.SetData(DataFormats.UnicodeText, TextNewline.Normalize(markdownText));
        data.SetData(DataFormats.Text, TextNewline.Normalize(markdownText));

        return data;
    }
}
