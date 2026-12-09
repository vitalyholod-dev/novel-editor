using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NovelEditor.Core;

namespace NovelEditor;

/// <summary>
/// Проверка интерфейса без участия человека: окно открывается, книга загружается,
/// главы листаются, полноэкранный и постраничный режимы включаются и выключаются,
/// диалоги собираются. Запуск: NovelEditor.exe --uitype
/// </summary>
public static class UiSelfTest
{
    public static int Run()
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch (Exception) { }

        // Язык теста зафиксирован: проверяем не отдельные слова, а собранные строки.
        Loc.SetLanguage(Loc.DefaultLanguageCode);

        int passed = 0;
        int failed = 0;

        void Check(string name, bool ok, string? detail = null)
        {
            if (ok)
            {
                passed++;
                Console.WriteLine($"  ok   {name}");
            }
            else
            {
                failed++;
                Console.WriteLine($"  FAIL {name}" + (string.IsNullOrEmpty(detail) ? "" : " → " + detail));
            }
        }

        // Деталь проверки не печатает всю главу: важен хвост, то есть то, что напечатали сейчас.
        static string Tail(string text)
        {
            int cut = Math.Max(0, text.Length - 90);
            return (cut > 0 ? "\u2026" : "") + text.Substring(cut).Replace('\n', ' ');
        }

        var service = new SettingsService();
        string globalPath = service.GlobalSettingsPath;
        string backupPath = globalPath + ".uitype.bak";
        bool hadSettings = File.Exists(globalPath);

        // настройки пользователя не должны измениться после проверки
        if (hadSettings) File.Copy(globalPath, backupPath, true);

