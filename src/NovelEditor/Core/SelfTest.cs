using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using Documents = System.Windows.Documents;

namespace NovelEditor.Core;

/// <summary>
/// автотест без интерфейса: загрузка/сохранение глав, все три способа хранения и экспорт FB2.
/// Запуск: NovelEditor.exe --selftest [папка]
/// </summary>
public static class SelfTest
{
    public static int Run(string? overrideFolder)
    {
        try { Console.OutputEncoding = Encoding.UTF8; } catch (Exception) { /* консоль может быть недоступна */ }

        // Язык тестов зафиксирован: часть проверяемых строк зависит от языка интерфейса.
        Loc.SetLanguage(Loc.DefaultLanguageCode);

        var root = overrideFolder ?? Path.Combine(Path.GetTempPath(), "novel-editor-selftest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(root);

        var passed = 0;
        var failed = 0;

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
                Console.WriteLine($"  FAIL {name}{(detail is null ? "" : " — " + detail)}");
            }
        }

        static string Names(string folder) =>
            string.Join(", ", Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.OrdinalIgnoreCase));

        static string Bodies(IReadOnlyList<Chapter> chapters) =>
            string.Join(" | ", chapters.Select(c => $"[{c.Number}] {c.Body.Replace("\n", "\\n")}"));

        static int OffsetOf(string htmlFormat, string field)
        {
            var match = System.Text.RegularExpressions.Regex.Match(htmlFormat, field + ":(\\d{8})");
            return match.Success ? int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : -1;
        }

        static string SliceOf(byte[] bytes, int from, int to)
        {
            if (from < 0 || to <= from || to > bytes.Length) return string.Empty;
            return System.Text.Encoding.UTF8.GetString(bytes, from, to - from);
        }

        Console.WriteLine(Loc.T("Check.SelfTestHeader", root));

        var settingsService = new SettingsService();

        // 1. plain text: файл на главу, канонические имена ch001.txt
        {
            var folder = Path.Combine(root, "plain");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Глава 001.txt"), "Первая глава.\nВторой абзац.\n");
            File.WriteAllText(Path.Combine(folder, "Глава 002.txt"), "Вторая глава");

            var book = new BookSettings { TextFormat = TextFormatKind.PlainText, ChapterTitleTemplate = "Глава XXX", TitleFromFirstLine = false };
            var store = ChapterStoreFactory.Create(folder, settingsService, book);
            var chapters = store.Load();

            Check("plain: найдены 2 главы", chapters.Count == 2, $"найдено {chapters.Count}");
            Check("plain: порядок по номеру", chapters.Count == 2 && chapters[0].Number == 1 && chapters[1].Number == 2);
            Check("plain: текст без изменений", chapters.Count == 2 && chapters[1].Body == "Вторая глава");

            chapters[1].Body = "Вторая глава (исправлено).";
            store.Save(chapters[1]);
            var reloaded = store.Load();
            Check("plain: сохранение", reloaded.Count == 2 && reloaded[1].Body == "Вторая глава (исправлено).");
            Check("plain: файл главы назван канонически (ch002.txt)",
                  File.Exists(Path.Combine(folder, "ch002.txt")) && !File.Exists(Path.Combine(folder, "Глава 002.txt")),
                  Names(folder));

            var created = store.CreateChapter(3);
            Check("plain: новая глава — ch003.txt",
                  Path.GetFileName(created.Key) == "ch003.txt" && store.Load().Count == 3,
                  Path.GetFileName(created.Key));

            var inserted = store.InsertChapter(2);
            var afterInsert = store.Load();
            Check("plain: вставка — новая глава занимает ch002.txt",
                  Path.GetFileName(inserted.Key) == "ch002.txt" && inserted.Number == 2, Names(folder));
            Check("plain: вставка — нумерация последующих файлов сдвинута",
                  afterInsert.Count == 4 && afterInsert[1].Number == 2 && afterInsert[2].Number == 3 && afterInsert[3].Number == 4
                  && File.Exists(Path.Combine(folder, "ch003.txt")) && File.Exists(Path.Combine(folder, "ch004.txt")),
                  Names(folder));
            Check("plain: вставка — тексты глав не перепутаны",
                  afterInsert.Count == 4
                  && afterInsert[0].Body.StartsWith("Первая глава", StringComparison.Ordinal)
                  && afterInsert[1].Body.Length == 0
                  && afterInsert[2].Body == "Вторая глава (исправлено)."
                  && afterInsert[3].Body.Length == 0,
                  Bodies(afterInsert));

            store.DeleteChapter(afterInsert[1]);
            var afterDelete = store.Load();
            Check("plain: удаление пустой главы — нумерация файлов возвращается",
                  afterDelete.Count == 3 && afterDelete[1].Number == 2
                  && afterDelete[1].Body == "Вторая глава (исправлено)."
                  && File.Exists(Path.Combine(folder, "ch002.txt"))
                  && !File.Exists(Path.Combine(folder, "ch004.txt")),
                  Names(folder));

            store.Save(afterDelete[0]);
            Check("plain: все файлы канонические",
                  File.Exists(Path.Combine(folder, "ch001.txt")) && !File.Exists(Path.Combine(folder, "Глава 001.txt")),
                  Names(folder));

            var issues = BookFolderInspector.Inspect(folder, book, settingsService);
            Check("plain: проверка папки без ошибок", !BookFolderInspector.HasErrors(issues), BookFolderInspector.Summarize(issues));
        }

        // 2. markdown: несколько файлов, канонические имена ch001.md
        {
            var folder = Path.Combine(root, "md-multi");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Глава 001.md"), "# Глава 001\nТекст **первой** главы.\n");
            File.WriteAllText(Path.Combine(folder, "Глава 002.md"), "# Пролог\nТекст *второй* главы.\n");

            var book = new BookSettings { TextFormat = TextFormatKind.Markdown, MarkdownLayout = MarkdownLayoutKind.MultipleFiles, ChapterTitleTemplate = "Глава XXX" };
            var store = ChapterStoreFactory.Create(folder, settingsService, book);
            var chapters = store.Load();

            Check("md-multi: 2 главы", chapters.Count == 2, $"найдено {chapters.Count}");
            Check("md-multi: служебная строка-разделитель отделена от тела",
                  chapters.Count == 2 && chapters[0].Body == "Текст **первой** главы." && chapters[0].Heading == "Глава 001",
                  chapters.Count > 0 ? chapters[0].Body : "нет глав");
            Check("md-multi: собственный заголовок автора остаётся текстом главы",
                  chapters.Count == 2 && chapters[1].Body == "# Пролог\nТекст *второй* главы." && chapters[1].Heading is null,
                  chapters.Count > 1 ? chapters[1].Body : "нет второй главы");

            chapters[0].Body = "Текст **первой** главы (исправлено).";
            store.Save(chapters[0]);
            var raw = File.ReadAllText(Path.Combine(folder, "ch001.md"));
            Check("md-multi: в файле главы только её текст (ch001.md)",
                  raw == "Текст **первой** главы (исправлено).\n", raw);

            var inserted = store.InsertChapter(1);
            var afterInsert = store.Load();
            Check("md-multi: вставка — файлы сдвинуты (ch001…ch003.md)",
                  Path.GetFileName(inserted.Key) == "ch001.md"
                  && afterInsert.Count == 3 && afterInsert[2].Number == 3
                  && File.Exists(Path.Combine(folder, "ch002.md")) && File.Exists(Path.Combine(folder, "ch003.md"))
                  && !File.Exists(Path.Combine(folder, "Глава 002.md")),
                  Names(folder));
            Check("md-multi: после вставки тексты своих глав",
                  afterInsert.Count == 3
                  && afterInsert[0].Body.Length == 0
                  && afterInsert[1].Body == "Текст **первой** главы (исправлено)."
                  && afterInsert[2].Body == "# Пролог\nТекст *второй* главы.",
                  Bodies(afterInsert));

            store.DeleteChapter(afterInsert[0]);
            var afterDelete = store.Load();
            Check("md-multi: удаление пустой главы — имена файлов обратно",
                  afterDelete.Count == 2 && afterDelete[0].Number == 1
                  && afterDelete[0].Body == "Текст **первой** главы (исправлено)."
                  && File.Exists(Path.Combine(folder, "ch001.md")) && File.Exists(Path.Combine(folder, "ch002.md")),
                  Names(folder));

            var issues = BookFolderInspector.Inspect(folder, book, settingsService);
            Check("md-multi: проверка папки без ошибок", !BookFolderInspector.HasErrors(issues), BookFolderInspector.Summarize(issues));
        }

        // 3. markdown: один файл book.md, разделитель главы не зависит от шаблона названия
        {
            var folder = Path.Combine(root, "md-single");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "book.md"), "# Глава 001\nОдна\n# Глава 002\n# Пролог\nДве\n");

            var book = new BookSettings { TextFormat = TextFormatKind.Markdown, MarkdownLayout = MarkdownLayoutKind.SingleFile, ChapterTitleTemplate = "Глава XXX" };
            var store = ChapterStoreFactory.Create(folder, settingsService, book);
            var chapters = store.Load();

            Check("md-single: 2 главы", chapters.Count == 2, $"найдено {chapters.Count}");
            Check("md-single: тела глав (свой заголовок не съеден)",
                  chapters.Count == 2 && chapters[0].Body.Trim() == "Одна" && chapters[1].Body.Trim() == "# Пролог\nДве",
                  Bodies(chapters));

            chapters[0].Body = "Одна, исправлено";
            store.Save(chapters[0]);
            var reloaded = store.Load();
            Check("md-single: сохранение без склейки",
                  reloaded.Count == 2 && reloaded[0].Body.Trim() == "Одна, исправлено" && reloaded[1].Body.Trim() == "# Пролог\nДве",
                  File.ReadAllText(Path.Combine(folder, ChapterFiles.BookFileName)));

            var inserted = store.InsertChapter(1);
            var afterInsert = store.Load();
            var bookRaw = File.ReadAllText(Path.Combine(folder, ChapterFiles.BookFileName));
            Check("md-single: вставка сдвигает разделители и нумерацию",
                  inserted.Number == 1 && afterInsert.Count == 3 && afterInsert[0].Body.Length == 0
                  && afterInsert[1].Body.Trim() == "Одна, исправлено" && afterInsert[2].Number == 3
                  && bookRaw.Contains("# ch001\n") && bookRaw.Contains("# ch002\n") && bookRaw.Contains("# ch003\n"),
                  bookRaw);

            store.DeleteChapter(afterInsert[0]);
            var afterDelete = store.Load();
            Check("md-single: удаление пустой главы — разделители обратно",
                  afterDelete.Count == 2 && afterDelete[0].Body.Trim() == "Одна, исправлено"
                  && !File.ReadAllText(Path.Combine(folder, ChapterFiles.BookFileName)).Contains("# ch003\n"),
                  File.ReadAllText(Path.Combine(folder, ChapterFiles.BookFileName)));

            var created = store.CreateChapter(3);
            Check("md-single: новая глава", store.Load().Count == 3);
            store.DeleteChapter(created);
            Check("md-single: удаление главы", store.Load().Count == 2);

            var issues = BookFolderInspector.Inspect(folder, book, settingsService);
            Check("md-single: проверка папки без ошибок", !BookFolderInspector.HasErrors(issues), BookFolderInspector.Summarize(issues));
        }

        // 4. проверка папки с двумя книгами
        {
            var folder = Path.Combine(root, "mixed");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Глава 001.txt"), "текст");
            File.WriteAllText(Path.Combine(folder, "book.md"), "# Глава 001\nтекст");

            var book = new BookSettings { TextFormat = TextFormatKind.PlainText };
            var issues = BookFolderInspector.Inspect(folder, book, settingsService);
            Check("mixed: смешанные форматы отклонены", BookFolderInspector.HasErrors(issues), BookFolderInspector.Summarize(issues));
        }

        // 4.1 миграция старых имён файлов к каноническим
        {
            var folder = Path.Combine(root, "migrate");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "Глава 001.md"), "# Глава 001\n# Пролог\nГлавная героиня\n");

            var book = new BookSettings
            {
                TextFormat = TextFormatKind.Markdown,
                MarkdownLayout = MarkdownLayoutKind.SingleFile,
                ChapterTitleTemplate = "Глава XXX",
                TitleFromFirstLine = false
            };

            var outcome = BookMigrator.EnsureCanonical(folder, settingsService, book);
            Check("миграция: папка приведена к book.md", outcome.Changed && outcome.Problem is null, outcome.Problem ?? outcome.Message ?? "");

            var bookRaw = File.Exists(Path.Combine(folder, ChapterFiles.BookFileName))
                ? File.ReadAllText(Path.Combine(folder, ChapterFiles.BookFileName))
                : "файла book.md нет";
            Check("миграция: текст главы сохранён, разделитель канонический",
                  bookRaw == "# ch001\n# Пролог\nГлавная героиня\n", bookRaw);
            Check("миграция: старый файл убран из папки книги",
                  !File.Exists(Path.Combine(folder, "Глава 001.md")), Names(folder));
            Check("миграция: старый файл лежит в корзине",
                  Directory.Exists(settingsService.TrashDirectory(folder))
                  && Directory.GetFiles(settingsService.TrashDirectory(folder)).Any(f => Path.GetFileName(f).Contains("Глава 001.md", StringComparison.OrdinalIgnoreCase)),
                  Names(folder));

            var again = BookMigrator.EnsureCanonical(folder, settingsService, book);
            Check("миграция: повторный запуск ничего не меняет", !again.Changed && again.Problem is null, again.Message ?? again.Problem ?? "");

            var chapters = ChapterStoreFactory.Create(folder, settingsService, book).Load();
            Check("миграция: сохранённый текст виден в редакторе",
                  chapters.Count == 1 && chapters[0].Body == "# Пролог\nГлавная героиня",
                  chapters.Count == 1 ? chapters[0].Body : "глав не найдено");

            var plainFolder = Path.Combine(root, "migrate-plain");
            Directory.CreateDirectory(plainFolder);
            File.WriteAllText(Path.Combine(plainFolder, "Глава 001.txt"), "Текст главы.");
            File.WriteAllText(Path.Combine(plainFolder, "Глава 002.txt"), "Продолжение.");

            var plainBook = new BookSettings { TextFormat = TextFormatKind.PlainText, ChapterTitleTemplate = "Глава XXX" };
            var plainOutcome = BookMigrator.EnsureCanonical(plainFolder, settingsService, plainBook);
            Check("миграция plain: файлы переименованы в ch001.txt / ch002.txt",
                  plainOutcome.Changed
                  && File.Exists(Path.Combine(plainFolder, "ch001.txt"))
                  && File.Exists(Path.Combine(plainFolder, "ch002.txt"))
                  && !File.Exists(Path.Combine(plainFolder, "Глава 001.txt")),
                  Names(plainFolder));
            Check("миграция plain: содержимое файлов не изменилось",
                  File.ReadAllText(Path.Combine(plainFolder, "ch001.txt")) == "Текст главы.\n"
                  && File.ReadAllText(Path.Combine(plainFolder, "ch002.txt")) == "Продолжение.\n",
                  Names(plainFolder));
            Check("миграция plain: повторный запуск ничего не меняет",
                  !BookMigrator.EnsureCanonical(plainFolder, settingsService, plainBook).Changed);

            var conflict = Path.Combine(root, "migrate-conflict");
            Directory.CreateDirectory(conflict);
            File.WriteAllText(Path.Combine(conflict, "Глава 001.txt"), "текст");
            File.WriteAllText(Path.Combine(conflict, "book.md"), "# ch001\nтекст");

            var conflictOutcome = BookMigrator.EnsureCanonical(conflict, settingsService, plainBook);
            Check("миграция: две книги в одной папке не перепутываются",
                  !conflictOutcome.Changed && conflictOutcome.Problem is not null
                  && File.Exists(Path.Combine(conflict, "Глава 001.txt")) && File.Exists(Path.Combine(conflict, "book.md")),
                  conflictOutcome.Message ?? conflictOutcome.Problem ?? "");
        }

        // 4.2 шаблон названия главы и «брать название из первой строки» — только для экспорта
        {
            var folder = Path.Combine(root, "template-export-only");
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "ch001.txt"), "Пролог. Начало истории.\n");

            var book = new BookSettings
            {
                TextFormat = TextFormatKind.PlainText,
                ChapterTitleTemplate = "Раздел {n}",
                TitleFromFirstLine = true
            };

            var store = ChapterStoreFactory.Create(folder, settingsService, book);
            var chapters = store.Load();
            if (chapters.Count == 1)
            {
                chapters[0].Body = "Пролог. Начало истории.\nВторой абзац.";
                store.Save(chapters[0]);
            }

            var raw = File.Exists(Path.Combine(folder, "ch001.txt")) ? File.ReadAllText(Path.Combine(folder, "ch001.txt")) : Names(folder);
            Check("шаблон: на файлы главы шаблон не влияет", raw == "Пролог. Начало истории.\nВторой абзац.\n", raw);
            Check("шаблон: в папке книги только канонические файлы", Names(folder) == "ch001.txt", Names(folder));

            var template = new ChapterTemplate(book.ChapterTitleTemplate);
            var fromFirstLine = chapters.Count == 1 ? chapters[0].ResolveTitle(template, true) : "";
            var fromTemplate = chapters.Count == 1 ? chapters[0].ResolveTitle(template, false) : "";
            Check("шаблон: название главы используется только списком и экспортом",
                  fromFirstLine == "Пролог. Начало истории." && fromTemplate == "Раздел 001",
                  $"{fromFirstLine} / {fromTemplate}");

            var fb2 = Path.Combine(root, "template-export-only.fb2");
            Fb2Exporter.Export(fb2, chapters, new BookSettings
            {
                TextFormat = TextFormatKind.PlainText,
                ChapterTitleTemplate = "Глава XXX",
                TitleFromFirstLine = false,
                ExportAuthor = "Автор Тестовый",
                ExportTitle = "Книга про шаблон"
            }, new AppSettings());

            var fb2Xml = File.ReadAllText(fb2);
            Check("шаблон: в FB2 заголовок главы взят из шаблона", fb2Xml.Contains("Глава 001"), $"{fb2Xml.Length} байт");
        }

        // 5. экспорт FB2
        {
            var chapters = new List<Chapter>
            {
                new(1, "Первый абзац.\nВторой абзац с **жирным** и *курсивом*.", "a.txt", "Глава 001"),
                new(2, "## Внутренний заголовок\nТекст второй главы.", "b.txt", "Глава 002")
            };

            var book = new BookSettings
            {
                TextFormat = TextFormatKind.Markdown,
                ChapterTitleTemplate = "Глава XXX",
                ExportAuthorFirst = "Автор",
                ExportAuthorLast = "Тестовый",
                ExportTitle = "Тестовая книга",
                ExportGenre = "roman",
                ExportSequenceName = "Тестовая серия",
                ExportSequenceNumber = 3,
                ExportAnnotation = "Краткое описание книги."
            };
            book.Normalize();

            var app = new AppSettings();
            var path = Path.Combine(root, "export.fb2");
            Fb2Exporter.Export(path, chapters, book, app);

            var doc = XDocument.Load(path);
            var xml = doc.ToString();

            Check("fb2: файл создан", File.Exists(path));
            Check("fb2: корректный XML", doc.Root?.Name.LocalName == "FictionBook", doc.Root?.Name.ToString());
            Check("fb2: название книги", xml.Contains("Тестовая книга"));
            Check("fb2: автор разделён на имя и фамилию",
                xml.Contains("<first-name>Автор</first-name>") && xml.Contains("<last-name>Тестовый</last-name>"));
            Check("fb2: описание и заголовок книги по схеме",
                doc.Descendants().Any(e => e.Name.LocalName == "description")
                && doc.Descendants().Any(e => e.Name.LocalName == "title-info"));
            Check("fb2: язык книги", doc.Descendants().Any(e => e.Name.LocalName == "lang" && !string.IsNullOrWhiteSpace(e.Value)));
            Check("fb2: данные о создании документа",
                doc.Descendants().Any(e => e.Name.LocalName == "document-info")
                && xml.Contains("<program-used>Novel Editor</program-used>")
                && xml.Contains("<version>1.0</version>"));
            Check("fb2: серия и номер книги в серии",
                xml.Contains("<sequence name=\"Тестовая серия\" number=\"3\""));
            Check("fb2: 2 секции", doc.Descendants().Count(e => e.Name.LocalName == "section") >= 2);
            Check("fb2: strong/emphasis", xml.Contains("<strong>жирным</strong>") && xml.Contains("<emphasis>курсивом</emphasis>"));
            Check("fb2: заголовки внутри главы", xml.Contains("Внутренний заголовок"));

            string IdOfDocument(string file) =>
                XDocument.Load(file).Descendants().First(e => e.Name.LocalName == "id").Value;

            var again = Path.Combine(root, "export-again.fb2");
            Fb2Exporter.Export(again, chapters, book, app);
            Check("fb2: id документа не меняется при повторном экспорте", IdOfDocument(path) == IdOfDocument(again), IdOfDocument(path));

            // старые настройки книги: автор был записан одной строкой — переносим его в имя и фамилию
            var migrated = new BookSettings { ExportAuthor = "Старый Автор" };
            migrated.Normalize();
            Check("fb2: прежний автор одной строкой переносится в имя и фамилию",
                migrated.ExportAuthorFirst == "Старый" && migrated.ExportAuthorLast == "Автор" && migrated.ExportAuthor.Length == 0,
                $"{migrated.ExportAuthorFirst} / {migrated.ExportAuthorLast}");

            // если перенос ещё не сделан, автор одной строкой уходит в nickname
            var legacy = Path.Combine(root, "export-legacy.fb2");
            Fb2Exporter.Export(legacy, chapters, new BookSettings { ExportAuthor = "Старый Автор" }, app);
            Check("fb2: прежний одиночный автор остаётся в nickname",
                File.ReadAllText(legacy).Contains("<nickname>Старый Автор</nickname>"));

            // DOCX: тот же набор глав, тот же набор настроек книги
            var docx = Path.Combine(root, "export.docx");
            Check("docx: имя файла с расширением .docx", DocxExporter.SuggestedFileName("Тестовая книга") == "Тестовая книга.docx");
            DocxExporter.Export(docx, chapters, book, app);
            Check("docx: файл создан", File.Exists(docx));

            var bytes = File.ReadAllBytes(docx);
            Check("docx: файл начинается с сигнатуры zip", bytes.Length > 4 && bytes[0] == 0x50 && bytes[1] == 0x4B);

            using var package = ZipFile.OpenRead(docx);
            var parts = package.Entries.Select(entry => entry.FullName).ToList();
            Check("docx: все части пакета на месте",
                parts.Contains("[Content_Types].xml") && parts.Contains("_rels/.rels")
                && parts.Contains("word/document.xml") && parts.Contains("word/_rels/document.xml.rels")
                && parts.Contains("word/styles.xml") && parts.Contains("docProps/core.xml"),
                string.Join(", ", parts));

            string Part(string name)
            {
                var entry = package.GetEntry(name);
                if (entry is null) return string.Empty;

                using var stream = entry.Open();
                using var reader = new StreamReader(stream, new UTF8Encoding(false));
                return reader.ReadToEnd();
            }

            var main = Part("word/document.xml");
            var styles = Part("word/styles.xml");
            var core = Part("docProps/core.xml");

            Check("docx: документ читается как XML", XDocument.Parse(main).Root?.Name.LocalName == "document", main.Length + " байт");
            Check("docx: название книги стилем Title", main.Contains("<w:pStyle w:val=\"Title\"/>") && main.Contains("Тестовая книга"));
            Check("docx: серия и номер книги", main.Contains("Тестовая серия, № 3"));
            Check("docx: глава — заголовок Heading1", main.Contains("<w:pStyle w:val=\"Heading1\"/>"));
            Check("docx: заголовок markdown — стиль Heading2", main.Contains("<w:pStyle w:val=\"Heading2\"/>") && main.Contains("Внутренний заголовок"));
            Check("docx: жирный и курсив настоящие", main.Contains("<w:b/>") && main.Contains("<w:i/>"));
            Check("docx: отступ абзаца из настроек", main.Contains("<w:ind w:firstLineChars=\"500\"/>"));
            Check("docx: кегль редактора в стилях", styles.Contains("<w:sz w:val=\"34\"/>"));
            Check("docx: стили названия и заголовков", styles.Contains("w:styleId=\"Title\"") && styles.Contains("w:styleId=\"Heading1\""));
            Check("docx: метаданные книги",
                core.Contains("<dc:creator>Автор Тестовый</dc:creator>")
                && core.Contains("<dc:title>Тестовая книга</dc:title>")
                && core.Contains("Тестовая серия, № 3")
                && core.Contains("Краткое описание книги."));
            // Серия в свойствах пишется элементом dc:subject: Word объявляет файл
            // повреждённым, если в пакете появляется cp:subject, которого в схеме нет.
            Check("docx: серия записана элементом dc:subject",
                core.Contains("<dc:subject>") && !core.Contains("cp:subject"), core);
            Check("docx: каждая часть пакета — корректный XML",
                parts.All(name =>
                {
                    try { XDocument.Parse(Part(name)); return true; } catch (Exception) { return false; }
                }),
                string.Join(", ", parts));
        }

        // 6. разбивка на страницы
        {
            var longText = string.Join("\n", Enumerable.Repeat("Предложение, которое довольно длинное и переносится на несколько строк при узкой колонке. ", 8));
            var result = PageBreaker.Break(longText, new FontFamily("Segoe UI"), 17, 40, 1.45, 300, 500, 1.0);
            Check("pages: больше одной страницы", result.Pages.Count > 1, $"страниц {result.Pages.Count}, строк на странице {result.LinesPerPage}");

            var rebuilt = string.Concat(result.Pages.Select(p => longText.Substring(p.Start, p.Length)));
            var normalized = TextNewline.Normalize(longText);
            Check("pages: срезы покрывают весь текст", rebuilt.Replace("\n", "") == normalized.Replace("\n", ""));
        }

        // 7. сессия книги: глава, страница, курсор, прокрутка
        {
            var session = new BookSession();
            session.Remember(1, 15, 0, 0.0);
            session.Remember(3, 120, 2, 640.5);

            Check("сессия: помнены две главы и активная",
                  session.Positions.Count == 2 && session.ActiveChapterNumber == 3,
                  $"{session.Positions.Count} позиций, активная {session.ActiveChapterNumber}");
            Check("сессия: позиции упорядочены по номеру главы",
                  session.Positions[0].ChapterNumber == 1 && session.Positions[1].ChapterNumber == 3);

            session.ShiftFrom(2, +1);
            Check("сессия: вставка главы сдвигает позиции",
                  session.For(4)?.CaretOffset == 120 && session.For(4)?.PageIndex == 2 && session.ActiveChapterNumber == 4
                  && session.For(1)?.CaretOffset == 15,
                  string.Join(", ", session.Positions.Select(p => p.ChapterNumber)));

            session.DropChapter(1);
            session.ShiftFrom(2, -1);
            Check("сессия: удаление главы убирает её позицию и сдвигает остальные",
                  session.For(1) is null && session.For(3)?.PageIndex == 2 && session.For(3)?.ScrollOffset == 640.5
                  && session.ActiveChapterNumber == 3,
                  string.Join(", ", session.Positions.Select(p => p.ChapterNumber)));

            var folder = Path.Combine(root, "session");
            Directory.CreateDirectory(folder);
            settingsService.SaveSession(folder, session);
            var loaded = settingsService.LoadSession(folder);

            Check("сессия: сохранение и чтение файла .novel-editor\\session.json",
                  loaded.ActiveChapterNumber == 3 && loaded.Positions.Count == 1
                  && loaded.For(3)?.CaretOffset == 120 && loaded.For(3)?.PageIndex == 2 && loaded.For(3)?.ScrollOffset == 640.5,
                  File.Exists(settingsService.SessionPath(folder)) ? "session.json есть" : "session.json нет");

            Check("сессия: пустая папка не ломает чтение",
                  settingsService.LoadSession(Path.Combine(root, "нет-такой-папки")).Positions.Count == 0);
        }

        // 8. копирование в буфер обмена как HTML (markdown-книга)
        {
            var html = HtmlClipboard.ToHtml("# Пролог\nГлавная **героиня** и *курсив* & <символы>.\n\n## Дальше\nТекст.");
            Check("html: абзацы, заголовки, **жирный** и *курсив*",
                  html == "<h1>Пролог</h1><p>Главная <strong>героиня</strong> и <em>курсив</em> &amp; &lt;символы&gt;.</p><h2>Дальше</h2><p>Текст.</p>",
                  html);

            var bullet = HtmlClipboard.ToHtml("- один\n- два\n+ три");
            Check("html: маркированный список в <ul>",
                  bullet == "<ul><li>один</li><li>два</li><li>три</li></ul>",
                  bullet);

            var numbered = HtmlClipboard.ToHtml("1. первый\n2. второй\n3. третий");
            Check("html: нумерованный список в <ol>",
                  numbered == "<ol><li>первый</li><li>второй</li><li>третий</li></ol>",
                  numbered);

            var renumbered = HtmlClipboard.ToHtml("3) три\n4) четыре");
            Check("html: нумерованный список сохраняет начальный номер",
                  renumbered == "<ol start=\"3\"><li>три</li><li>четыре</li></ol>",
                  renumbered);

            var around = HtmlClipboard.ToHtml("Текст до.\n- раз\n- два\nТекст после.");
            Check("html: список отделяется от абзацев",
                  around == "<p>Текст до.</p><ul><li>раз</li><li>два</li></ul><p>Текст после.</p>",
                  around);

            var nested = HtmlClipboard.ToHtml("- раз\n  - вложенный\n    - ещё глубже\n- два");
            Check("html: вложенные списки",
                  nested == "<ul><li>раз<ul><li>вложенный<ul><li>ещё глубже</li></ul></li></ul></li><li>два</li></ul>",
                  nested);

            var switched = HtmlClipboard.ToHtml("1. раз\n2. два\n- пункт");
            Check("html: смена вида списка начинает новый список",
                  switched == "<ol><li>раз</li><li>два</li></ol><ul><li>пункт</li></ul>",
                  switched);

            var continued = HtmlClipboard.ToHtml("- первый пункт\n  продолжение пункта\n- второй пункт");
            Check("html: строка с отступом продолжает пункт списка",
                  continued == "<ul><li>первый пункт продолжение пункта</li><li>второй пункт</li></ul>",
                  continued);

            var loose = HtmlClipboard.ToHtml("- раз\n\n- два");
            Check("html: пустая строка внутри списка не рвёт список",
                  loose == "<ul><li>раз</li><li>два</li></ul>",
                  loose);

            var styled = HtmlClipboard.ToHtml("- **жирный** пункт & <символ>\n* *курсивный* пункт");
            Check("html: **жирный** и *курсив* внутри пунктов списка",
                  styled == "<ul><li><strong>жирный</strong> пункт &amp; &lt;символ&gt;</li><li><em>курсивный</em> пункт</li></ul>",
                  styled);

            var notLists = HtmlClipboard.ToHtml("*курсив* в начале — не список\n-1 тоже не список\n2.0 текст");
            Check("html: похожие строки списком не считаются",
                  notLists == "<p><em>курсив</em> в начале — не список</p><p>-1 тоже не список</p><p>2.0 текст</p>",
                  notLists);

            var headingAfter = HtmlClipboard.ToHtml("- раз\n## Заголовок\n- два");
            Check("html: заголовок закрывает список",
                  headingAfter == "<ul><li>раз</li></ul><h2>Заголовок</h2><ul><li>два</li></ul>",
                  headingAfter);

            var wrapped = HtmlClipboard.WrapFragment("<p>Текст</p>");
            var bytes = Encoding.UTF8.GetBytes(wrapped);
            int startHtml = OffsetOf(wrapped, "StartHTML");
            int startFragment = OffsetOf(wrapped, "StartFragment");
            int endFragment = OffsetOf(wrapped, "EndFragment");
            int endHtml = OffsetOf(wrapped, "EndHTML");

            Check("html: формат CF_HTML и границы фрагмента",
                  wrapped.StartsWith("Version:0.9\r\n", StringComparison.Ordinal)
                  && startHtml > 0 && startFragment > startHtml && endFragment > startFragment && endHtml == bytes.Length,
                  $"{startHtml}/{startFragment}/{endFragment}/{endHtml} из {bytes.Length}");
            Check("html: фрагмент вырезается по смещениям без потерь",
                  SliceOf(bytes, startFragment, endFragment) == "<p>Текст</p>",
                  SliceOf(bytes, startFragment, endFragment));

            var data = HtmlClipboard.BuildDataObject("Глава с **жирным** словом.");
            var clipboardHtml = data.GetData(DataFormats.Html) as string;
            var clipboardText = data.GetData(DataFormats.UnicodeText) as string;

            Check("html: в буфер кладутся и HTML, и обычный текст",
                  clipboardHtml is not null && clipboardHtml.Contains("<strong>жирным</strong>")
                  && clipboardHtml.StartsWith("Version:0.9", StringComparison.Ordinal)
                  && clipboardText == "Глава с **жирным** словом.",
                  clipboardHtml ?? "HTML не построен");

            var cyrillic = HtmlClipboard.WrapFragment("<p>Текст на русском: букв много</p>");
            var cyrillicBytes = Encoding.UTF8.GetBytes(cyrillic);
            Check("html: смещения посчитаны в байтах UTF-8",
                  OffsetOf(cyrillic, "EndFragment") < cyrillicBytes.Length
                  && SliceOf(cyrillicBytes, OffsetOf(cyrillic, "StartFragment"), OffsetOf(cyrillic, "EndFragment"))
                     == "<p>Текст на русском: букв много</p>",
                  $"{cyrillicBytes.Length} байт");

            var listData = HtmlClipboard.BuildDataObject("- пункт списка\n1. другой пункт");
            var listHtml = listData.GetData(DataFormats.Html) as string;
            Check("html: списки попадают и в буфер обмена",
                  listHtml is not null
                  && listHtml.Contains("<ul><li>пункт списка</li></ul><ol><li>другой пункт</li></ol>")
                  && listData.GetData(DataFormats.UnicodeText) as string == "- пункт списка\n1. другой пункт",
                  listHtml ?? "HTML не построен");

            // Строки списка доходят до конвертера такими, какими записаны в файле главы.
            var listSource = "- раз\n  продолжение раз\n1. два\n  продолжение два";
            var listDocument = EditorDocument.Build(
                listSource,
                new EditorAppearance(new System.Windows.Media.FontFamily("Segoe UI"), 16, 24, 1.2,
                    System.Windows.Media.Brushes.Black, System.Windows.Media.Brushes.Transparent),
                parseMarkdownInline: true);
            var listExtracted = EditorDocument.Extract(listDocument);
            Check("html: редактор отдаёт строки списка без изменений",
                  listExtracted == listSource,
                  listExtracted.Replace("\n", " ⏎ "));
            Check("html: список из текста главы становится <ul> и <ol>",
                  HtmlClipboard.ToHtml(listExtracted) == "<ul><li>раз продолжение раз</li></ul><ol><li>два продолжение два</li></ol>",
                  HtmlClipboard.ToHtml(listExtracted));
        }

        // 9. фон и границы настроек
        {
            Check("фон: проверка записи цвета",
                  Backdrop.LooksLikeColor("#FBFAF6") && Backdrop.LooksLikeColor("#abc")
                  && !Backdrop.LooksLikeColor("FBFAF6") && !Backdrop.LooksLikeColor("#GGGGGG"));

            var dark = Backdrop.Darken(Color.FromRgb(0xFB, 0xFA, 0xF6), 0.5);
            Check("фон: затемнение темнее и того же оттенка",
                  dark.R < 0xFB && dark.G < 0xFA && dark.B < 0xF6 && dark.A == 255,
                  $"#{dark.R:X2}{dark.G:X2}{dark.B:X2}");

            var art = Backdrop.CreateDefaultArt(Color.FromRgb(0xFB, 0xFA, 0xF6));
            var layers = (art.Drawing as DrawingGroup)?.Children.Count ?? 0;
            Check("фон: рисунок по умолчанию собран", layers >= 4, $"слоёв рисунка: {layers}");

            var guarded = new AppSettings
            {
                EditorHeightPercent = 4.0,
                BackgroundColor = "не цвет",
                BackgroundImageOpacity = -3,
                AutoSaveDelaySeconds = 0
            };
            guarded.Normalize();
            Check("настройки: значения приведены к разумным границам",
                  guarded.EditorHeightPercent <= 1.0 && guarded.BackgroundColor == "#FBFAF6"
                  && guarded.BackgroundImageOpacity >= 0.05 && guarded.AutoSaveDelaySeconds >= 1,
                  $"высота {guarded.EditorHeightPercent}, фон {guarded.BackgroundColor}, " +
                  $"прозрачность {guarded.BackgroundImageOpacity}, пауза {guarded.AutoSaveDelaySeconds}");
        }

        // 10. локализация: английский в исходниках, uk/ru — файлы перевода loc/*.json
        {
            var tableEn = Loc.StringsFor(AppLanguage.English);
            var tableUk = Loc.StringsFor(AppLanguage.Ukrainian);
            var tableRu = Loc.StringsFor(AppLanguage.Russian);

            Check("локализация: во всех трёх языках один и тот же набор строк",
                  tableEn.Count == tableUk.Count && tableEn.Count == tableRu.Count
                  && !tableEn.Keys.Any(key => !tableUk.ContainsKey(key) || !tableRu.ContainsKey(key))
                  && !tableUk.Keys.Any(key => !tableEn.ContainsKey(key))
                  && !tableRu.Keys.Any(key => !tableEn.ContainsKey(key)),
                  $"en {tableEn.Count}, uk {tableUk.Count}, ru {tableRu.Count}");

            Check("локализация: ни одна строка не пустая и не совпадает со своим ключом",
                  tableEn.All(pair => !string.IsNullOrWhiteSpace(pair.Value) && pair.Value != pair.Key)
                  && tableUk.All(pair => !string.IsNullOrWhiteSpace(pair.Value) && pair.Value != pair.Key)
                  && tableRu.All(pair => !string.IsNullOrWhiteSpace(pair.Value) && pair.Value != pair.Key));

            Check("локализация: uk и ru читаются из файлов перевода loc/*.json",
                  Loc.Languages.Count == 3
                  && Loc.StringsFile(AppLanguage.English) is null
                  && Loc.StringsFile(AppLanguage.Ukrainian)?.EndsWith(Path.Combine("loc", "uk.json")) == true
                  && Loc.StringsFile(AppLanguage.Russian)?.EndsWith(Path.Combine("loc", "ru.json")) == true
                  && File.Exists(Loc.StringsFile(AppLanguage.Ukrainian))
                  && File.Exists(Loc.StringsFile(AppLanguage.Russian)),
                  Loc.StringsFile(AppLanguage.Russian) ?? "файла перевода нет");

            Check("локализация: у каждого языка есть короткое и полное название",
                  Loc.Languages.All(language => !string.IsNullOrWhiteSpace(Loc.ShortName(language))
                      && !string.IsNullOrWhiteSpace(Loc.NativeName(language))
                      && Loc.ShortName(language) != Loc.NativeName(language)),
                  string.Join(", ", Loc.Languages.Select(language => $"{Loc.ShortName(language)} = {Loc.NativeName(language)}")));

            Check("автозамена: пара кавычек берётся из данных языка, а не из кода",
                  Loc.Info(AppLanguage.Russian).Quotes == ("\u00AB", "\u00BB")
                  && Loc.Info(AppLanguage.Ukrainian).Quotes == ("\u00AB", "\u00BB")
                  && Loc.Info(AppLanguage.English).Quotes == ("\u201C", "\u201D")
                  && AutoReplace.QuotePair(AppLanguage.Russian) == Loc.Info(AppLanguage.Russian).Quotes,
                  $"{Loc.Info(AppLanguage.Russian).OpenQuote}{Loc.Info(AppLanguage.Russian).CloseQuote} / " +
                  $"{Loc.Info(AppLanguage.English).OpenQuote}{Loc.Info(AppLanguage.English).CloseQuote}");

            // Файл перевода может быть испорчен человеком: язык исчезает, строки берутся английские.
            string ruPath = Loc.StringsFile(AppLanguage.Russian)!;
            string ruBackup = File.ReadAllText(ruPath);
            try
            {
                File.WriteAllText(ruPath, "{ это не json", new System.Text.UTF8Encoding(false));
                LocFiles.ForgetCache();
                Loc.SetLanguage(AppLanguage.Russian);
                string brokenTitle = Loc.T("Replacements.WindowTitle");

                Check("локализация: испорченный файл перевода не ломает программу",
                      !Loc.IsAvailable(AppLanguage.Russian) && Loc.Language == AppLanguage.English
                      && Loc.Languages.Count == 2
                      && brokenTitle == Loc.StringsFor(AppLanguage.English)["Replacements.WindowTitle"],
                      $"{Loc.Language} / {brokenTitle}");
            }
            finally
            {
                File.WriteAllText(ruPath, ruBackup, new System.Text.UTF8Encoding(false));
                LocFiles.ForgetCache();
                Loc.SetLanguage(Loc.DefaultLanguageCode);
            }

            Check("локализация: английский — язык по умолчанию, остальные читаются из настроек",
                  Loc.Language == AppLanguage.English && Loc.Code(Loc.FromCode(null)) == "en"
                  && Loc.Code(Loc.FromCode("uk")) == "uk" && Loc.Code(Loc.FromCode("ua")) == "uk"
                  && Loc.Code(Loc.FromCode("ru")) == "ru" && Loc.Code(Loc.FromCode("что-то")) == "en",
                  Loc.Code(Loc.Language));

            Check("локализация: шаблон названия главы зависит от языка",
                  Loc.DefaultChapterTemplate(AppLanguage.English) == "Chapter XXX"
                  && Loc.DefaultChapterTemplate(AppLanguage.Ukrainian) == "Розділ XXX"
                  && Loc.DefaultChapterTemplate(AppLanguage.Russian) == "Глава XXX"
                  && ChapterTemplate.DefaultTemplate == "Chapter XXX",
                  Loc.DefaultChapterTemplate());

            Loc.SetLanguage(AppLanguage.Russian);
            string becameRussian = Loc.LocalizeChapterTemplate("Chapter XXX");
            string keptCustom = Loc.LocalizeChapterTemplate("Раздел {n}");
            string fromEmpty = Loc.LocalizeChapterTemplate("   ");
            string wordsMany = Loc.T("Status.Words", 1234);
            string wordsOne = Loc.T("Status.Words", 1);
            Loc.SetLanguage(AppLanguage.Ukrainian);
            string ukrainianTitle = new ChapterTemplate(ChapterTemplate.DefaultTemplate).Render(7);
            string becameUkrainian = Loc.LocalizeChapterTemplate("Глава XXX");
            string wordsUkrainian = Loc.T("Status.Words", 5);
            Loc.SetLanguage(Loc.DefaultLanguageCode);
            string wordsEnglish = Loc.T("Status.Words", 1234);

            Check("локализация: типовой шаблон другого языка берётся текущим, самодельный не трогается",
                  becameRussian == "Глава XXX" && keptCustom == "Раздел {n}" && fromEmpty == "Глава XXX"
                  && becameUkrainian == "Розділ XXX",
                  $"{becameRussian} / {keptCustom} / {fromEmpty} / {becameUkrainian}");
            Check("локализация: название главы для списка строится шаблоном текущего языка",
                  ukrainianTitle == "Розділ 007", ukrainianTitle);
            Check("локализация: счётчик слов — одна форма на язык, без склонения числа",
                  wordsMany == "Слов: 1234" && wordsOne == "Слов: 1"
                  && wordsUkrainian == "Слів: 5" && wordsEnglish == "Words: 1234",
                  $"{wordsMany} / {wordsUkrainian} / {wordsEnglish}");

            var legacyFolder = Path.Combine(root, "legacy-names");
            Directory.CreateDirectory(legacyFolder);
            File.WriteAllText(Path.Combine(legacyFolder, "Глава 001.txt"), "Русская глава.");
            File.WriteAllText(Path.Combine(legacyFolder, "Chapter 002.txt"), "English chapter.");
            File.WriteAllText(Path.Combine(legacyFolder, "Розділ 003.txt"), "Українська глава.");
            var legacyBook = new BookSettings { TextFormat = TextFormatKind.PlainText };
            var legacyChapters = ChapterStoreFactory.Create(legacyFolder, settingsService, legacyBook).Load();
            Check("локализация: старые имена глав читаются независимо от языка интерфейса",
                  legacyChapters.Count == 3
                  && legacyChapters[0].Body.Contains("Русская") && legacyChapters[1].Body.Contains("English")
                  && legacyChapters[2].Body.Contains("Українська"),
                  $"{legacyChapters.Count} глав: " + string.Join(", ", legacyChapters.Select(c => Path.GetFileName(c.Key))));

            Check("локализация: подстановка работает и не оставляет скобок",
                  Loc.T("Check.ChapterLine", 4, "ch004.txt", 12, "text").Contains("ch004.txt")
                  && !Loc.T("Check.ChapterLine", 4, "ch004.txt", 12, "text").Contains("{0}")
                  && Loc.T("Inspect.TemplateNoToken", "abc").Contains("{n}")
                  && !Loc.T("Inspect.TemplateNoToken", "abc").Contains("{{")
                  && Loc.T("Settings.TemplateNeedsToken").Contains("{n}")
                  && Loc.T("Status.Done", "a.fb2").Contains("a.fb2"),
                  Loc.T("Inspect.TemplateNoToken", "abc"));
            Check("локализация: неизвестный ключ возвращается как есть",
                  Loc.T("NoSuch.Text.Key") == "NoSuch.Text.Key");
        }

        // 11. автозамена символов при вводе: «-- » → «— », «...» → «…», парные кавычки
        {
            var replaceRules = AutoReplace.DefaultRules();

            string dashTyped = AutoReplace.Apply("Сказал-- да.", replaceRules, false);
            string dashWord = AutoReplace.Apply("вот--то", replaceRules, false);
            string ellipsis = AutoReplace.Apply("Подожди...", replaceRules, false);
            string symbols = AutoReplace.Apply("(C) sign, (TM) mark, (r) registered", replaceRules, false);

            Check("автозамена: «-- » становится «— », как в Google Docs и MS Word",
                  dashTyped == "Сказал\u2014 да.", dashTyped);
            Check("автозамена: «--» и без пробела тоже становится тире",
                  dashWord == "вот\u2014то", dashWord);
            Check("автозамена: «...» становится «…»",
                  ellipsis == "Подожди\u2026", ellipsis);
            Check("автозамена: (c), (tm) и (r) становятся символами независимо от регистра",
                  symbols == "\u00A9 sign, \u2122 mark, \u00AE registered", symbols);

            var disabled = new List<AutoReplaceRule> { new AutoReplaceRule("--", "\u2014", false) };
            Check("автозамена: выключенное правило не действует",
                  AutoReplace.Apply("он-- она", disabled, false) == "он-- она"
                  && AutoReplace.CountEnabled(disabled) == 0);

            var twoRules = new List<AutoReplaceRule> { new AutoReplaceRule("a", "1"), new AutoReplaceRule("aX", "LONG") };
            Check("автозамена: самое длинное «из» применяется раньше короткого",
                  AutoReplace.Apply("aXb", twoRules, false) == "LONGb",
                  AutoReplace.Apply("aXb", twoRules, false));

            var collapseRules = new List<AutoReplaceRule> { new AutoReplaceRule("  ", string.Empty) };
            var spaceRules = new List<AutoReplaceRule> { new AutoReplaceRule("  ", " ") };
            Check("автозамена: пустое «в» убирает текст, правило «двойной пробел → одинарный» сворачивает его",
                  AutoReplace.Apply("a  b", collapseRules, false) == "ab"
                  && AutoReplace.Apply("a  b", spaceRules, false) == "a b",
                  $"{AutoReplace.Apply("a  b", collapseRules, false)} / {AutoReplace.Apply("a  b", spaceRules, false)}");

            Check("автозамена по умолчанию не ломает строки списка markdown",
                  AutoReplace.Apply("- пункт", replaceRules, false) == "- пункт"
                  && AutoReplace.Apply("1. пункт", replaceRules, false) == "1. пункт");

            string pairedQuotes = AutoReplace.Apply("он сказал \"привет\"", replaceRules, true);
            string apostrophe = AutoReplace.Apply("don't say \"no\"", replaceRules, true);
            Loc.SetLanguage(AppLanguage.Russian);
            string russianQuotes = AutoReplace.Apply("сказал \"да\"", AutoReplace.DefaultRules(), true);
            Loc.SetLanguage(Loc.DefaultLanguageCode);

            Check("автозамена: прямая кавычка становится парной",
                  pairedQuotes == "он сказал \u201Cпривет\u201D", pairedQuotes);
            Check("автозамена: апостроф внутри слова кавычку не открывает",
                  apostrophe == "don\u2019t say \u201Cno\u201D", apostrophe);
            Check("автозамена: для uk и ru кавычки берутся «ёлочками»",
                  russianQuotes == "сказал \u00ABда\u00BB", russianQuotes);

            var caretAfter = AutoReplace.ApplyWithCaret("a-- b", replaceRules, false, 5);
            var caretMiddle = AutoReplace.ApplyWithCaret("a-- b", replaceRules, false, 4);
            Check("автозамена с курсором: каретка встаёт в конец заменённого куска",
                  caretAfter.Text == "a\u2014 b" && caretAfter.Caret == caretAfter.Text.Length,
                  $"{AutoReplace.Preview(caretAfter.Text)} {caretAfter.Caret}");
            Check("автозамена с курсором: каретка в середине абзаца не улетает в его конец",
                  caretMiddle.Text == "a\u2014 b" && caretMiddle.Caret == 3,
                  caretMiddle.Caret.ToString());

            var messyRules = new List<AutoReplaceRule>
            {
                new AutoReplaceRule("  ", "x"),
                new AutoReplaceRule(string.Empty, "пусто"),
                new AutoReplaceRule("a", "1"),
                new AutoReplaceRule("A", "2"),
                new AutoReplaceRule("b\r\nc", "y"),
                new AutoReplaceRule(new string('z', 90), "long")
            };
            AutoReplace.Normalize(messyRules);
            Check("правила: пустое «из», повторные и слишком длинные убираются, перевод строки сворачивается",
                  messyRules.Count == 3 && messyRules.All(rule => rule.From.Length > 0 && !rule.From.Contains('\n'))
                  && messyRules.Any(rule => rule.From == "  ") && messyRules.Any(rule => rule.From == "a")
                  && messyRules.Any(rule => rule.From == "b c"),
                  string.Join(" | ", messyRules.Select(rule => AutoReplace.Preview(rule.From))));

            var settingsWithRules = new AppSettings { AutoReplaceQuotes = false };
            settingsWithRules.AutoReplaceRules = new List<AutoReplaceRule>
            {
                new AutoReplaceRule("-- ", "\u2014 "),
                new AutoReplaceRule("(c)", "\u00A9", false)
            };
            settingsWithRules.Normalize();
            var readRules = JsonSerializer.Deserialize<AppSettings>(
                JsonSerializer.Serialize(settingsWithRules, JsonOptions.Default), JsonOptions.Default) ?? new AppSettings();
            Check("настройки: правила автозамены доходят до файла настроек и обратно",
                  readRules.AutoReplaceQuotes == false && readRules.AutoReplaceRules.Count == 2
                  && readRules.AutoReplaceRules[0].From == "-- " && readRules.AutoReplaceRules[0].To == "\u2014 "
                  && readRules.AutoReplaceRules[1].Enabled == false,
                  string.Join(" | ", readRules.AutoReplaceRules.Select(AutoReplace.Describe)));

            var oldSettings = JsonSerializer.Deserialize<AppSettings>("{\"workingFolder\":\"x\"}", JsonOptions.Default) ?? new AppSettings();
            oldSettings.Normalize();
            Check("настройки: в старом settings.json автозамена включена и правила типовые",
                  oldSettings.AutoReplaceEnabled && oldSettings.AutoReplaceQuotes
                  && oldSettings.AutoReplaceRules.Count == AutoReplace.DefaultRules().Count,
                  oldSettings.AutoReplaceRules.Count.ToString());

            Check("подсказка правила: пробел показан точкой, чтобы его было видно",
                  AutoReplace.Preview("-- ") == "--\u00B7" && AutoReplace.Preview("\t") == "\u21E5"
                  && AutoReplace.Describe(new AutoReplaceRule("-- ", "\u2014 ")).Contains("--\u00B7"));

            Loc.SetLanguage(AppLanguage.Ukrainian);
            string ukAdd = Loc.T("Replacements.Add");
            Loc.SetLanguage(AppLanguage.Russian);
            string ruAdd = Loc.T("Replacements.Add");
            Loc.SetLanguage(Loc.DefaultLanguageCode);
            string enAdd = Loc.T("Replacements.Add");

            Check("локализация: строки окна «Замены» есть во всех трёх языках и подставляются",
                  Loc.StringsFor(AppLanguage.English).ContainsKey("Settings.OpenReplacements")
                  && Loc.StringsFor(AppLanguage.Ukrainian).ContainsKey("Replacements.FromHeader")
                  && Loc.StringsFor(AppLanguage.Russian).ContainsKey("Replacements.PreviewLine")
                  && ukAdd.Length > 0 && ruAdd.Length > 0 && enAdd.Length > 0
                  && Loc.T("Replacements.Summary", 6, 5, AutoReplace.Preview(" ")).Contains("6")
                  && !Loc.T("Replacements.Summary", 6, 5, AutoReplace.Preview(" ")).Contains("{0}"),
                  $"{enAdd} / {ukAdd} / {ruAdd}");
        }
        // 12. разметка в редакторе: символы остаются на виду, заголовки отличаются кеглем
        {
            var look = new EditorAppearance(new FontFamily("Segoe UI"), 17, 40, 1.45, Brushes.Black, Brushes.Transparent);
            double baseSize = look.FontSize;

            static void ReadPieces(
                Documents.InlineCollection inlines,
                bool bold,
                bool italic,
                List<(string Text, bool Bold, bool Italic)> output)
            {
                foreach (Documents.Inline inline in inlines)
                {
                    bool nowBold = bold || inline is Documents.Bold;
                    bool nowItalic = italic || inline is Documents.Italic;

                    if (inline is Documents.Run run) output.Add((run.Text, nowBold, nowItalic));
                    else if (inline is Documents.Span span) ReadPieces(span.Inlines, nowBold, nowItalic, output);
                }
            }

            string markupSource = "Строка со **жирным** и *курсивом* внутри\n"
                + "# Первый\n## Второй\n### Третий\n#### Четвёртый\n##### Пятый\n###### Шестой";

            var markupDoc = EditorDocument.Build(markupSource, look, parseMarkdownInline: true);
            var markupBlocks = markupDoc.Blocks.OfType<Documents.Paragraph>().ToList();
            var pieces = new List<(string Text, bool Bold, bool Italic)>();
            ReadPieces(markupBlocks[0].Inlines, false, false, pieces);

            Check("разметка: ** и * форматируют текст, но сами остаются в нём",
                  pieces.Any(piece => piece.Text == "**" && !piece.Bold && !piece.Italic)
                  && pieces.Any(piece => piece.Text == "жирным" && piece.Bold && !piece.Italic)
                  && pieces.Any(piece => piece.Text == "курсивом" && piece.Italic && !piece.Bold)
                  && pieces.Any(piece => piece.Text == "Строка со " && !piece.Bold && !piece.Italic),
                  string.Join("|", pieces.Select(piece => piece.Text + (piece.Bold ? "B" : "") + (piece.Italic ? "I" : ""))));

            var once = EditorDocument.Extract(markupDoc);
            var twice = EditorDocument.Extract(EditorDocument.Build(once, look, parseMarkdownInline: true));
            Check("разметка: текст редактора = текст главы, символы не теряются и не удваиваются",
                  once == markupSource && twice == markupSource,
                  once.Replace("\n", " ⏎ "));

            var headingSizes = markupBlocks.Skip(1).Select(paragraph => paragraph.FontSize).ToList();
            var headingBold = markupBlocks.Skip(1).Select(paragraph => paragraph.FontWeight == FontWeights.Bold).ToList();

            Check("заголовки: каждый жирный и мельче предыдущего",
                  headingSizes.Count == 6 && headingBold.All(weight => weight)
                  && headingSizes[0] > baseSize
                  && headingSizes.Zip(headingSizes.Skip(1), (front, back) => front > back).All(lower => lower),
                  string.Join(" > ", headingSizes));

            Check("заголовки: H1 чуть крупнее обычного текста, H5 и H6 мельче его",
                  headingSizes[0] > baseSize && headingSizes[0] < baseSize * 1.4
                  && Math.Abs(headingSizes[3] - baseSize) < 0.01
                  && headingSizes[4] < baseSize && headingSizes[5] < baseSize,
                  $"{headingSizes[0]} против {baseSize}");

            Check("заголовки: уровень сохранён в абзаце, поэтому его кегль пересчитывается вместе с базовым",
                  markupBlocks[2].Tag is ParagraphMarkup second && second.Level == 2
                  && EditorDocument.HeadingFontSize(baseSize, 1) > baseSize
                  && EditorDocument.HeadingFontSize(baseSize, 6) < baseSize
                  && Math.Abs(EditorDocument.HeadingFontSize(baseSize, 0) - baseSize) < 0.01,
                  markupBlocks[2].Tag?.ToString() ?? "тега нет");

            var scales = EditorDocument.HeadingFontScales;
            Check("шкала кегля заголовков убывает и заканчивается долей обычного текста",
                  scales.Length == 6 && scales[0] > 1.0 && scales[0] < 1.5
                  && scales.Zip(scales.Skip(1), (front, back) => front > back).All(lower => lower)
                  && scales[4] < 1.0 && scales[5] < 1.0,
                  string.Join(", ", scales));

            var plainDoc = EditorDocument.Build(markupSource, look, parseMarkdownInline: false);
            var plainBlocks = plainDoc.Blocks.OfType<Documents.Paragraph>().ToList();
            var plainPieces = new List<(string Text, bool Bold, bool Italic)>();
            foreach (var paragraph in plainBlocks) ReadPieces(paragraph.Inlines, false, false, plainPieces);

            Check("форматирование разметки можно выключить: весь текст обычный, кегль один на всех",
                  EditorDocument.Extract(plainDoc) == markupSource
                  && plainBlocks.All(paragraph => paragraph.FontWeight != FontWeights.Bold
                      && Math.Abs(paragraph.FontSize - baseSize) < 0.01)
                  && plainPieces.All(piece => !piece.Bold && !piece.Italic),
                  $"{plainBlocks.Count} абзацев");

            Check("строка # без пробела заголовком не считается",
                  MarkdownInline.HeadingLevel("#Не заголовок") == 0
                  && MarkdownInline.HeadingLevel("##  заголовок") == 2
                  && MarkdownInline.HeadingText("## Второй", 2) == "Второй");

            var styledLine = EditorDocument.LineStyle("### Третий", look, parseMarkdownInline: true);
            var plainLine = EditorDocument.LineStyle("### Третий", look, parseMarkdownInline: false);
            Check("страницы считаются по настоящему кеглю строки",
                  styledLine.Bold && Math.Abs(styledLine.FontSize - baseSize * EditorDocument.HeadingFontScales[2]) < 0.01
                  && !plainLine.Bold && Math.Abs(plainLine.FontSize - baseSize) < 0.01,
                  $"{styledLine.FontSize} / {plainLine.FontSize}");

            var singleDoc = EditorDocument.Build("старый текст", look, parseMarkdownInline: false);
            var single = singleDoc.Blocks.OfType<Documents.Paragraph>().First();
            EditorDocument.RebuildParagraph(single, "##### Пятый", look, parseMarkdownInline: true);
            Check("абзац пересобирается по его же тексту: кегль, жирность и сами символы",
                  EditorDocument.Extract(singleDoc) == "##### Пятый"
                  && single.FontWeight == FontWeights.Bold
                  && Math.Abs(single.FontSize - baseSize * EditorDocument.HeadingFontScales[4]) < 0.01
                  && single.Tag is ParagraphMarkup fifth && fifth.Level == 5 && fifth.Line == "##### Пятый",
                  single.FontSize.ToString());

            var markupOff = new AppSettings { ShowMarkdownMarkup = false };
            markupOff.Normalize();
            var markupRead = JsonSerializer.Deserialize<AppSettings>(
                JsonSerializer.Serialize(markupOff, JsonOptions.Default), JsonOptions.Default) ?? new AppSettings();
            Check("настройки: выключенное форматирование разметки доходит до settings.json и обратно",
                  markupRead.ShowMarkdownMarkup == false && new AppSettings().ShowMarkdownMarkup,
                  markupRead.ShowMarkdownMarkup.ToString());

            var threeStar = "Строка с ***жирным курсивом*** внутри";
            var threeDoc = EditorDocument.Build(threeStar, look, parseMarkdownInline: true);
            var threePieces = new List<(string Text, bool Bold, bool Italic)>();
            foreach (var paragraph in threeDoc.Blocks.OfType<Documents.Paragraph>())
                ReadPieces(paragraph.Inlines, false, false, threePieces);

            Check("разметка: ***текст*** становится сразу жирным и курсивным, звёздочки остаются",
                  EditorDocument.Extract(threeDoc) == threeStar
                  && threePieces.Any(piece => piece.Text == "жирным курсивом" && piece.Bold && piece.Italic)
                  && threePieces.Count(piece => piece.Text == "***" && !piece.Bold && !piece.Italic) == 2,
                  string.Join("|", threePieces.Select(piece => piece.Text + (piece.Bold ? "B" : "") + (piece.Italic ? "I" : ""))));

            var threeTokens = MarkdownInline.Parse(threeStar);
            Check("разметка: при экспорте ***текст*** — один кусок и жирный, и курсивный, без звёздочек",
                  threeTokens.Count(token => token.Text == "жирным курсивом" && token.Bold && token.Italic) == 1
                  && threeTokens.All(token => !token.Text.Contains('*')),
                  string.Join("|", threeTokens.Select(token => token.Text)));

            var nestedTokens = MarkdownInline.Parse("**жирный *курсив* снова**");
            Check("разметка: *курсив* внутри **жирного** становится жирным курсивом",
                  nestedTokens.Any(token => token.Text == "курсив" && token.Bold && token.Italic)
                  && nestedTokens.Any(token => token.Text == "жирный " && token.Bold && !token.Italic),
                  string.Join("|", nestedTokens.Select(token => token.Text + (token.Bold ? "B" : "") + (token.Italic ? "I" : ""))));

            // Пересчёт кеглей перечисляет абзацы и меняет их формат: редактор на такую смену
            // поднимает TextChanged, и обработчик текста вправе перерисовать абзац, добавив или убрав
            // блок. По живому Blocks перечисление на этом месте падает
            // («Семейство изменено, выполнение операции перечисления невозможно») — так и вылетало при запуске.
            var reentrantDoc = new Documents.FlowDocument();
            var watched = new ReentrantParagraph { FontSize = 17, Host = reentrantDoc };
            reentrantDoc.Blocks.Add(watched);
            reentrantDoc.Blocks.Add(new Documents.Paragraph(new Documents.Run("абзац до изменения")));
            var biggerLook = new EditorAppearance(new FontFamily("Segoe UI"), 21, 40, 1.45, Brushes.Black, Brushes.Transparent);

            bool reentrantSurvived;
            string reentrantProblem = "";
            try
            {
                EditorDocument.ApplyAppearance(reentrantDoc, biggerLook, parseMarkdownInline: true);
                reentrantSurvived = true;
            }
            catch (Exception error)
            {
                reentrantSurvived = false;
                reentrantProblem = error.Message;
            }
            watched.Host = null;

            Check("пересчёт кеглей переживает то, что смена формата абзаца добавляет в документ ещё абзац",
                  reentrantSurvived && watched.Fired > 0
                  && reentrantDoc.Blocks.Count == 3
                  && EditorDocument.Extract(reentrantDoc).Contains("абзац из обработчика"),
                  reentrantProblem == "" ? $"смен формата: {watched.Fired}, абзацев: {reentrantDoc.Blocks.Count}" : reentrantProblem);
        }

        Console.WriteLine(Loc.T("Check.Summary", passed, failed));

        if (overrideFolder is null)
        {
            // папку создал сам тест — убираем её за собой; с явной папкой результаты оставляем
            try { Directory.Delete(root, true); } catch (Exception) { /* не критично */ }
        }

        return failed == 0 ? 0 : 1;
    }
}

/// <summary>
/// Абзац, который на смену собственного кегля сам добавляет абзац в документ — как это делает
/// обработчик текста в окне редактора. Нужен, чтобы проверить перечисление абзацев на устойчивость.
/// </summary>
internal sealed class ReentrantParagraph : Documents.Paragraph
{
    public Documents.FlowDocument? Host;
    public int Fired;

    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);

        // Один раз: добавленный абзац тоже меняет формат, и пошло бы по кругу.
        if (e.Property != Documents.TextElement.FontSizeProperty || Host is null || Fired > 0) return;

        Host.Blocks.Add(new Documents.Paragraph(new Documents.Run("абзац из обработчика")));
        Fired++;
    }
}
