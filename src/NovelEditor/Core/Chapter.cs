namespace NovelEditor.Core;

/// <summary>Одна глава книги в памяти редактора.</summary>
public sealed class Chapter
{
    public Chapter(int number, string body, string key, string? heading)
    {
        Number = number;
        Body = body ?? string.Empty;
        Key = key;
        Heading = heading;
    }

    /// <summary>Номер главы (порядок навигации).</summary>
    public int Number { get; set; }

    /// <summary>Текст главы без служебной заголовочной строки markdown.</summary>
    public string Body { get; set; }

    /// <summary>Идентификатор: путь к файлу либо "file#chNNN" для книги в одном файле. Меняется при переименовании.</summary>
    public string Key { get; set; }

    /// <summary>Служебная строка-разделитель главы («ch001» или старое «Глава 001») или null.</summary>
    public string? Heading { get; set; }

    /// <summary>Стиль переноса строки файла, чтобы не менять исходник.</summary>
    public string NewlineStyle { get; set; } = TextNewline.Lf;

    /// <summary>
    /// Название главы. Используется только списком глав и экспортом в FB2:
    /// на имена файлов и на содержимое файлов книги не влияет.
    /// </summary>
    public string ResolveTitle(ChapterTemplate template, bool titleFromFirstLine)
    {
        if (titleFromFirstLine)
        {
            var first = FirstNonEmptyLine(Body);
            if (!string.IsNullOrWhiteSpace(first)) return first.Trim();
        }

        return template.Render(Number);
    }

    public static string FirstNonEmptyLine(string body)
    {
        foreach (var line in TextNewline.Normalize(body ?? string.Empty).Split('\n'))
        {
            if (!string.IsNullOrWhiteSpace(line)) return line.Trim();
        }

        return string.Empty;
    }

    public int WordCount => ChapterTextTools.CountWords(Body);

    public Chapter Clone()
    {
        return new Chapter(Number, Body, Key, Heading) { NewlineStyle = NewlineStyle };
    }
}

public static class ChapterTextTools
{
    public static int CountWords(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;

        int count = 0;
        bool inWord = false;
        foreach (var ch in text)
        {
            if (char.IsLetterOrDigit(ch))
            {
                if (!inWord)
                {
                    inWord = true;
                    count++;
                }
            }
            else
            {
                inWord = false;
            }
        }

        return count;
    }

    public static string FormatWords(int words)
    {
        int last2 = words % 100;
        int last1 = words % 10;
        if (last2 >= 11 && last2 <= 14) return "слов";
        if (last1 == 1) return "слово";
        if (last1 >= 2 && last1 <= 4) return "слова";
        return "слов";
    }
}
