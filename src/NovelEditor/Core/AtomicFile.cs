namespace NovelEditor.Core;

/// <summary>
/// Атомарная запись текста файла с хранением предыдущих версий в .novel-editor\backups.
/// </summary>
public static class AtomicFile
{
    public static void Write(string path, string content, string backupsDirectory, int keepBackups = 20)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        if (File.Exists(path) && !string.IsNullOrEmpty(backupsDirectory))
        {
            Directory.CreateDirectory(backupsDirectory);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            var backup = Path.Combine(backupsDirectory, Path.GetFileName(path) + "." + stamp + Path.GetExtension(path));
            try
            {
                File.Copy(path, backup, overwrite: true);
                Trim(directory!, keepBackups);
            }
            catch (IOException)
            {
                // резервная копия не критична для записи текста
            }
        }

        var temp = path + ".tmp";
        File.WriteAllText(temp, content, new System.Text.UTF8Encoding(false));

        try
        {
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }
        catch (IOException)
        {
            File.Copy(temp, path, overwrite: true);
            try { File.Delete(temp); } catch (IOException) { /* не критично */ }
        }
    }

    /// <summary>
    /// Переименовывает файл главы. Ничего не перетирает: если целевое имя занято, файл остаётся как есть.
    /// </summary>
    public static bool Rename(string path, string targetPath)
    {
        if (!File.Exists(path)) return false;

        if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase)) return true;
        if (File.Exists(targetPath)) return false;

        var directory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        File.Move(path, targetPath);
        return true;
    }

    public static void MoveToTrash(string path, string trashDirectory)
    {
        if (!File.Exists(path)) return;
        Directory.CreateDirectory(trashDirectory);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var target = Path.Combine(trashDirectory, stamp + "-" + Path.GetFileName(path));
        File.Move(path, target);
    }

    private static void Trim(string backupsDirectory, int keep)
    {
        try
        {
            var files = Directory.GetFiles(backupsDirectory)
                .OrderByDescending(f => new FileInfo(f).LastWriteTimeUtc)
                .ToList();

            for (int i = keep; i < files.Count; i++)
            {
                try { File.Delete(files[i]); } catch (IOException) { /* пропускаем */ }
            }
        }
        catch (IOException)
        {
            // каталог резервных копий обслуживается по возможности
        }
    }
}