        string root = Path.Combine(Path.GetTempPath(), "novel-editor-uitype-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(root);

        // глава 1 специально длинная: её должно разбить на несколько страниц
        var firstChapter = new StringBuilder();
        firstChapter.Append("Первый абзац.\n");
        firstChapter.Append("Второй абзац с **жирным** текстом, который длиннее ширины редактора и переносится на несколько строк.\n");
        for (int i = 1; i <= 60; i++)
        {
            firstChapter.Append("Строка ").Append(i.ToString("D2"))
                .Append(": ").Append(new string('с', 20 + (i % 9) * 12))
                .Append(" — проверка переноса по страницам.\n");
        }

        string firstChapterFile = firstChapter.ToString();
        string expectedFirstChapter = TextNewline.StripTerminator(TextNewline.Normalize(firstChapterFile));

        File.WriteAllText(Path.Combine(root, "Глава 001.txt"), firstChapterFile);
        File.WriteAllText(Path.Combine(root, "Глава 002.txt"), "Другая глава.\nЕё второй абзац.\n");

        // отдельная markdown-книга: проверка форматирования разметки (**, *, #) в интерфейсе
        string markupRoot = Path.Combine(Path.GetTempPath(), "novel-editor-uimark-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(markupRoot);

        MainWindow? window = null;

        try
        {
            window = new MainWindow(root);
            window.GlobalSettings.PaginateMode = false;
            window.GlobalSettings.Fullscreen = false;
            window.GlobalSettings.AutoSaveDelaySeconds = 120;   // автосохранение включено всегда: удлиняем паузу, чтобы проверка не зависела от таймера
            window.ShowActivated = false;
            window.Opacity = 0;
            window.Show();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);

            Console.WriteLine($"NovelEditor ui-проверка, папка: {root}");

            Check("окно: книга открыта", window.Chapters.Count == 2, $"глав: {window.Chapters.Count}");
            Check("окно: текст главы в редакторе", window.ActiveEditorText().Contains("Первый абзац"), window.ActiveEditorText());

            window.GoToChapter(1);
            Check("окно: переход к следующей главе",
                window.CurrentIndex == 1 && window.ActiveEditorText().Contains("Другая глава"),
                $"индекс {window.CurrentIndex}: {window.ActiveEditorText()}");

            window.SetFullscreenMode(true);
            Check("окно: полноэкранный режим",
                window.IsFullscreen && window.WindowStyle == WindowStyle.None && window.ActualWidth > 400,
                $"{window.ActualWidth}x{window.ActualHeight}, стиль {window.WindowStyle}");

            window.SetFullscreenMode(false);
            Check("окно: возврат из полноэкранного режима",
                !window.IsFullscreen && window.WindowStyle != WindowStyle.None && window.ActualWidth > 200,
                $"{window.ActualWidth}x{window.ActualHeight}, стиль {window.WindowStyle}");

            window.GoToChapter(0);
            window.TogglePaginationMode();
            int pageCount = window.PageCount;
            Check("окно: разбивка на страницы", window.IsPaginated && pageCount >= 2, $"страниц: {pageCount}");

            int guard = 0;
            while (window.IsPaginated && window.PageIndex < window.PageCount - 1 && guard++ < 60) window.GoToPage(1);
            Check("окно: листание страниц вперёд",
                window.IsPaginated && window.PageIndex == window.PageCount - 1,
                $"страница {window.PageIndex} из {window.PageCount}");

            Check("окно: текст страницы не пустой", window.ActiveEditorText().Trim().Length > 0);

            guard = 0;
            while (window.IsPaginated && window.PageIndex > 0 && guard++ < 60) window.GoToPage(-1);
            Check("окно: листание страниц назад", window.IsPaginated && window.PageIndex == 0, $"страница {window.PageIndex}");

            window.TogglePaginationMode();
            var bodyAfterPages = window.Chapters[window.CurrentIndex].Body;
            Check("окно: возврат к обычному редактору",
                !window.IsPaginated && window.ActiveEditorText() == expectedFirstChapter,
                $"страниц было {pageCount}, длина в главе {bodyAfterPages.Length}, в редакторе {window.ActiveEditorText().Length}, ожидалось {expectedFirstChapter.Length}");

            int chaptersBefore = window.Chapters.Count;
            window.GoToChapter(chaptersBefore - 1);
            window.GoNextChapter();
            Check("окно: следующая глава создаётся сама",
                window.Chapters.Count == chaptersBefore + 1 && window.CurrentIndex == chaptersBefore,
                $"глав: {window.Chapters.Count}, индекс {window.CurrentIndex}");

            window.GoNextChapter();
            Check("окно: пустая последняя глава не создаёт новую",
                window.Chapters.Count == chaptersBefore + 1 && window.CurrentIndex == chaptersBefore,
                $"глав: {window.Chapters.Count}, индекс {window.CurrentIndex}");

            window.DeleteChapterAt(window.Chapters.Count - 1, confirm: false);
            Check("окно: пустая последняя глава удалена без подтверждения",
                window.Chapters.Count == chaptersBefore, $"глав: {window.Chapters.Count}");

            static string BookFiles(string folder) =>
                string.Join(", ", Directory.GetFiles(folder).Select(Path.GetFileName));

            // Имена файлов книги канонические: старые имена переезжают в корзину книги.
            Check("окно: файлы книги названы канонически",
                File.Exists(Path.Combine(root, "ch001.txt")) && File.Exists(Path.Combine(root, "ch002.txt"))
                && !File.Exists(Path.Combine(root, "Глава 001.txt")),
                BookFiles(root));
            Check("окно: при открытии папки файлы книги перестроены",
                !string.IsNullOrWhiteSpace(window.MigrationNote) && window.MigrationNote!.Contains("ch001"),
                window.MigrationNote ?? "сообщения о перестройке нет");
            Check("окно: папка книги попала в недавно открытые",
                window.GlobalSettings.RecentFolders.Any(f => string.Equals(f, root, StringComparison.OrdinalIgnoreCase)),
                string.Join(", ", window.GlobalSettings.RecentFolders));

            // Вставка главы рядом с текущей: нумерация файлов последующих глав сдвигается.
            window.GoToChapter(0);
            window.InsertChapterRelative(beforeCurrent: true);
            Check("окно: глава вставлена перед текущей",
                window.Chapters.Count == chaptersBefore + 1 && window.CurrentIndex == 0 && window.Chapters[0].Number == 1,
                $"глав: {window.Chapters.Count}, индекс {window.CurrentIndex}");
            Check("окно: вставка сдвинула имена файлов глав",
                File.Exists(Path.Combine(root, "ch001.txt")) && File.Exists(Path.Combine(root, "ch002.txt"))
                && File.Exists(Path.Combine(root, "ch003.txt")),
                BookFiles(root));
            Check("окно: после вставки текст своих глав",
                window.Chapters.Count == chaptersBefore + 1
                && window.Chapters[0].Body.Length == 0
                && window.Chapters[1].Body.Contains("Первый абзац")
                && window.Chapters[2].Body.Contains("Другая глава"),
                string.Join(" | ", window.Chapters.Select(c => $"№{c.Number}: {c.Body.Length} симв.")));

            window.GoToChapter(2);
            window.InsertChapterRelative(beforeCurrent: false);
            Check("окно: глава вставлена после текущей",
                window.Chapters.Count == chaptersBefore + 2 && window.CurrentIndex == 3 && window.Chapters[3].Number == 4,
                $"глав: {window.Chapters.Count}, индекс {window.CurrentIndex}, файлы: {BookFiles(root)}");

            window.DeleteChapterAt(3, confirm: false);
            window.DeleteChapterAt(0, confirm: false);
            Check("окно: после удалений имена файлов снова по порядку",
                window.Chapters.Count == chaptersBefore
                && File.Exists(Path.Combine(root, "ch001.txt")) && File.Exists(Path.Combine(root, "ch002.txt"))
                && !File.Exists(Path.Combine(root, "ch003.txt")) && !File.Exists(Path.Combine(root, "ch004.txt")),
                BookFiles(root));

            var list = new ChapterListWindow(window);
            var export = new ExportDialog(window.Book.Clone(), window.Chapters, root);
            var settings = new SettingsWindow(service, window.GlobalSettings.Clone(), window.Book.Clone(), null);
            var insert = new InsertChapterDialog(window.Chapters[0], window.Chapters.Count);
            var replacements = new ReplacementsWindow(window.GlobalSettings.AutoReplaceRules);
            Check("окно: диалоги собираются", list is not null && export is not null && settings is not null);
            Check("окно: окно правил автозамены собирается и отдаёт правила назад",
                replacements is not null
                && replacements.ResultRules.Count == AutoReplace.DefaultRules().Count
                && replacements.ResultRules[0].From == "-- " && replacements.ResultRules[0].To == "\u2014 ",
                replacements.ResultRules.Count + " правил");
            Check("окно: список языков показывает полные названия из файлов перевода",
                settings.LanguageItemsForTest.Count == Loc.Languages.Count
                && Loc.Languages.All(language => settings.LanguageItemsForTest.OfType<ComboBoxItem>()
                        .Any(item => (AppLanguage)item.Tag == language && (string)item.Content == Loc.NativeName(language))),
                string.Join(", ", settings.LanguageItemsForTest.OfType<ComboBoxItem>().Select(item => (string)item.Content)));
            Check("окно: в подсказке языка видно короткое название и его кавычки",
                settings.LanguageItemsForTest.OfType<ComboBoxItem>().All(item =>
                {
                    var (open, close) = Loc.QuotePair((AppLanguage)item.Tag);
                    string tip = (string)item.ToolTip;
                    return tip.Contains(Loc.ShortName((AppLanguage)item.Tag)) && tip.Contains(open) && tip.Contains(close);
                }),
                string.Join(" | ", settings.LanguageItemsForTest.OfType<ComboBoxItem>().Select(item => (string)item.ToolTip)));
            Check("окно: в окне автозамены видно, какие кавычки даёт текущий язык",
                replacements.SummaryForTest.Contains(Loc.T("Replacements.QuotesNote",
                    Loc.Info(Loc.Language).OpenQuote, Loc.Info(Loc.Language).CloseQuote)),
                Tail(replacements.SummaryForTest));
            Check("окно: диалог вставки главы собирается",
                insert.TitleForTest == Loc.T("Insert.Heading", window.Chapters[0].Number, window.Chapters.Count)
                && insert.HintForTest == Loc.T("Insert.Hint"),
                insert.TitleForTest + " | " + insert.HintForTest);
            export.SetFieldsForTest("Имя", "Фамилия", "Серия", "7");
            export.ChooseFormatForTest(ExportFormatKind.Docx);
            var exportDocx = export.BuildOptionsForTest();
            Check("окно: окно экспорта отдаёт имя, фамилию, серию и номер",
                exportDocx is not null
                && exportDocx.AuthorFirst == "Имя" && exportDocx.AuthorLast == "Фамилия"
                && exportDocx.SequenceName == "Серия" && exportDocx.SequenceNumber == 7,
                exportDocx is null ? "null" : $"{exportDocx.AuthorFirst} {exportDocx.AuthorLast} | {exportDocx.SequenceName} {exportDocx.SequenceNumber}");
            Check("окно: формат Word меняет подсказку и расширение файла",
                export.FormatForTest == ExportFormatKind.Docx
                && export.PathHintForTest == Loc.T("Export.FormatHintDocx")
                && export.PathForTest.EndsWith(".docx", StringComparison.Ordinal),
                Path.GetFileName(export.PathForTest) + " | " + Tail(export.PathHintForTest));
            export.ChooseFormatForTest(ExportFormatKind.Fb2);
            var exportFb2 = export.BuildOptionsForTest();
            Check("окно: формат FB2 возвращает прежнее расширение и подсказку",
                export.FormatForTest == ExportFormatKind.Fb2
                && export.PathHintForTest == Loc.T("Export.FormatHint")
                && exportFb2 is not null && exportFb2.OutputPath.EndsWith(".fb2", StringComparison.Ordinal),
                Path.GetFileName(export.PathForTest) + " | " + Tail(export.PathHintForTest));
            export.SeriesNumberBoxForTest = "abc";
            Check("окно: нецелый номер серии не даёт экспортовать", export.BuildOptionsForTest() is null);
            export.SeriesNumberBoxForTest = "3";
            Check("окно: в списке ровно два формата",
                export.FormatItemsForTest.Count == 2
                && export.FormatItemsForTest[0] == Loc.T("Export.FormatFb2")
                && export.FormatItemsForTest[1] == Loc.T("Export.FormatDocx"),
                string.Join(" | ", export.FormatItemsForTest));
            GC.KeepAlive(list);
            GC.KeepAlive(export);
            GC.KeepAlive(settings);
            GC.KeepAlive(insert);
            GC.KeepAlive(replacements);

            // Внешний вид: фон, высота колонки ввода, строка статуса.
            window.GoToChapter(0);
            window.GlobalSettings.BackgroundImage = Backdrop.DefaultImageToken;
            window.GlobalSettings.BackgroundImageOpacity = 0.4;
            window.ApplySettingsNow();
            Check("окно: фон — рисунок по умолчанию", window.BackdropVisible && Math.Abs(window.BackdropOpacity - 0.4) < 0.01,
                $"видно: {window.BackdropVisible}, прозрачность {window.BackdropOpacity:0.##}");

            window.GlobalSettings.BackgroundImage = string.Empty;
            window.ApplySettingsNow();
            Check("окно: фон без картинки", !window.BackdropVisible);

            double fullColumn = window.ColumnHeight;
            window.GlobalSettings.EditorHeightPercent = 0.6;
            window.ApplySettingsNow();
            Check("окно: высота колонки ввода", window.ColumnHeight < fullColumn * 0.85,
                $"{fullColumn:0} → {window.ColumnHeight:0} DIP");
            window.GlobalSettings.EditorHeightPercent = 1.0;
            window.ApplySettingsNow();

            window.GlobalSettings.HideStatusBar = true;
            window.ApplySettingsNow();
            Check("окно: строка статуса скрыта", !window.StatusBarVisible);
            window.GlobalSettings.HideStatusBar = false;
            window.ApplySettingsNow();
            Check("окно: строка статуса видна", window.StatusBarVisible);

            // Постраничный режим: страница = размер колонки, переполнение продолжено на следующей странице.
            window.TogglePaginationMode();
            int pagesBeforeOverflow = window.PageCount;
            window.GoToPage(pagesBeforeOverflow - 1);
            int indexBeforeOverflow = window.PageIndex;
            string bodyBeforeOverflow = window.Chapters[window.CurrentIndex].Body;
            string filler = "Проверка переполнения: абзац добавлен программно в конец страницы.";
            window.TypeIntoEditor(filler);
            string bodyAfterOverflow = window.Chapters[window.CurrentIndex].Body;
            Check("окно: переполнение страницы сохраняет главу и продолжает ввод",
                bodyAfterOverflow.Length >= bodyBeforeOverflow.Length + filler.Length && bodyAfterOverflow.Contains(filler),
                $"длина {bodyBeforeOverflow.Length} → {bodyAfterOverflow.Length}, страниц {pagesBeforeOverflow} → {window.PageCount}, индекс {indexBeforeOverflow} → {window.PageIndex}");

            var slices = window.PageSlices;
            bool noGaps = slices.Count > 1 && slices[0].Start == 0;
            for (int i = 1; i < slices.Count; i++)
            {
                if (slices[i].Start != slices[i - 1].End + 1) { noGaps = false; break; }
            }

            Check("окно: страницы покрывают главу без разрывов", noGaps, $"срезов: {slices.Count}");
            Check("окно: страницы в общей строке статуса",
                !string.IsNullOrWhiteSpace(window.PageIndicatorText)
                && window.PageIndicatorText.StartsWith(Loc.T("Status.PageOf").Split('{')[0], StringComparison.Ordinal)
                && window.PageIndicatorText.Contains((window.PageIndex + 1).ToString())
                && window.PageIndicatorText.Contains(window.PageCount.ToString())
                && !window.PageIndicatorText.Contains("{0}"),
                window.PageIndicatorText);

            // Автосохранение хранит не только текст: главу, страницу и позицию курсора.
            window.GoToPage(1);
            window.GoToPage(1);
            int pageNow = window.PageIndex;
            int caretNow = window.AbsoluteCaretForTest();
            window.SavePositionForTest();

            var savedPosition = window.SavedPositionFor(window.Chapters[window.CurrentIndex].Number);
            Check("окно: сохранены страница и курсор главы",
                savedPosition is not null && savedPosition.PageIndex == pageNow && savedPosition.CaretOffset == caretNow,
                savedPosition is null ? "позиции главы нет"
                    : $"страница {savedPosition.PageIndex}, курсор {savedPosition.CaretOffset}, прокрутка {savedPosition.ScrollOffset:0} — ожидалось страница {pageNow}, курсор {caretNow}");
            Check("окно: файл сессии книги записан",
                File.Exists(Path.Combine(root, @".novel-editor\session.json")));

            window.GoToChapter(1);
            window.GoToChapter(0);
            Check("окно: глава открылась на сохранённой странице и с сохранённым курсором",
                window.IsPaginated && window.PageIndex == pageNow && window.AbsoluteCaretForTest() == caretNow,
                $"страница {window.PageIndex}, курсор {window.AbsoluteCaretForTest()} — ожидалось страница {pageNow}, курсор {caretNow}");

            int backGuard = 0;
            while (window.IsPaginated && window.PageIndex > 0 && backGuard++ < 60) window.GoToPage(-1);
            window.TogglePaginationMode();

            // В plain-книге Ctrl+C остаётся обычным копированием: HTML нужен только для markdown.
            window.GoToChapter(0);
            window.SelectAllForTest();
            Check("окно: plain-книга копируется как текст", !window.CopySelectionForTest(),
                $"формат книги: {window.Book.TextFormat}");

            // Снимки интерфейса: окно видно без человека, их можно посмотреть глазами.
            string shotDir = Path.Combine(Path.GetTempPath(), "novel-editor-shots");
            Directory.CreateDirectory(shotDir);

            void SaveShot(FrameworkElement element, string path)
            {
                if (element is Window target && target.Opacity < 0.9)
                {
                    // невидимое проверкой окно рисуем по его содержимому: иначе кадр получился прозрачным
                    SaveShot((FrameworkElement)target.Content, path);
                    return;
                }

                element.UpdateLayout();
                var dpi = VisualTreeHelper.GetDpi(element);
                int width = Math.Max(1, (int)Math.Ceiling(element.ActualWidth * dpi.DpiScaleX));
                int height = Math.Max(1, (int)Math.Ceiling(element.ActualHeight * dpi.DpiScaleY));

                var bitmap = new RenderTargetBitmap(width, height, dpi.DpiScaleX * 96, dpi.DpiScaleY * 96, PixelFormats.Pbgra32);
                bitmap.Render(element);

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var stream = File.Create(path)) encoder.Save(stream);

                Check("снимок " + Path.GetFileName(path), width > 100 && height > 100, $"{width}x{height}");
            }

            // Снимки показываем в обычном виде программы: фон с рисунком по умолчанию.
            window.GlobalSettings.BackgroundImage = Backdrop.DefaultImageToken;
            window.GlobalSettings.BackgroundImageOpacity = 0.45;
            window.ApplySettingsNow();

            window.SimulatePointerIdle();
            Check("окно: панель навигации прячется в покое", !window.NavigationPanelVisible);
            SaveShot(window, Path.Combine(shotDir, "01-writing-mode.png"));

            window.RevealNavigationPanel();
            Check("окно: панель навигации по движению мыши", window.NavigationPanelVisible);
            SaveShot(window, Path.Combine(shotDir, "02-navigation-panel.png"));

            window.SetFullscreenMode(true);
            window.RevealNavigationPanel();
            SaveShot(window, Path.Combine(shotDir, "03-fullscreen.png"));
            window.SetFullscreenMode(false);

            window.GoToChapter(0);
            window.TogglePaginationMode();
            window.RevealNavigationPanel();
            Check("окно: длинная глава разбита на страницы", window.PageCount >= 2, $"страниц: {window.PageCount}");
            SaveShot(window, Path.Combine(shotDir, "04-paginated.png"));
            window.TogglePaginationMode();
            Check("окно: обычный редактор после снимков", !window.IsPaginated && !window.IsFullscreen);

            list.Show();
            settings.Show();
            insert.Show();
            replacements.Show();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
            SaveShot(list, Path.Combine(shotDir, "05-chapter-list.png"));
            SaveShot(settings, Path.Combine(shotDir, "06-settings.png"));
            settings.ScrollSettingsForTest();
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.Loaded);
            SaveShot(settings, Path.Combine(shotDir, "07-settings-modes.png"));
            SaveShot((FrameworkElement)insert.Content, Path.Combine(shotDir, "08-insert-chapter.png"));
            SaveShot(replacements, Path.Combine(shotDir, "09-replacements.png"));
            list.Close();
            settings.Close();
            insert.Close();
            replacements.Close();

