namespace NovelEditor.Core;

/// <summary>Как окно выглядело до полноэкранного режима, чтобы вернуться к этому виду.</summary>
public sealed record WindowStateRestore(double Left, double Top, double Width, double Height, bool Maximized)
{
    public static WindowStateRestore Fallback { get; } = new(80, 60, 1180, 820, false);
}
