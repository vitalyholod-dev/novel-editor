using System.Text;
using System.Windows.Input;

namespace NovelEditor.Core;

public enum HotkeyAction
{
    ChapterPrevious,
    ChapterNext,
    InsertChapter,
    DeleteChapter,
    ChapterList,
    Save,
    Settings,
    Export,
    ToggleFullscreen,
    EscapeFullscreen,
    TogglePagination,
    PagePrevious,
    PageNext,
    Bold,
    Italic,
    IncreaseFontSize,
    DecreaseFontSize
}

/// <summary>Комбинация клавиш вида «Ctrl+Alt+Right». Shift в совпадении игнорируется.</summary>
public readonly struct Gesture : IEquatable<Gesture>
{
    public Gesture(ModifierKeys modifiers, Key key)
    {
        Modifiers = modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows | ModifierKeys.Shift);
        Key = key;
    }

    public ModifierKeys Modifiers { get; }
    public Key Key { get; }
    public bool IsEmpty => Key == Key.None;

    public string Format()
    {
        var sb = new StringBuilder();
        if (Modifiers.HasFlag(ModifierKeys.Control)) sb.Append("Ctrl+");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) sb.Append("Alt+");
        if (Modifiers.HasFlag(ModifierKeys.Windows)) sb.Append("Win+");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) sb.Append("Shift+");
        sb.Append(KeyName(Key));
        return sb.ToString();
    }

    public static bool TryParse(string? text, out Gesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0) return false;

        var keyPart = parts[^1];
        if (!TryKey(keyPart, out var key)) return false;

        var modifiers = ModifierKeys.None;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            switch (parts[i].ToLowerInvariant())
            {
                case "ctrl" or "control": modifiers |= ModifierKeys.Control; break;
                case "alt": modifiers |= ModifierKeys.Alt; break;
                case "win" or "windows": modifiers |= ModifierKeys.Windows; break;
                case "shift": modifiers |= ModifierKeys.Shift; break;
                default: return false;
            }
        }

        if (modifiers == ModifierKeys.None && key != Key.F11 && key != Key.Escape && !IsFunctionKey(key)) return false;

        gesture = new Gesture(modifiers, key);
        return !gesture.IsEmpty;
    }

    /// <summary>Совпадение без учёта Shift (раскладки дают Shift для «+», «:» и т.п.).</summary>
    public bool MatchesKeyOnly(ModifierKeys actualModifiers, Key actualKey)
    {
        if (Key != actualKey) return false;
        var mask = ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows;
        return (Modifiers & mask) == (actualModifiers & mask);
    }

    public static string KeyName(Key key)
    {
        switch (key)
        {
            case Key.OemPlus: return "+";
            case Key.OemMinus: return "-";
            case Key.OemComma: return ",";
            case Key.OemPeriod: return ".";
            case Key.OemQuestion: return "/";
            case Key.OemSemicolon: return ";";
            case Key.Space: return "Space";
            case Key.Escape: return "Esc";
            case Key.Back: return "Backspace";
            case Key.Return: return "Enter";
            case Key.System: return "System";
            default: return key.ToString();
        }
    }

    private static bool TryKey(string token, out Key key)
    {
        key = Key.None;
        switch (token.ToLowerInvariant())
        {
            case "left" or "arrowleft": key = Key.Left; return true;
            case "right" or "arrowright": key = Key.Right; return true;
            case "up" or "arrowup": key = Key.Up; return true;
            case "down" or "arrowdown": key = Key.Down; return true;
            case "esc" or "escape": key = Key.Escape; return true;
            case "enter" or "return": key = Key.Return; return true;
            case "space": key = Key.Space; return true;
            case "+": key = Key.OemPlus; return true;
            case "-": key = Key.OemMinus; return true;
            case ",": key = Key.OemComma; return true;
            case ".": key = Key.OemPeriod; return true;
            case "/": key = Key.OemQuestion; return true;
            case ";": key = Key.OemSemicolon; return true;
            case "comma": key = Key.OemComma; return true;
            case "period" or "dot" or "fullstop": key = Key.OemPeriod; return true;
            case "plus" or "equals" or "equal": key = Key.OemPlus; return true;
            case "minus" or "dash": key = Key.OemMinus; return true;
            case "slash": key = Key.OemQuestion; return true;
            case "backspace": key = Key.Back; return true;
            case "del" or "delete": key = Key.Delete; return true;
        }

        return Enum.TryParse(token, ignoreCase: true, out key) && key != Key.None;
    }

    private static bool IsFunctionKey(Key key) => key >= Key.F1 && key <= Key.F24;

    public bool Equals(Gesture other) => Modifiers == other.Modifiers && Key == other.Key;
    public override bool Equals(object? obj) => obj is Gesture g && Equals(g);
    public override int GetHashCode() => HashCode.Combine((int)Modifiers, (int)Key);
    public override string ToString() => Format();
}