            // Автозамена при живом наборе: «-- » становится «— », «...» — «…», «(c)» — «©».
            // Проверка идёт после снимков, чтобы кадры оставались обычным видом программы.
            bool replaceWasOn = window.GlobalSettings.AutoReplaceEnabled;
            window.GlobalSettings.AutoReplaceEnabled = true;
            window.TypeTextAtCaretForTest("он сказал-- это верно... (c)");
            string typedOn = Tail(window.ActiveEditorText());
            Check("окно: автозамена срабатывает при наборе в редакторе",
                typedOn.Contains("он сказал— это верно… ©") && !typedOn.Contains("он сказал--"), typedOn);

            window.GlobalSettings.AutoReplaceEnabled = false;
            window.TypeTextAtCaretForTest("конец главы-- тут замены нет");
            string typedOff = Tail(window.ActiveEditorText());
            Check("окно: выключенная автозамена не трогает набранный текст",
                typedOff.EndsWith("конец главы-- тут замены нет"), typedOff);
            window.GlobalSettings.AutoReplaceEnabled = replaceWasOn;

            // Форматирование разметки в markdown-книге: ** и * форматируют текст, но сами символы
            // остаются в тексте; заголовки отличаются кеглем; фичу можно выключить в общих настройках.
            new SettingsService().SaveBook(markupRoot, new BookSettings
            {
                TextFormat = TextFormatKind.Markdown,
                MarkdownLayout = MarkdownLayoutKind.MultipleFiles
            });
            string markupChapter = "# Первый заголовок\n"
                + "##### Пятый заголовок\n"
                + "Обычный абзац со **жирным словом** и *курсивом* внутри.\n";
            File.WriteAllText(Path.Combine(markupRoot, "Глава 001.md"), markupChapter);

