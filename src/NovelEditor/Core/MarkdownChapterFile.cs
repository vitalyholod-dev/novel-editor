using System.Text;

namespace NovelEditor.Core;

/// <summary>
/// Разбор и сборка markdown-файла главы.
/// Служебной считается только строка-разделитель главы («# ch001» или старое «# Глава 001»);
/// собственный заголовок автора («# Пролог») остаётся текстом главы.
/// </summary>
public static class MarkdownChapterFile
{
    public static void Split(string rawText, ChapterTemplate template, out string? separator, out string body)
    {
        separator = null;
        var lines = TextNewline.Normalize(rawText).Split('\n').ToList();

        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Trim().Length == 0) continue;

            if (MarkdownInline.HeadingLevel(lines[i]) == 1)
            {
                var headingText = MarkdownInline.HeadingText(lines[i], 1);
                if (ChapterFiles.IsSeparatorHeading(headingText, template))
                {
                    separator = headingText;
                    lines.RemoveRange(0, i + 1);
                }
            }

            break;
        }

        body = TextNewline.StripTerminator(string.Join("\n", lines));
    }

    public static string Compose(string? separator, string body)
    {
        var builder = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(separator))
        {
            builder.Append('#').Append(' ').Append(separator!.Trim()).Append('\n');
        }

        builder.Append(TextNewline.AddTerminator(TextNewline.Normalize(body)));
        return builder.ToString();
    }
}