public static class HotkeyMap
{
    private static readonly (HotkeyAction Action, string Gesture)[] DefaultGestures =
    {
        (HotkeyAction.ChapterPrevious, "Ctrl+Left"),
        (HotkeyAction.ChapterNext, "Ctrl+Right"),
        (HotkeyAction.InsertChapter, "Ctrl+Enter"),
        (HotkeyAction.DeleteChapter, "Ctrl+Shift+Delete"),
        (HotkeyAction.ChapterList, "Ctrl+G"),
        (HotkeyAction.Save, "Ctrl+S"),
        (HotkeyAction.Settings, "Ctrl+Comma"),
        (HotkeyAction.Export, "Ctrl+E"),
        (HotkeyAction.ToggleFullscreen, "F11"),
        (HotkeyAction.EscapeFullscreen, "Escape"),
        (HotkeyAction.TogglePagination, "Ctrl+Alt+P"),
        (HotkeyAction.PagePrevious, "Ctrl+Up"),
        (HotkeyAction.PageNext, "Ctrl+Down"),
        (HotkeyAction.Bold, "Ctrl+B"),
        (HotkeyAction.Italic, "Ctrl+I"),
        (HotkeyAction.IncreaseFontSize, "Ctrl+OemPlus"),
        (HotkeyAction.DecreaseFontSize, "Ctrl+OemMinus")
    };

    public static Dictionary<string, string> Defaults()
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (action, gesture) in DefaultGestures) map[action.ToString()] = gesture;
        return map;
    }

    /// <summary>Дополняет отсутствующими значениями по умолчанию и выбрасывает неразборчивые.</summary>
    public static void Normalize(Dictionary<string, string> hotkeys)
    {
        var valid = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (action, gesture) in DefaultGestures)
        {
            var name = action.ToString();
            string value = gesture;

            if (hotkeys.TryGetValue(name, out var stored) && Gesture.TryParse(stored, out var parsed))
            {
                value = parsed.Format();
            }

            valid[name] = value;
        }

        hotkeys.Clear();
        foreach (var pair in valid) hotkeys[pair.Key] = pair.Value;
    }

    public static Gesture GestureFor(Dictionary<string, string> hotkeys, HotkeyAction action)
    {
        if (hotkeys.TryGetValue(action.ToString(), out var raw) && Gesture.TryParse(raw, out var gesture)) return gesture;
        foreach (var (a, g) in DefaultGestures)
        {
            if (a == action && Gesture.TryParse(g, out var parsed)) return parsed;
        }

        return default;
    }

    public static bool TryFindAction(Dictionary<string, string> hotkeys, ModifierKeys modifiers, Key key, out HotkeyAction action)
    {
        foreach (var pair in hotkeys)
        {
            if (!Enum.TryParse(pair.Key, ignoreCase: true, out HotkeyAction candidate)) continue;
            if (!Gesture.TryParse(pair.Value, out var gesture)) continue;
            if (gesture.MatchesKeyOnly(modifiers, key))
            {
                action = candidate;
                return true;
            }
        }

        action = default;
        return false;
    }

    /// <summary>Находит действие, которое уже использует эту комбинацию (кроме самого владельца).</summary>
    public static string? FindConflict(Dictionary<string, string> hotkeys, string ownerName, Gesture gesture)
    {
        foreach (var pair in hotkeys)
        {
            if (string.Equals(pair.Key, ownerName, StringComparison.OrdinalIgnoreCase)) continue;
            if (!Gesture.TryParse(pair.Value, out var other)) continue;
            if (other.Equals(gesture)) return pair.Key;
        }

        return null;
    }

    public static string Label(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.ChapterPrevious: return "Предыдущая глава";
            case HotkeyAction.ChapterNext: return "Следующая глава (создаёт новую, если текущая последняя)";
            case HotkeyAction.InsertChapter: return "Вставить главу (перед текущей или после)";
            case HotkeyAction.DeleteChapter: return "Удалить главу";
            case HotkeyAction.ChapterList: return "Список глав";
            case HotkeyAction.Save: return "Сохранить";
            case HotkeyAction.Settings: return "Настройки";
            case HotkeyAction.Export: return "Экспорт в FB2";
            case HotkeyAction.ToggleFullscreen: return "Полноэкранный режим";
            case HotkeyAction.EscapeFullscreen: return "Выход из полноэкранного режима";
            case HotkeyAction.TogglePagination: return "Постраничный режим (вкл/выкл)";
            case HotkeyAction.PagePrevious: return "Предыдущая страница";
            case HotkeyAction.PageNext: return "Следующая страница";
            case HotkeyAction.Bold: return "Жирный";
            case HotkeyAction.Italic: return "Курсив";
            case HotkeyAction.IncreaseFontSize: return "Увеличить шрифт";
            case HotkeyAction.DecreaseFontSize: return "Уменьшить шрифт";
            default: return action.ToString();
        }
    }
}