            window.OpenBook(markupRoot, false);
            window.GlobalSettings.ShowMarkdownMarkup = true;
            window.ApplySettingsNow();

            var shown = window.EditorRunsForTest();
            double ordinarySize = shown.First(run => run.Level == 0).Size;
            double firstHeadingSize = shown.First(run => run.Level == 1).Size;
            double fifthHeadingSize = shown.First(run => run.Level == 5).Size;

            Check("окно: в markdown-книге ** и * форматируют текст, оставаясь в нём сами",
                window.ActiveEditorText().Contains("Обычный абзац со **жирным словом** и *курсивом* внутри")
                && shown.Any(run => run.Text == "жирным словом" && run.Bold && !run.Italic)
                && shown.Any(run => run.Text == "курсивом" && run.Italic && !run.Bold)
                && shown.Count(run => run.Text == "**" && !run.Bold) == 2
                && shown.Count(run => run.Text == "*" && !run.Bold && !run.Italic) == 2,
                string.Join("|", shown.Select(run => run.Text + (run.Bold ? "\u201C" : ""))));

            Check("окно: H1 чуть крупнее обычного текста, H5 мельче его, и оба жирные",
                firstHeadingSize > ordinarySize && firstHeadingSize < ordinarySize * 1.4
                && fifthHeadingSize < ordinarySize
                && shown.Where(run => run.Level > 0).All(run => run.Bold)
                && shown.Any(run => run.Text == "# Первый заголовок") && shown.Any(run => run.Text == "##### Пятый заголовок"),
                $"{firstHeadingSize} > {ordinarySize} > {fifthHeadingSize}");

