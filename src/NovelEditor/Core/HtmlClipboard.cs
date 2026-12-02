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

    /// <summary>Markdown-строки → HTML: абзацы в &lt;p&gt;, заголовки в &lt;h1&gt;…&lt;h6&gt;, **жирный** и *курсив*.</summary>
    public static string ToHtml(string markdownText)
    {
        var builder = new StringBuilder();

        foreach (var line in TextNewline.Normalize(markdownText).Split('\n'))
        {
            int level = MarkdownInline.HeadingLevel(line);
            var content = level > 0 ? MarkdownInline.HeadingText(line, level) : line;

            if (content.Trim().Length == 0) continue;

            var inline = InlineToHtml(content);

            if (level > 0) builder.Append("<h").Append(level).Append('>').Append(inline).Append("</h").Append(level).Append('>');
            else builder.Append("<p>").Append(inline).Append("</p>");
        }

        return builder.ToString();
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
