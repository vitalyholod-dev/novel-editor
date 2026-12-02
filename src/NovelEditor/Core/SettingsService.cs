using System.Text.Json;

namespace NovelEditor.Core;

/// <summary>Читает/пишет глобальные настройки и настройки книги.</summary>
public sealed class SettingsService
{
    private const string MarkerFolderName = ".novel-editor";

    public static string AppDataDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NovelEditor");

    public string GlobalSettingsPath => Path.Combine(AppDataDirectory, "settings.json");

    public string MarkerDirectory(string bookFolder) => Path.Combine(bookFolder, MarkerFolderName);
    public string BookSettingsPath(string bookFolder) => Path.Combine(MarkerDirectory(bookFolder), "book.json");
    public string BackupsDirectory(string bookFolder) => Path.Combine(MarkerDirectory(bookFolder), "backups");
    public string TrashDirectory(string bookFolder) => Path.Combine(MarkerDirectory(bookFolder), "trash");

    public AppSettings LoadGlobal()
    {
        var settings = JsonFile.Read<AppSettings>(GlobalSettingsPath);
        settings ??= new AppSettings();
        settings.Normalize();
        settings.RecentFolders.RemoveAll(f => !Directory.Exists(f));
        return settings;
    }

    public void SaveGlobal(AppSettings settings)
    {
        settings.Normalize();
        JsonFile.Write(GlobalSettingsPath, settings);
    }

    public BookSettings LoadBook(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return new BookSettings();
        var settings = JsonFile.Read<BookSettings>(BookSettingsPath(folder));
        settings ??= new BookSettings();
        settings.Normalize();
        return settings;
    }

    public void SaveBook(string folder, BookSettings book)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        book.Normalize();
        Directory.CreateDirectory(MarkerDirectory(folder));
        JsonFile.Write(BookSettingsPath(folder), book);
    }

    /// <summary>Папка содержит маркер нашей программы — значит книга уже «принята».</summary>
    public bool HasMarker(string folder) => Directory.Exists(MarkerDirectory(folder));

    public void RememberRecent(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;
        RememberRecent(LoadGlobal(), folder);
    }

    /// <summary>Папка в списке последних: и в переданных настройках, и в файле — чтобы окно не потеряло её при следующем сохранении.</summary>
    public void RememberRecent(AppSettings global, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || global is null) return;

        global.RecentFolders.RemoveAll(f => string.Equals(f, folder, StringComparison.OrdinalIgnoreCase));
        global.RecentFolders.Insert(0, folder);
        if (global.RecentFolders.Count > 10) global.RecentFolders.RemoveRange(10, global.RecentFolders.Count - 10);
        global.RecentFolders.RemoveAll(f => !Directory.Exists(f));

        SaveGlobal(global);
    }

    public string SessionPath(string bookFolder) => Path.Combine(MarkerDirectory(bookFolder), "session.json");

    public BookSession LoadSession(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return new BookSession();

        var session = JsonFile.Read<BookSession>(SessionPath(folder)) ?? new BookSession();
        session.Normalize();
        return session;
    }

    public void SaveSession(string folder, BookSession session)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;

        session.Normalize();
        Directory.CreateDirectory(MarkerDirectory(folder));
        JsonFile.Write(SessionPath(folder), session);
    }
}

internal static class JsonFile
{
    public static T? Read<T>(string path) where T : class
    {
        try
        {
            if (!File.Exists(path)) return null;
            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return null;
            return JsonSerializer.Deserialize<T>(text, JsonOptions.Default);
        }
        catch
        {
            return null;
        }
    }

    public static void Write<T>(string path, T value)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(value, JsonOptions.Default), new System.Text.UTF8Encoding(false));
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }
}