            window.GoNextChapter();
            window.TypeTextAtCaretForTest("жирное слово");
            int typedLength = window.ActiveEditorText().Length;
            window.SelectRangeForTest(0, typedLength);
            window.ToggleBoldForTest();
            string bolded = window.ActiveEditorText();
            var boldRuns = window.EditorRunsForTest();
            Check("окно: Ctrl+B в markdown-книге оборачивает выделенное в ** и делает его жирным",
                bolded == "**жирное слово**"
                && boldRuns.Any(run => run.Text == "жирное слово" && run.Bold)
                && boldRuns.Count(run => run.Text == "**") == 2,
                bolded);

            window.SelectRangeForTest(0, bolded.Length);
            window.ToggleBoldForTest();
            Check("окно: второй Ctrl+B снимает ** и текст снова обычный",
                window.ActiveEditorText() == "жирное слово" && window.EditorRunsForTest().All(run => !run.Bold),
                window.ActiveEditorText());

            window.SelectRangeForTest(0, window.ActiveEditorText().Length);
            window.ToggleItalicForTest();
            string italicised = window.ActiveEditorText();
            Check("окно: Ctrl+I оборачивает выделенное в одиночные * и ставит курсив",
                italicised == "*жирное слово*"
                && window.EditorRunsForTest().Any(run => run.Text == "жирное слово" && run.Italic && !run.Bold),
                italicised);

