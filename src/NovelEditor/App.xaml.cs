using System.Runtime.InteropServices;
using System.Windows;
using NovelEditor.Core;

namespace NovelEditor;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Язык интерфейса берется из глобальных настроек: он нужен и окну, и консольным режимам.
        Loc.SetLanguage(new SettingsService().LoadGlobal().Language);

        string first = e.Args.Length > 0 ? e.Args[0] : string.Empty;
        bool consoleMode = first == "--selftest" || first == "-selftest"
            || first == "--uitype" || first == "-uitype"
            || first == "--fix" || first == "-fix";

        DispatcherUnhandledException += (sender, args) =>
        {
            if (consoleMode) Console.Error.WriteLine(Loc.T("App.ErrorConsolePrefix") + args.Exception.Message);
            else MessageBox.Show(args.Exception.Message, Loc.T("App.ErrorCaption"), MessageBoxButton.OK, MessageBoxImage.Warning);

            args.Handled = true;
        };

        if (consoleMode && (first == "--selftest" || first == "-selftest"))
        {
            AttachConsole();
            string? folder = e.Args.Length > 1 && !e.Args[1].StartsWith("-") ? e.Args[1] : null;
            int exitCode = SelfTest.Run(folder);
            Shutdown(exitCode);
            return;
        }

        if (e.Args.Length > 1 && (e.Args[0] == "--fix" || e.Args[0] == "-fix"))
        {
            AttachConsole();
            int exitCode = BookFileCheck.Run(e.Args[1]);
            Shutdown(exitCode);
            return;
        }

        if (e.Args.Length > 0 && (e.Args[0] == "--uitype" || e.Args[0] == "-uitype"))
        {
            AttachConsole();
            int exitCode = UiSelfTest.Run();
            Shutdown(exitCode);
            return;
        }

        // Необязательный аргумент — папка книги: NovelEditor.exe "D:\Книги\Роман"
        string? startupFolder = e.Args.Length > 0 && Directory.Exists(e.Args[0]) ? e.Args[0] : null;

        var window = new MainWindow(startupFolder);
        MainWindow = window;
        window.Show();
    }

    /// <summary>exe собран как GUI-приложение, консоль подключаем только для автотеста.</summary>
    private static void AttachConsole()
    {
        const int ATTACH_PARENT_PROCESS = -1;

        if (GetStdHandle(-11) == IntPtr.Zero && !AttachConsole(ATTACH_PARENT_PROCESS))
        {
            AllocConsole();
        }

        try
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
        }
        catch (Exception)
        {
            // консоль может не принимать кодировку — не критично
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AllocConsole();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);
}
