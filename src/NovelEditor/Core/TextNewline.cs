namespace NovelEditor.Core;

/// <summary>Работа с переносами строк без изменения стиля исходного файла.</summary>
public static class TextNewline
{
    public const string Lf = "\n";
    public const string CrLf = "\r\n";

    public static string Normalize(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        return text.Replace("\r\n", "\n").Replace('\r', '\n');
    }

    public static string Detect(string text)
    {
        if (string.IsNullOrEmpty(text)) return Lf;
        int lf = 0;
        int crlf = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '\n') continue;
            if (i > 0 && text[i - 1] == '\r') crlf++;
            else lf++;
        }

        return crlf > lf ? CrLf : Lf;
    }

    public static string Apply(string normalizedText, string style)
    {
        if (style == CrLf) return normalizedText.Replace("\n", "\r\n");
        return normalizedText;
    }

    /// <summary>Убирает один завершающий перевод строки — символ окончания файла не часть текста главы.</summary>
    public static string StripTerminator(string normalizedText)
    {
        if (normalizedText.Length > 0 && normalizedText[normalizedText.Length - 1] == '\n')
        {
            return normalizedText.Substring(0, normalizedText.Length - 1);
        }

        return normalizedText;
    }

    /// <summary>Файл всегда заканчивается переводом строки: так его не портят внешние редакторы.</summary>
    public static string AddTerminator(string normalizedText)
    {
        if (normalizedText.Length == 0) return normalizedText;
        if (normalizedText[normalizedText.Length - 1] == '\n') return normalizedText;
        return normalizedText + Lf;
    }
}