            // Жирный поверх курсива: Ctrl+B по выделению «*слово*» даёт «***слово***»,
            // и текст становится сразу и жирным, и курсивным. Символы разметки остаются в тексте.
            window.SelectRangeForTest(0, italicised.Length);
            window.ToggleBoldForTest();
            string bothText = window.ActiveEditorText();
            var bothRuns = window.EditorRunsForTest();
            Check("окно: Ctrl+B поверх курсива даёт ***слово*** — текст сразу жирный и курсивный",
                bothText == "***жирное слово***"
                && bothRuns.Any(run => run.Text == "жирное слово" && run.Bold && run.Italic)
                && bothRuns.Count(run => run.Text == "***" && !run.Bold && !run.Italic) == 2,
                bothText);

            // Снятие работает по слоям: Ctrl+I убирает слой курсива, жирный остаётся.
            window.SelectRangeForTest(0, bothText.Length);
            window.ToggleItalicForTest();
            string boldOnly = window.ActiveEditorText();
            Check("окно: Ctrl+I по ***слово*** снимает только слой курсива — остаётся ** и жирный",
                boldOnly == "**жирное слово**"
                && window.EditorRunsForTest().Any(run => run.Text == "жирное слово" && run.Bold && !run.Italic),
                boldOnly);

            window.SelectRangeForTest(0, boldOnly.Length);
            window.ToggleItalicForTest();
            window.SelectRangeForTest(0, window.ActiveEditorText().Length);
            window.ToggleBoldForTest();
            Check("окно: Ctrl+B по ***слово*** снимает слой жирного — остаётся * и курсив",
                window.ActiveEditorText() == "*жирное слово*"
                && window.EditorRunsForTest().Any(run => run.Text == "жирное слово" && run.Italic && !run.Bold),
                window.ActiveEditorText());

