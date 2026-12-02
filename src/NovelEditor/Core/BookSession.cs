namespace NovelEditor.Core;

/// <summary>Позиция в главе: номер главы, смещение курсора в тексте главы, страница и прокрутка.</summary>
public sealed class ChapterPosition
{
    public int ChapterNumber { get; set; }
    public int CaretOffset { get; set; }
    public int PageIndex { get; set; }
    public double ScrollOffset { get; set; }
}

/// <summary>
/// Запоминается в папке книги (.novel-editor\session.json) при каждом автосохранении,
/// чтобы после запуска открылась та же глава, та же страница и то же место курсора.
/// </summary>
public sealed class BookSession
{
    public int ActiveChapterNumber { get; set; } = -1;
    public List<ChapterPosition> Positions { get; set; } = new();

    public ChapterPosition? For(int chapterNumber) => Positions.FirstOrDefault(p => p.ChapterNumber == chapterNumber);

    public void Remember(int chapterNumber, int caretOffset, int pageIndex, double scrollOffset)
    {
        if (chapterNumber <= 0) return;

        ActiveChapterNumber = chapterNumber;

        var existing = For(chapterNumber);
        if (existing is null)
        {
            Positions.Add(new ChapterPosition
            {
                ChapterNumber = chapterNumber,
                CaretOffset = Math.Max(0, caretOffset),
                PageIndex = Math.Max(0, pageIndex),
                ScrollOffset = Math.Max(0, scrollOffset)
            });
        }
        else
        {
            existing.CaretOffset = Math.Max(0, caretOffset);
            existing.PageIndex = Math.Max(0, pageIndex);
            existing.ScrollOffset = Math.Max(0, scrollOffset);
        }

        Positions.Sort((a, b) => a.ChapterNumber.CompareTo(b.ChapterNumber));

        if (Positions.Count > 400) Positions.RemoveRange(0, Positions.Count - 400);
    }

    /// <summary>Сдвиг номеров запоминаемых позиций при вставке или удалении главы.</summary>
    public void ShiftFrom(int fromNumber, int delta)
    {
        foreach (var position in Positions)
        {
            if (position.ChapterNumber >= fromNumber) position.ChapterNumber += delta;
        }

        foreach (var position in Positions)
        {
            if (position.ChapterNumber < 1) position.ChapterNumber = 1;
        }

        if (ActiveChapterNumber >= fromNumber) ActiveChapterNumber += delta;
        if (ActiveChapterNumber < 1) ActiveChapterNumber = -1;
    }

    public void DropChapter(int chapterNumber)
    {
        Positions.RemoveAll(p => p.ChapterNumber == chapterNumber);
        if (ActiveChapterNumber == chapterNumber) ActiveChapterNumber = -1;
    }

    public void Normalize()
    {
        Positions.RemoveAll(p => p is null);
        foreach (var position in Positions)
        {
            if (position.ChapterNumber < 1) position.ChapterNumber = 1;
            if (position.CaretOffset < 0) position.CaretOffset = 0;
            if (position.PageIndex < 0) position.PageIndex = 0;
            if (position.ScrollOffset < 0) position.ScrollOffset = 0;
        }
    }
}