            window.SelectRangeForTest(0, italicised.Length);
            window.ToggleItalicForTest();
            window.GoNextChapter();
            window.ToggleBoldForTest();
            Check("окно: Ctrl+B без выделения просто вставляет пустые ** туда, где курсор",
                window.ActiveEditorText() == "****" && window.CaretOffsetNow == 2,
                $"{Tail(window.ActiveEditorText())} курсор {window.CaretOffsetNow}");

            window.TypeTextAtCaretForTest("\n### Живой заголовок");
            var liveRuns = window.EditorRunsForTest();
            Check("окно: заголовок форматируется сразу при наборе, решётки остаются в тексте",
                window.ActiveEditorText().Contains("### Живой заголовок")
                && liveRuns.Any(run => run.Level == 3 && run.Bold && run.Text == "### Живой заголовок")
                && liveRuns.Any(run => run.Level == 0 && !run.Bold),
                Tail(window.ActiveEditorText()));

            window.GoToChapter(0);
            window.GlobalSettings.ShowMarkdownMarkup = false;
            window.ApplySettingsNow();
            var hidden = window.EditorRunsForTest();
            Check("окно: выключенное форматирование разметки делает весь текст обычным, текст главы не меняется",
                window.ActiveEditorText().Contains("**жирным словом**")
                && hidden.All(run => !run.Bold && !run.Italic && run.Level == 0)
                && hidden.Select(run => run.Size).Distinct().Count() == 1,
                $"{hidden.Count} кусков, кеглей: {hidden.Select(run => run.Size).Distinct().Count()}");

            var settingsClone = window.GlobalSettings.Clone();
            var markupSettings = new SettingsWindow(service, settingsClone, window.Book.Clone(), null);
            Check("окно настроек: чекбокс форматирования разметки отражает настройку и отдаёт её обратно",
                markupSettings.MarkupCheckForTest == settingsClone.ShowMarkdownMarkup
                && markupSettings.CollectForTest() && settingsClone.ShowMarkdownMarkup == false,
                $"чекбокс {markupSettings.MarkupCheckForTest}, после сбора {settingsClone.ShowMarkdownMarkup}");

            window.GlobalSettings.ShowMarkdownMarkup = true;
            window.ApplySettingsNow();
            var backOn = window.EditorRunsForTest();
            Check("окно: включённое обратно форматирование возвращается без правки текста главы",
                window.ActiveEditorText().Contains("**жирным словом**")
                && backOn.Any(run => run.Level == 1 && run.Bold)
                && backOn.Any(run => run.Text == "жирным словом" && run.Bold),
                Tail(window.ActiveEditorText()));

            window.SavePositionForTest();
            // Имя файла глава получает своё (шаблон языка), поэтому ищем файл по её тексту.
            string savedChapter = Directory.GetFiles(markupRoot, "*.md")
                .Select(File.ReadAllText)
                .Select(text => text.Replace("\r\n", "\n").TrimEnd('\n'))
                .FirstOrDefault(text => text.Contains("Первый заголовок")) ?? "<файл главы не найден>";
            Check("окно: форматирование разметки не меняет файл главы — те же ** и # в файле",
                savedChapter == markupChapter.TrimEnd('\n'),
                Tail(savedChapter));

            // Пересчёт кеглей при смене внешнего вида не должен менять текст и не должен ронять
            // редактор: раньше абзац под курсором перерисовывался посреди перечисления абзацев,
            // и перечисление падало («Семейство изменено, выполнение операции перечисления невозможно»).
            bool autoReplaceWasOn = window.GlobalSettings.AutoReplaceEnabled;
            double fontSizeWas = window.GlobalSettings.FontSize;
            window.GlobalSettings.AutoReplaceEnabled = false;
            window.GoToChapter(0);
            window.TypeTextAtCaretForTest("\nон сказал-- это верно");
            string beforeAppearance = window.ActiveEditorText();
            window.GlobalSettings.AutoReplaceEnabled = true;
            window.GlobalSettings.FontSize = fontSizeWas + 3;
            window.ApplySettingsNow();
            var sizedRuns = window.EditorRunsForTest();
            string afterAppearance = window.ActiveEditorText();
            Check("окно: смена внешнего вида не переписывает абзац под курсором",
                afterAppearance == beforeAppearance
                && !afterAppearance.Contains("— это верно")
                && sizedRuns.Where(run => run.Level == 0).All(run => run.Size > ordinarySize + 1)
                && sizedRuns.Any(run => run.Level == 1 && run.Bold && run.Size > ordinarySize + 1),
                $"{Tail(afterAppearance)} / кегль {sizedRuns.FirstOrDefault(run => run.Level == 0).Size} против {ordinarySize}");
            window.GlobalSettings.AutoReplaceEnabled = autoReplaceWasOn;
            window.GlobalSettings.FontSize = fontSizeWas;
            window.ApplySettingsNow();

            window.OpenBook(root, false);

            // Повторное открытие той же папки: текст, глава и курсор берутся из сохранённой сессии.
            int chaptersBeforeReopen = window.Chapters.Count;
            window.OpenBook(root, false);

            int reopenedNumber = window.Chapters[window.CurrentIndex].Number;
            var reopenedPosition = window.SavedPositionFor(reopenedNumber);

            Check("окно: после повторного открытия книга прочитана",
                window.Chapters.Count == chaptersBeforeReopen && window.ActiveEditorText().Contains("Проверка переполнения"),
                $"глав: {window.Chapters.Count}, в редакторе: {window.ActiveEditorText()}");
            Check("окно: после повторного открытия курсор восстановлен",
                reopenedPosition is not null && window.CaretOffsetNow == reopenedPosition.CaretOffset,
                $"курсор {window.CaretOffsetNow}, в сессии {reopenedPosition?.CaretOffset.ToString() ?? "нет"}");
            Check("окно: повторное открытие файлов не трогает",
                window.MigrationNote is null && File.Exists(Path.Combine(root, "ch001.txt")) && File.Exists(Path.Combine(root, "ch002.txt")),
                window.MigrationNote ?? BookFiles(root));
        }
        catch (Exception error)
        {
            failed++;
            Console.WriteLine("  FAIL исключение: " + error.Message);
            Console.WriteLine(error);
        }
        finally
        {
            try { window?.Close(); } catch (Exception) { }

            try
            {
                if (hadSettings && File.Exists(backupPath)) File.Copy(backupPath, globalPath, true);
                else if (!hadSettings) File.Delete(globalPath);

                if (File.Exists(backupPath)) File.Delete(backupPath);
            }
            catch (Exception)
            {
                // восстановление настроек не должно влиять на результат проверки
            }

            try { Directory.Delete(markupRoot, true); } catch (Exception) { }
            try { Directory.Delete(root, true); } catch (Exception) { }
        }

        Console.WriteLine(Loc.T("Check.Summary", passed, failed));
        return failed == 0 ? 0 : 1;
    }
}
