using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using NovelEditor.Core;

namespace NovelEditor;

public partial class MainWindow : Window
{
    private const double NavHideDelaySeconds = 2.2;

    private static readonly Color DefaultBackground = Color.FromRgb(0xFB, 0xFA, 0xF6);

    private readonly SettingsService _settingsService = new();
    private readonly DispatcherTimer _autosaveTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _idleTimer = new() { Interval = TimeSpan.FromMilliseconds(400) };

    private AppSettings _settings;
    private BookSettings _book = new();
    private ChapterTemplate _template = new(ChapterTemplate.DefaultTemplate);
    private IChapterStore? _store;

    private readonly List<Chapter> _chapters = new();
    private int _index = -1;
    private readonly Dictionary<int, int> _caretMemory = new();
    private BookSession _session = new();
    private string _lastPositionSignature = string.Empty;
    private bool _restoringPosition;
    private string? _statusNote;
    private string? _migrationNote;
    private string? _sessionFolder;

    private bool _rendering;
    private bool _dirty;
    private DateTime _lastEdit = DateTime.MinValue;
    private EditorAppearance? _appearance;
    private bool _fullscreen;
    private WindowStateRestore _restorableState = WindowStateRestore.Fallback;
    private bool _navVisible;
    private DateTime _lastPointerMove = DateTime.MinValue;
    private bool _pointerOverNav;
    private bool _startupDialogShown;

    // постраничный режим: редактор тот же, показывается только часть главы
    private string _pageBuffer = string.Empty;
    private PageBreakResult? _pages;
    private int _pageIndex;
    private int _sliceStart;
    private int _sliceEnd;
    private int _pageFirstLine;
    private bool _committing;
    private bool _autoReplacing;
    private bool _restyling;
    private double _boxWidth;
    private double _boxHeight;
    private double _lastBoxWidth;
    private double _lastBoxHeight;

    public MainWindow() => Initialize(null);

    /// <summary>Открыть книгу из указанной папки (аргумент командной строки или автотест интерфейса).</summary>
    public MainWindow(string? startupFolder) => Initialize(startupFolder);

    private void Initialize(string? startupFolder)
    {
        InitializeComponent();

        _settings = _settingsService.LoadGlobal();
        if (!string.IsNullOrWhiteSpace(startupFolder)) _settings.WorkingFolder = startupFolder.Trim();

        _restorableState = CaptureRestoreState();

        _autosaveTimer.Tick += (_, _) => TickAutosave();
        _idleTimer.Tick += (_, _) => TickIdle();

        Loaded += OnLoaded;
        Closing += OnClosing;
        LocationChanged += (_, _) => ApplyLayout();
        SizeChanged += (_, _) => ApplyLayout();
        RootGrid.MouseMove += (_, _) => OnPointerMoved();
        NavPanel.MouseEnter += (_, _) => _pointerOverNav = true;
        NavPanel.MouseLeave += (_, _) => _pointerOverNav = false;

        UpdateNavPanel(true);
    }

    private bool MarkersEnabled =>
        _book.TextFormat == TextFormatKind.Markdown || _book.AllowMarkersInPlainText;

    /// <summary>
    /// Форматировать ли разметку в редакторе. Символы разметки при этом остаются в тексте,
    /// поэтому ни при сохранении, ни при копировании их не приходится восстанавливать.
    /// </summary>
    private bool RenderMarkup => MarkersEnabled && _settings.ShowMarkdownMarkup;

    /// <summary>В постраничном режиме тот же редактор: в нём показывается только текущая страница.</summary>
    private RichTextBox ActiveEditor => Editor;

    public IReadOnlyList<Chapter> Chapters => _chapters;
    public int CurrentIndex => _index;
    public BookSettings Book => _book;
    public AppSettings GlobalSettings => _settings;
    public ChapterTemplate ChapterTitles => _template;

    /// <summary>Текст текущего редактора так, как он попал бы в файл.</summary>
    public string ActiveEditorText() => EditorDocument.Extract(ActiveEditor.Document);

    public bool IsFullscreen => _fullscreen;
    public bool IsPaginated => _settings.PaginateMode;
    public int PageCount => _pages?.Pages.Count ?? 0;
    public int PageIndex => _pageIndex;

    public void SetFullscreenMode(bool on) => SetFullscreen(on, animate: false);
    public void TogglePaginationMode() => TogglePagination();
    public void GoToPage(int delta) => MovePage(delta);

    // Точки, которые использует проверка интерфейса (--uitype).

    internal bool NavigationPanelVisible => _navVisible;
    internal void RevealNavigationPanel() => OnPointerMoved();

    internal void SimulatePointerIdle()
    {
        _lastPointerMove = DateTime.Now.AddSeconds(-(NavHideDelaySeconds + 0.5));
        TickIdle();
    }

    internal string PageIndicatorText => PageText.Text;
    internal bool StatusBarVisible => StatusBar.Visibility == Visibility.Visible;
    internal bool BackdropVisible => BackdropImage.Visibility == Visibility.Visible;
    internal double BackdropOpacity => BackdropImage.Opacity;
    internal double ColumnHeight => EditorHost.Height;
    internal IReadOnlyList<PageSlice> PageSlices => _pages?.Pages ?? new List<PageSlice>();

    internal string? MigrationNote => _migrationNote;
    internal ChapterPosition? SavedPositionFor(int chapterNumber) => _session.For(chapterNumber);
    internal int CaretOffsetNow => CurrentCaretOffset();
    internal void SelectAllForTest() => Editor.SelectAll();

    /// <summary>Хук автотеста: выделяет часть текста редактора по номерам символов.</summary>
    internal void SelectRangeForTest(int start, int end)
    {
        var box = ActiveEditor;
        box.Selection.Select(OffsetToTextPointer(box.Document, start), OffsetToTextPointer(box.Document, end));
    }
    internal bool CopySelectionForTest() => TryCopySelectionAsHtml();
    internal void InsertChapterRelative(bool beforeCurrent) => InsertChapterAdjacent(beforeCurrent);
    internal int AbsoluteCaretForTest() => _sliceStart + CurrentCaretOffset();
    internal void SavePositionForTest() => SaveCurrentChapter();

    /// <summary>Применяет изменённые настройки сразу: нужно проверке интерфейса, которая меняет их без диалога.</summary>
    internal void ApplySettingsNow()
    {
        _settings.Normalize();
        UpdateModeVisibility();
        ApplyLayout();
    }

    /// <summary>Хук автотеста: как редактор показывает каждую частицу текста — уровень строки
    /// (0 — обычный текст, 1..6 — заголовок), её кегль, жирность и курсив.</summary>
    public List<(int Level, string Text, double Size, bool Bold, bool Italic)> EditorRunsForTest()
    {
        var result = new List<(int, string, double, bool, bool)>();

        foreach (var block in ActiveEditor.Document.Blocks)
        {
            if (block is not Paragraph paragraph) continue;
            int level = paragraph.Tag is ParagraphMarkup markup ? markup.Level : 0;

            // Жирный и курсив могут быть вложенными друг в друга: «***слово***» — это Bold внутри
            // Italic, поэтому частицу с её форматом собираем спуском вниз по вложениям, а не только
            // с верхнего уровня, и начинаем с формата самого абзаца (заголовок жирный именно им).
            CollectRuns(paragraph.Inlines, paragraph, level,
                InheritedBold(paragraph), InheritedItalic(paragraph), result);
        }

        return result;
    }

    private static void CollectRuns(
        InlineCollection inlines,
        Paragraph paragraph,
        int level,
        bool bold,
        bool italic,
        List<(int, string, double, bool, bool)> output)
    {
        foreach (Inline inline in inlines)
        {
            bool nowBold = bold || inline is Bold;
            bool nowItalic = italic || inline is Italic;

            if (inline is Run run)
            {
                if (run.Text.Length > 0)
                    output.Add((level, run.Text, InheritedFontSize(run, paragraph), nowBold, nowItalic));
                continue;
            }

            if (inline is Span span)
            {
                CollectRuns(span.Inlines, paragraph, level, nowBold, nowItalic, output);
                continue;
            }

            string text = new TextRange(inline.ContentStart, inline.ContentEnd).Text ?? string.Empty;
            if (text.Length > 0)
                output.Add((level, text, InheritedFontSize(inline, paragraph), nowBold, nowItalic));
        }
    }

    private static double InheritedFontSize(DependencyObject? node, Paragraph fallback)
    {
        while (node is not null)
        {
            if (node is TextElement element && element.FontSize > 0) return element.FontSize;
            node = node is FrameworkContentElement content ? content.Parent : null;
        }

        return fallback.FontSize;
    }

    private static bool InheritedBold(DependencyObject? node)
    {
        while (node is not null)
        {
            if (node is TextElement element && element.FontWeight == FontWeights.Bold) return true;
            node = node is FrameworkContentElement content ? content.Parent : null;
        }

        return false;
    }

    private static bool InheritedItalic(DependencyObject? node)
    {
        while (node is not null)
        {
            if (node is TextElement element && element.FontStyle == FontStyles.Italic) return true;
            node = node is FrameworkContentElement content ? content.Parent : null;
        }

        return false;
    }

    /// <summary>Имитирует печать абзаца: добавляет его в конец и ставит курсор, как при обычном наборе.</summary>
    internal void TypeIntoEditor(string text)
    {
        var paragraph = new Paragraph(new Run(text));
        Editor.Document.Blocks.Add(paragraph);
        Editor.CaretPosition = paragraph.ContentEnd;
    }

    /// <summary>
    /// Печатает текст прямо на месте курсора: TextChanged тогда получает курсор сразу после
    /// набранного, то есть проверка идёт так же, как живой набор с автозаменой.
    /// </summary>
    internal void TypeTextAtCaretForTest(string text)
    {
        var box = ActiveEditor;
        box.CaretPosition = box.Document.ContentEnd;
        int before = CurrentCaretOffset();

        var caret = box.CaretPosition.GetInsertionPosition(LogicalDirection.Forward);
        new TextRange(caret, caret) { Text = text };

        // Абзац после вставки мог пересобраться из-за разметки, поэтому курсор ставим
        // по смещению, как он встал бы после живого набора, а не по старому указателю.
        box.CaretPosition = OffsetToTextPointer(box.Document, before + text.Length);
    }

    /// <summary>Хук автотеста: Ctrl+B и Ctrl+I так, как их нажимает писатель.</summary>
    public void ToggleBoldForTest() => ToggleRich(true, false);
    public void ToggleItalicForTest() => ToggleRich(false, true);

    // ------------------------------------------------------------------ запуск

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        UpdateButtonTooltips();
        UpdateModeVisibility();
        ApplyAppearance();
        ApplyLayout();
        SetFullscreen(_settings.Fullscreen, animate: false);

        OpenBook(_settings.WorkingFolder, askIfMissing: true);

        if (_settings.PaginateMode) RebuildPages(); else RenderCurrentChapter();

        Editor.Focus();
        ShowNavPanelTemporarily();
        _idleTimer.Start();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        ApplyLayout();
    }

    private void OnClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        try
        {
            SaveCurrentChapter();
            _settingsService.SaveGlobal(_settings);
        }
        catch (Exception error)
        {
            MessageBox.Show(this, Loc.T("Msg.SaveFailed", error.Message), Loc.T("Dialogs.Caption"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ------------------------------------------------------------------ книга

    public void OpenBook(string? folder, bool askIfMissing)
    {
        folder = string.IsNullOrWhiteSpace(folder) ? string.Empty : folder.Trim();

        if (folder.Length == 0 || !Directory.Exists(folder))
        {
            if (askIfMissing && !_startupDialogShown)
            {
                _startupDialogShown = true;
                OpenSettings(Loc.T("Msg.ChooseFolderFirst"));
            }

            return;
        }

        SaveCurrentChapter();

        _settings.WorkingFolder = folder;
        _book = _settingsService.LoadBook(folder);
        ApplyPendingLanguageDefault();
        _template = new ChapterTemplate(_book.ChapterTitleTemplate);

        // Файлы книги всегда канонические: ch001.txt / ch001.md / book.md.
        _statusNote = null;
        _migrationNote = null;
        var migration = BookMigrator.EnsureCanonical(folder, _settingsService, _book);
        ReportBookChange(migration);

        _store = ChapterStoreFactory.Create(folder, _settingsService, _book);
        _caretMemory.Clear();
        _session = _settingsService.LoadSession(folder);
        _sessionFolder = folder;
        _index = 0;

        var issues = BookFolderInspector.Inspect(folder, _book, _settingsService);
        if (BookFolderInspector.HasErrors(issues) && !_startupDialogShown)
        {
            _startupDialogShown = true;
            OpenSettings(Loc.T("Msg.FolderNotSuitable", string.Join("\n", issues
                .Where(i => i.Severity == IssueSeverity.Error)
                .Select(i => "— " + i.Message))));

            if (!string.Equals(_settings.WorkingFolder, folder, StringComparison.OrdinalIgnoreCase)) return;
            if (_store is null) return;
        }

        LoadChapters();
        _settingsService.SaveGlobal(_settings);

        // Открытая папка обязательно попадает в список последних.
        _settingsService.RememberRecent(_settings, folder);

        UpdateStatus();
    }

    /// <summary>Если название главы задано типовым шаблоном какого-то языка, заменяем его шаблоном
    /// текущего языка интерфейса. Самодельный шаблон остаётся как есть.</summary>
    private void ApplyPendingLanguageDefault()
    {
        var localized = Loc.LocalizeChapterTemplate(_book.ChapterTitleTemplate);
        if (string.Equals(localized, _book.ChapterTitleTemplate, StringComparison.Ordinal)) return;
        _book.ChapterTitleTemplate = localized;
    }

    /// <summary>Сообщение о перестройке файлов книги: видно в строке статуса и не теряется при сохранении главы.</summary>
    private void ReportBookChange(MigrationOutcome migration)
    {
        string? note = migration.Problem ?? (migration.Changed ? migration.Message : null);

        _migrationNote = note;
        if (note is not null) _statusNote = note;
    }

    private void LoadChapters()
    {
        _chapters.Clear();
        if (_store is null) { _index = -1; return; }

        foreach (var chapter in _store.Load()) _chapters.Add(chapter);

        if (_chapters.Count == 0)
        {
            CreateNewChapter(announce: true);
            return;
        }

        _index = IndexOfNumber(_session.ActiveChapterNumber);
        if (_index < 0) _index = 0;

        ShowChapter(_index);
    }

    private int IndexOfNumber(int chapterNumber)
    {
        if (chapterNumber <= 0) return -1;
        for (int i = 0; i < _chapters.Count; i++)
        {
            if (_chapters[i].Number == chapterNumber) return i;
        }

        return -1;
    }

    private Chapter? Current => _index >= 0 && _index < _chapters.Count ? _chapters[_index] : null;

    private void ShowChapter(int index)
    {
        _index = Math.Clamp(index, 0, Math.Max(0, _chapters.Count - 1));
        RenderCurrentChapter();

        var current = Current;
        if (current is not null) _session.ActiveChapterNumber = current.Number;

        UpdateStatus();
    }

    private void RenderCurrentChapter()
    {
        var chapter = Current;
        if (chapter is null) return;

        _restoringPosition = true;

        if (_settings.PaginateMode)
        {
            RebuildPages();
            _restoringPosition = false;
            return;
        }

        _rendering = true;
        try
        {
            var caret = RestoredCaretOffset(chapter);
            SetDocument(Editor, EditorDocument.Build(chapter.Body, Appearance(), RenderMarkup), caret);
        }
        finally
        {
            _rendering = false;
        }

        var scroll = _session.For(chapter.Number)?.ScrollOffset ?? 0;
        if (scroll > 0)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                try { Editor.ScrollToVerticalOffset(scroll); }
                catch (Exception) { }
                _restoringPosition = false;
            }));
        }
        else
        {
            _restoringPosition = false;
        }

        _dirty = false;
        UpdateSaveState(Loc.T("Status.Opened"));
    }

    /// <summary>Курсор главы: из памяти текущей сессии, иначе из записанной в файле позиции.</summary>
    private int RestoredCaretOffset(Chapter chapter)
    {
        if (_caretMemory.TryGetValue(chapter.Number, out var saved))
        {
            return Math.Clamp(saved, 0, chapter.Body.Length);
        }

        var position = _session.For(chapter.Number);
        return position is null ? 0 : Math.Clamp(position.CaretOffset, 0, chapter.Body.Length);
    }

    private void SetDocument(RichTextBox box, FlowDocument document, int caretOffset)
    {
        var target = box.Document;

        target.FontFamily = document.FontFamily;
        target.FontSize = document.FontSize;
        target.LineHeight = document.LineHeight;
        target.LineStackingStrategy = document.LineStackingStrategy;
        target.Foreground = document.Foreground;
        target.Background = document.Background;
        target.PagePadding = document.PagePadding;
        target.TextAlignment = document.TextAlignment;

        target.Blocks.Clear();
        while (document.Blocks.Count > 0)
        {
            var block = document.Blocks.FirstBlock;
            document.Blocks.Remove(block);
            target.Blocks.Add(block);
        }

        if (target.Blocks.Count == 0) target.Blocks.Add(new Paragraph());

        try
        {
            box.CaretPosition = OffsetToTextPointer(target, caretOffset);
        }
        catch (Exception)
        {
            box.CaretPosition = target.ContentStart;
        }
    }

    private static TextPointer OffsetToTextPointer(FlowDocument document, int offset)
    {
        if (offset <= 0) return document.ContentStart;

        foreach (var block in document.Blocks)
        {
            if (block is not Paragraph paragraph) continue;

            var text = new TextRange(paragraph.ContentStart, paragraph.ContentEnd).Text ?? string.Empty;
            text = text.TrimEnd('\n', '\r');

            if (offset <= text.Length)
            {
                // Каретка ровно в конце абзаца: GetPositionAtOffset на границе ставит курсор на
                // символ раньше, чем его измеряет CurrentCaretOffset. Тогда восстановленная позиция
                // оказывается на один символ короче сохранённой. Ставим курсор прямо в конец абзаца.
                if (offset == text.Length) return paragraph.ContentEnd;

                return CaretInParagraph(paragraph, offset);
            }

            offset -= text.Length + 1;
        }

        return document.ContentEnd;
    }

    private int CurrentCaretOffset()
    {
        var box = ActiveEditor;
        var document = box.Document;
        var caret = box.CaretPosition;

        if (caret.CompareTo(document.ContentStart) <= 0) return 0;

        int offset = 0;
        foreach (var block in document.Blocks)
        {
            if (block is not Paragraph paragraph) continue;

            if (caret.CompareTo(paragraph.ContentEnd) <= 0)
            {
                var partial = new TextRange(paragraph.ContentStart, caret).Text ?? string.Empty;
                return offset + partial.TrimEnd('\n', '\r').Length;
            }

            var text = new TextRange(paragraph.ContentStart, paragraph.ContentEnd).Text ?? string.Empty;
            offset += text.TrimEnd('\n', '\r').Length + 1;
        }

        return offset;
    }

    private void CommitEditorText()
    {
        var chapter = Current;
        if (chapter is null) return;

        var text = EditorDocument.Extract(Editor.Document);
        chapter.Body = text;
        _caretMemory[chapter.Number] = CurrentCaretOffset();
    }

    public void SaveCurrentChapter()
    {
        if (_store is null) return;

        if (_settings.PaginateMode) CommitPageText(); else CommitEditorText();

        var chapter = Current;
        if (chapter is null) return;

        RememberPosition(chapter);

        if (_dirty)
        {
            try
            {
                _store.Save(chapter);
                _dirty = false;
                _statusNote = null;
                UpdateSaveState(Loc.T("Status.Saved", DateTime.Now.ToString("HH:mm")));
                UpdateStatus();
            }
            catch (Exception error)
            {
                UpdateSaveState(Loc.T("Status.SaveFailed"));
                MessageBox.Show(this, Loc.T("Msg.SaveChapterFailed", error.Message), Loc.T("Dialogs.Caption"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
        }

        SavePosition();
    }

    /// <summary>Глава, страница, курсор и прокрутка сохраняются вместе с текстом главы.</summary>
    private void RememberPosition(Chapter chapter)
    {
        if (_restoringPosition) return;

        var caret = _settings.PaginateMode
            ? Math.Max(0, _sliceStart) + Math.Max(0, CurrentCaretOffset())
            : CurrentCaretOffset();

        var page = _settings.PaginateMode ? _pageIndex : 0;
        var scroll = _settings.PaginateMode ? 0 : SafeVerticalOffset();

        _session.Remember(chapter.Number, Math.Min(caret, chapter.Body.Length), page, scroll);
    }

    private double SafeVerticalOffset()
    {
        try { return Editor.VerticalOffset; }
        catch (Exception) { return 0; }
    }

    private void SavePosition()
    {
        if (string.IsNullOrWhiteSpace(_settings.WorkingFolder)) return;

        try
        {
            _settingsService.SaveSession(_settings.WorkingFolder, _session);
        }
        catch (Exception)
        {
            // Позиция — второстепенное: из-за неё книгу терять нельзя.
        }
    }

    private string PositionSignature()
    {
        var position = _session.For(_session.ActiveChapterNumber);

        string body = position is null
            ? "-"
            : $"{position.CaretOffset}:{position.PageIndex}:{(int)position.ScrollOffset}";

        return $"{_session.ActiveChapterNumber}|{body}";
    }

    private void SavePositionIfChanged()
    {
        var chapter = Current;
        if (chapter is null) return;

        var before = PositionSignature();
        RememberPosition(chapter);

        var now = PositionSignature();
        if (now != before)
        {
            _lastPositionSignature = now;
            SavePosition();
        }
    }

    private void TickAutosave()
    {
        // автосохранение включено всегда: настраивается только пауза после последнего изменения
        if (_dirty)
        {
            if (DateTime.Now - _lastEdit < TimeSpan.FromSeconds(_settings.AutoSaveDelaySeconds)) return;
            SaveCurrentChapter();
            _lastPositionSignature = PositionSignature();
            return;
        }

        SavePositionIfChanged();
    }

    // ------------------------------------------------------------------ главы

    public void GoToChapter(int index) => SwitchChapterTo(index);

    public void GoNextChapter() => NextChapter();

    private void SwitchChapterTo(int index)
    {
        SaveCurrentChapter();
        if (index < 0 || index >= _chapters.Count) return;
        ShowChapter(index);
        ActiveEditor.Focus();
    }

    private void PreviousChapter() => SwitchChapterTo(_index - 1);

    /// <summary>
    /// Следующая глава создаётся самим переходом. Переход заблокирован,
    /// если текущая глава — последняя и в ней нет ни одного символа.
    /// </summary>
    private void NextChapter()
    {
        SaveCurrentChapter();

        if (_index < _chapters.Count - 1)
        {
            SwitchChapterTo(_index + 1);
            return;
        }

        var chapter = Current;
        if (chapter is null || !string.IsNullOrWhiteSpace(chapter.Body))
        {
            CreateNewChapter(announce: true);
            return;
        }

        UpdateSaveState(Loc.T("Status.LastChapterEmpty"));
        ShowNavPanelTemporarily();
    }

    private void CreateNewChapter(bool announce)
    {
        if (_store is null) return;

        SaveCurrentChapter();

        int number = _chapters.Count == 0 ? 1 : _chapters.Max(c => c.Number) + 1;
        Chapter chapter;

        try
        {
            chapter = _store.CreateChapter(number);
        }
        catch (Exception error)
        {
            MessageBox.Show(this, Loc.T("Msg.CreateChapterFailed", error.Message), Loc.T("Dialogs.Caption"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        ReloadAndFocus(chapter.Number);
        if (announce) UpdateSaveState(Loc.T("Status.ChapterCreated", chapter.Number));
        ActiveEditor.Focus();
    }

    /// <summary>
    /// Вставка главы рядом с текущей. Все последующие главы и их файлы сдвигаются на один номер.
    /// </summary>
    private void InsertChapterAdjacent(bool beforeCurrent)
    {
        if (_store is null) return;

        var current = Current;
        if (current is null)
        {
            CreateNewChapter(announce: true);
            return;
        }

        SaveCurrentChapter();

        int number = beforeCurrent ? current.Number : current.Number + 1;
        Chapter inserted;

        try
        {
            inserted = _store.InsertChapter(number);
        }
        catch (Exception error)
        {
            MessageBox.Show(this, Loc.T("Msg.InsertChapterFailed", error.Message), Loc.T("Dialogs.Caption"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _session.ShiftFrom(number, 1);
        _caretMemory.Clear();

        ReloadAndFocus(inserted.Number);
        UpdateSaveState(beforeCurrent
            ? Loc.T("Status.ChapterInsertedBefore", current.Number)
            : Loc.T("Status.ChapterInsertedAfter", current.Number));
        ActiveEditor.Focus();
    }

    private void InsertChapterHere()
    {
        var current = Current;
        if (current is null)
        {
            CreateNewChapter(announce: true);
            return;
        }

        SaveCurrentChapter();

        var dialog = new InsertChapterDialog(current, _chapters.Count) { Owner = this };
        var result = dialog.ShowDialog();

        if (result != true || dialog.Position == InsertPosition.Cancel) return;

        InsertChapterAdjacent(dialog.Position == InsertPosition.BeforeCurrent);
    }

    public void DeleteChapterAt(int index) => DeleteChapterAt(index, confirm: true);

    public void DeleteChapterAt(int index, bool confirm)
    {
        if (_store is null) return;
        if (index < 0 || index >= _chapters.Count) return;

        var chapter = _chapters[index];
        var title = chapter.ResolveTitle(_template, _book.TitleFromFirstLine);

        // Пустая глава удаляется без вопроса: в ней нечего терять.
        bool empty = string.IsNullOrWhiteSpace(chapter.Body);

        if (confirm && !empty)
        {
            var answer = MessageBox.Show(this,
                Loc.T("Msg.DeleteChapterQuestion", title),
                Loc.T("Msg.DeleteChapterCaption"), MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (answer != MessageBoxResult.Yes) return;
        }

        _pages = null;
        _pageIndex = 0;
        _pageBuffer = string.Empty;
        _sliceStart = 0;
        _sliceEnd = 0;
        _pageFirstLine = 0;

        _rendering = true;
        try
        {
            Editor.Document.Blocks.Clear();
        }
        finally
        {
            _rendering = false;
        }

        _dirty = false;

        try
        {
            _store.DeleteChapter(chapter);
        }
        catch (Exception error)
        {
            MessageBox.Show(this, Loc.T("Msg.DeleteChapterFailed", error.Message), Loc.T("Dialogs.Caption"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        _session.DropChapter(chapter.Number);
        _session.ShiftFrom(chapter.Number + 1, -1);
        _caretMemory.Clear();

        ReloadAndFocus(chapter.Number);
        UpdateSaveState(empty ? Loc.T("Status.EmptyChapterDeleted") : Loc.T("Status.ChapterDeleted"));
        ActiveEditor.Focus();
    }

    private void ReloadAndFocus(int? preferNumber = null)
    {
        if (_store is null) return;

        SavePosition();

        _chapters.Clear();
        foreach (var chapter in _store.Load()) _chapters.Add(chapter);

        if (_chapters.Count == 0)
        {
            _index = 0;
            ShowChapter(0);
            return;
        }

        int target = Math.Clamp(_index, 0, _chapters.Count - 1);

        if (preferNumber is int number)
        {
            var found = IndexOfNumber(number);
            target = found >= 0 ? found : _chapters.Count - 1;
        }

        ShowChapter(target);
    }

    // ------------------------------------------------------------------ вид

    private EditorAppearance Appearance()
    {
        _appearance ??= BuildAppearance();
        return _appearance;
    }

    private EditorAppearance BuildAppearance()
    {
        var family = new FontFamily(_settings.FontFamily);
        var dpi = Metrics.GetDpiScale(this);
        var indent = Metrics.ParagraphIndentDip(family, _settings.FontSize, _settings.ParagraphIndentChars, dpi);

        return new EditorAppearance(
            family,
            _settings.FontSize,
            indent,
            _settings.LineSpacing,
            BrushFromHex(_settings.TextColor, new SolidColorBrush(Color.FromRgb(0x1B, 0x1B, 0x1B))),
            Brushes.Transparent);
    }

    private static Brush BrushFromHex(string hex, Brush fallback)
    {
        try
        {
            var value = ColorConverter.ConvertFromString(hex);
            return value is Color color ? new SolidColorBrush(color) : fallback;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    private void ApplyAppearance()
    {
        _appearance = BuildAppearance();
        var appearance = _appearance;

        var background = BrushFromHex(_settings.BackgroundColor, new SolidColorBrush(DefaultBackground));

        // Цвет пишем и окну, и корневой сетке: снимок интерфейса рисуется по содержимому окна.
        Background = background;
        RootGrid.Background = background;

        Editor.FontFamily = appearance.FontFamily;
        Editor.FontSize = appearance.FontSize;
        Editor.Foreground = appearance.Foreground;

        // Кегль, отступ и межстрочный интервал абзацев меняем без пересборки текста. RichTextBox
        // считает любое изменение формата изменением документа и поднимает TextChanged: без guarda
        // абзац под курсором перерисовывался прямо посреди перечисления абзацев, и перечисление
        // падало с «Семейство изменено, выполнение операции перечисления невозможно».
        bool rendering = _rendering;
        _rendering = true;
        bool grouped = false;
        try
        {
            Editor.BeginChange();
            grouped = true;
            if (Editor.Document.Blocks.Count > 0) EditorDocument.ApplyAppearance(Editor.Document, appearance, RenderMarkup);
        }
        catch (Exception)
        {
            // внешний вид вторичен: не удалось пересчитать кегли — пусть текст останется как есть
        }
        finally
        {
            if (grouped)
            {
                try { Editor.EndChange(); } catch (Exception) { /* с отменой может быть беда — ввод важнее */ }
            }
            _rendering = rendering;
        }

        ApplyBackdrop();
        UpdateStatus();
    }

    /// <summary>
    /// Фон окна: цвет, плюс картинка справа внизу (рисунок по умолчанию — заросли бамбука
    /// темнее цвета фона) либо выбранная пользователем фотография на весь экран.
    /// </summary>
    private void ApplyBackdrop()
    {
        string kind = _settings.BackgroundImage;
        double opacity = Math.Clamp(_settings.BackgroundImageOpacity, 0.05, 1.0);

        if (Backdrop.IsEmpty(kind))
        {
            BackdropImage.Source = null;
            BackdropImage.Visibility = Visibility.Collapsed;
            return;
        }

        ImageSource? image = Backdrop.IsDefaultToken(kind)
            ? Backdrop.CreateDefaultArt(Backdrop.ParseColor(_settings.BackgroundColor, DefaultBackground))
            : Backdrop.LoadImage(kind);

        if (image is null)
        {
            BackdropImage.Source = null;
            BackdropImage.Visibility = Visibility.Collapsed;
            return;
        }

        BackdropImage.Source = image;
        BackdropImage.Opacity = opacity;
        BackdropImage.Visibility = Visibility.Visible;

        double clientWidth = RootGrid.ActualWidth;
        if (clientWidth <= 1) clientWidth = double.IsNaN(Width) || Width <= 0 ? 1200 : Width;

        double columnWidth = EditorHost.Width is double w && w > 1 ? w : clientWidth * 0.25;
        double freeRight = Math.Max(120, clientWidth - (clientWidth + columnWidth) / 2 - 24);

        if (Backdrop.IsDefaultToken(kind))
        {
            BackdropImage.Stretch = Stretch.Uniform;
            BackdropImage.HorizontalAlignment = HorizontalAlignment.Right;
            BackdropImage.VerticalAlignment = VerticalAlignment.Bottom;
            BackdropImage.MaxWidth = Math.Max(140, Math.Min(freeRight, clientWidth * 0.6));
            BackdropImage.MaxHeight = Math.Max(140, ColumnHeightDip() * 0.95);
        }
        else
        {
            BackdropImage.Stretch = Stretch.UniformToFill;
            BackdropImage.HorizontalAlignment = HorizontalAlignment.Stretch;
            BackdropImage.VerticalAlignment = VerticalAlignment.Stretch;
            BackdropImage.MaxWidth = double.PositiveInfinity;
            BackdropImage.MaxHeight = double.PositiveInfinity;
        }
    }

    /// <summary>Сколько высоты в DIP доступно для колонки ввода.</summary>
    private double ColumnHeightDip()
    {
        double total = RootGrid.ActualHeight;
        if (total <= 1) total = double.IsNaN(Height) || Height <= 0 ? 760 : Height;

        double chrome = _settings.HideStatusBar ? 0 : Math.Max(26, StatusBar.ActualHeight);
        double available = Math.Max(160, total - chrome - 18);

        return Math.Max(120, available * Math.Clamp(_settings.EditorHeightPercent, 0.35, 1.0));
    }

    private void ApplyLayout()
    {
        var monitor = CurrentMonitor();
        if (monitor is null) return;

        double dpi = Metrics.GetDpiScale(this);
        double width = Metrics.EditorWidthDip(monitor, dpi, _settings.EditorWidthPercent);
        double height = ColumnHeightDip();

        EditorHost.Width = width;
        EditorHost.Height = height;

        var padding = Editor.Padding;
        _boxWidth = Math.Max(60, width - padding.Left - padding.Right);
        _boxHeight = Math.Max(80, height - padding.Top - padding.Bottom);

        bool boxChanged = Math.Abs(_boxWidth - _lastBoxWidth) > 0.5 || Math.Abs(_boxHeight - _lastBoxHeight) > 0.5;
        _lastBoxWidth = _boxWidth;
        _lastBoxHeight = _boxHeight;

        _appearance = null;
        ApplyAppearance();

        if (!_settings.PaginateMode)
        {
            RenderCurrentChapter();
            return;
        }

        // размер страницы = размер колонки: при изменении размера пересобираем страницы,
        // пока размер тот же — не трогаем поле ввода, чтобы не терялась каретка
        if (boxChanged || _pages is null)
        {
            if (_dirty) SaveCurrentChapter();
            RebuildPages(keepIndex: true);
        }
        else
        {
            UpdateModeVisibility();
        }
    }

    private MonitorHelper.MonitorRect? CurrentMonitor()
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return null;
            return MonitorHelper.ForWindow(handle);
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ полноэкранный режим

    private WindowStateRestore CaptureRestoreState()
    {
        if (_fullscreen) return _restorableState;

        if (WindowState == WindowState.Maximized)
        {
            var bounds = RestoreBounds;
            return new WindowStateRestore(bounds.Left, bounds.Top, bounds.Width, bounds.Height, true);
        }

        return new WindowStateRestore(Left, Top, Width, Height, false);
    }

    private void SetFullscreen(bool on, bool animate = true)
    {
        if (on == _fullscreen) return;
        _fullscreen = on;

        if (on)
        {
            _restorableState = CaptureRestoreState();

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            var monitor = CurrentMonitor();

            if (monitor is not null)
            {
                WindowState = WindowState.Normal;
                Left = monitor.Left;
                Top = monitor.Top;
                Width = monitor.Width;
                Height = monitor.Height;
            }
            else
            {
                WindowState = WindowState.Maximized;
            }

            StatusBar.Opacity = 0.75;
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            WindowState = WindowState.Normal;

            Left = _restorableState.Left;
            Top = _restorableState.Top;
            Width = _restorableState.Width;
            Height = _restorableState.Height;

            if (_restorableState.Maximized) WindowState = WindowState.Maximized;

            StatusBar.Opacity = 1;
        }

        _settings.Fullscreen = on;
        _settingsService.SaveGlobal(_settings);
        ApplyLayout();
        UpdateStatus();

        if (animate) ShowNavPanelTemporarily();
    }

    // ------------------------------------------------------------------ панель навигации

    private void OnPointerMoved()
    {
        _lastPointerMove = DateTime.Now;
        Cursor = Cursors.Arrow;
        Editor.Cursor = null;

        if (!_navVisible || _idleTimer is null) _idleTimer.Start();
        UpdateNavPanel(true);
    }

    private void TickIdle()
    {
        if (_pointerOverNav) return;
        if (DateTime.Now - _lastPointerMove < TimeSpan.FromSeconds(NavHideDelaySeconds)) return;

        UpdateNavPanel(false);

        if (_settings.HideCursorWhenIdle)
        {
            Cursor = Cursors.None;
            Editor.Cursor = Cursors.None;
        }
    }

    private void UpdateNavPanel(bool visible)
    {
        _navVisible = visible;
        NavPanel.Opacity = visible ? 1d : 0d;
        NavPanel.IsHitTestVisible = visible;

        if (!visible) _idleTimer.Stop();
    }

    private void ShowNavPanelTemporarily()
    {
        _lastPointerMove = DateTime.Now;
        UpdateNavPanel(true);
        _idleTimer.Start();
    }

    private void UpdateButtonTooltips()
    {
        PrevChapterButton.ToolTip = Loc.T("Tip.PrevChapter", GestureText(HotkeyAction.ChapterPrevious));
        NextChapterButton.ToolTip = Loc.T("Tip.NextChapter", GestureText(HotkeyAction.ChapterNext));
        InsertChapterButton.ToolTip = Loc.T("Tip.InsertChapter", GestureText(HotkeyAction.InsertChapter));
        ChapterListButton.ToolTip = Loc.T("Tip.ChapterList", GestureText(HotkeyAction.ChapterList));
        DeleteChapterButton.ToolTip = Loc.T("Tip.DeleteChapter", GestureText(HotkeyAction.DeleteChapter));
        PaginateButton.ToolTip = Loc.T("Tip.Pagination", GestureText(HotkeyAction.TogglePagination));
        ExportButton.ToolTip = Loc.T("Tip.Export", GestureText(HotkeyAction.Export));
        SettingsButton.ToolTip = Loc.T("Tip.Settings", GestureText(HotkeyAction.Settings));
    }

    private string GestureText(HotkeyAction action) => HotkeyMap.GestureFor(_settings.Hotkeys, action).Format();

    // ------------------------------------------------------------------ постраничный режим

    private void TogglePagination()
    {
        int caret = CurrentCaretOffset();

        SaveCurrentChapter();
        _settings.PaginateMode = !_settings.PaginateMode;
        _settingsService.SaveGlobal(_settings);

        UpdateModeVisibility();

        if (_settings.PaginateMode)
        {
            // включаем постраничный режим на той странице, где стоит каретка
            RebuildPages(caretOffset: caret);
        }
        else
        {
            // редактор тот же: просто снова показываем всю главу целиком
            _pages = null;
            _pageBuffer = string.Empty;
            _sliceStart = 0;
            _sliceEnd = 0;
            _pageFirstLine = 0;
            RenderCurrentChapter();
        }

        UpdateStatus();
        ActiveEditor.Focus();
    }

    private void UpdateModeVisibility()
    {
        // визуально режимы не различаются: меняется только полоса прокрутки и то,
        // сколько текста лежит в поле ввода
        Editor.VerticalScrollBarVisibility = _settings.PaginateMode
            ? ScrollBarVisibility.Hidden
            : ScrollBarVisibility.Auto;

        StatusBar.Visibility = _settings.HideStatusBar ? Visibility.Collapsed : Visibility.Visible;
        PaginateButton.Content = _settings.PaginateMode ? "▭" : "▯";
    }

    private void RebuildPages(bool keepIndex = false, int? caretOffset = null)
    {
        UpdateModeVisibility();

        var chapter = Current;
        if (chapter is null)
        {
            _pages = null;
            return;
        }

        _pageBuffer = TextNewline.Normalize(chapter.Body);
        var appearance = Appearance();
        var (contentWidth, contentHeight, dpi) = PageContentSize();

        _pages = PageBreaker.Break(
            _pageBuffer,
            appearance.FontFamily,
            appearance.FontSize,
            appearance.IndentDip,
            appearance.LineSpacing,
            contentWidth,
            contentHeight,
            dpi,
            PageLineStyle(appearance));

        if (_pages.Pages.Count == 0)
        {
            _pages = null;
            return;
        }

        if (caretOffset is not null)
            _pageIndex = _pages.PageIndexAt(Math.Clamp(caretOffset.Value, 0, _pageBuffer.Length));
        else if (!keepIndex)
        {
            // постраничный режим запоминает и страницу: после перезапуска открываем ту же страницу
            var saved = _session.For(chapter.Number);
            _pageIndex = Math.Clamp(saved?.PageIndex ?? 0, 0, _pages.Pages.Count - 1);
        }

        ShowPage(_pageIndex);
    }

    /// <summary>
    /// Размер страницы = размер колонки ввода за вычетом внутренних полей редактора.
    /// </summary>
    private (double width, double height, double dpi) PageContentSize()
    {
        double dpi = Metrics.GetDpiScale(this);

        double width = _boxWidth;
        double height = _boxHeight;

        if (width <= 1) width = EditorHost.Width is double w && w > 1 ? w : 600;
        if (height <= 1) height = EditorHost.Height is double h && h > 1 ? h : 600;

        return (Math.Max(60, width), Math.Max(80, height), dpi);
    }

    /// <summary>Как строка выглядит в редакторе: страница должна считаться по настоящему кеглю текста.</summary>
    private Func<string, LineStyle> PageLineStyle(EditorAppearance appearance) =>
        line => EditorDocument.LineStyle(line, appearance, RenderMarkup);

    private void ShowPage(int index) => ShowPage(index, 0);

    private void ShowPage(int index, int caretInPage)
    {
        if (_pages is null || _pages.Pages.Count == 0) return;

        _pageIndex = Math.Clamp(index, 0, _pages.Pages.Count - 1);
        var slice = _pages.Pages[_pageIndex];

        _sliceStart = Math.Clamp(slice.Start, 0, _pageBuffer.Length);
        _sliceEnd = Math.Clamp(slice.End, _sliceStart, _pageBuffer.Length);
        _pageFirstLine = LineIndexOf(_sliceStart, _pageBuffer);

        var text = _pageBuffer.Substring(_sliceStart, Math.Max(0, _sliceEnd - _sliceStart));
        if (caretInPage == 0) caretInPage = RestoredCaretInPage(slice);
        int caret = Math.Clamp(caretInPage, 0, Math.Max(0, text.Length));

        _rendering = true;
        try
        {
            SetDocument(Editor, EditorDocument.Build(text, Appearance(), RenderMarkup), caret);
        }
        finally
        {
            _rendering = false;
        }

        var number = Current?.Number ?? 0;
        if (number > 0) _caretMemory[number] = _sliceStart + caret;

        UpdateStatus();
    }

    /// <summary>Курсор внутри страницы: из памяти главы, если он приходится на этот кусок текста.</summary>
    private int RestoredCaretInPage(PageSlice slice)
    {
        var number = Current?.Number ?? 0;
        if (number <= 0) return 0;

        int caret = _caretMemory.TryGetValue(number, out var saved)
            ? saved
            : _session.For(number)?.CaretOffset ?? -1;

        if (caret < slice.Start || caret >= slice.End) return 0;
        return caret - slice.Start;
    }

    private static int LineIndexOf(int offset, string buffer)
    {
        int line = 0;
        for (int i = 0; i < offset && i < buffer.Length; i++)
        {
            if (buffer[i] == '\n') line++;
        }

        return line;
    }

    private void CommitPageText()
    {
        if (_committing) return;

        var chapter = Current;
        if (chapter is null || _pages is null || !_settings.PaginateMode) return;

        _committing = true;
        try
        {
            var text = EditorDocument.Extract(Editor.Document);
            var (caretLine, caretColumn) = CaretLineAndColumn();

            // строка исходного текста между страницами остаётся одна: лишний перевод убираем
            if (text.EndsWith("\n", StringComparison.Ordinal) &&
                _sliceEnd < _pageBuffer.Length && _pageBuffer[_sliceEnd] == '\n')
            {
                text = text.Substring(0, text.Length - 1);
            }

            _pageBuffer = _pageBuffer.Substring(0, _sliceStart) + text + _pageBuffer.Substring(_sliceEnd);
            _sliceEnd = _sliceStart + text.Length;
            chapter.Body = _pageBuffer;

            _dirty = true;
            _lastEdit = DateTime.Now;
            UpdateSaveState(Loc.T("Status.Typing"));

            // перечитываем, сколько текста должно быть на текущей странице
            var appearance = Appearance();
            var (contentWidth, contentHeight, dpi) = PageContentSize();
            var pages = PageBreaker.Break(
                _pageBuffer,
                appearance.FontFamily,
                appearance.FontSize,
                appearance.IndentDip,
                appearance.LineSpacing,
                contentWidth,
                contentHeight,
                dpi,
                PageLineStyle(appearance));

            _pages = pages;
            if (pages.Pages.Count == 0)
            {
                UpdateStatus();
                return;
            }

            var lineStarts = BuildLineStarts(_pageBuffer);
            int absoluteLine = Math.Clamp(_pageFirstLine + caretLine, 0, lineStarts.Length - 1);
            int anchor = lineStarts[absoluteLine];

            int target = pages.PageIndexAt(anchor);
            var slice = pages.Pages[target];

            if (target == _pageIndex && slice.Start == _sliceStart && slice.End == _sliceEnd)
            {
                UpdateStatus();
                return;
            }

            // переполнение (или, наоборот, текст стал короче): сохраняем главу
            // и продолжаем ввод на той странице, куда переехала строка каретки
            int caretInPage = Math.Max(0, anchor - slice.Start + caretColumn);
            bool next = target > _pageIndex;

            SaveCurrentChapter();
            ShowPage(target, caretInPage);
            UpdateSaveState(next ? Loc.T("Status.SavedNewPage") : Loc.T("Status.SavedPlain"));
        }
        finally
        {
            _committing = false;
        }
    }

    /// <summary>Номер строки (по абзацам редактора) и колонка в ней.</summary>
    private (int line, int column) CaretLineAndColumn()
    {
        var document = Editor.Document;
        var caret = Editor.CaretPosition;

        if (caret is null) return (0, 0);

        int line = 0;
        foreach (var block in document.Blocks)
        {
            if (block is not Paragraph paragraph) continue;

            if (caret.CompareTo(paragraph.ContentEnd) <= 0)
            {
                var partial = new TextRange(paragraph.ContentStart, caret).Text ?? string.Empty;
                return (line, partial.TrimEnd('\n', '\r').Length);
            }

            line++;
        }

        return (line, 0);
    }

    /// <summary>Позиция каждой строки буфера главы; завершающий перевод строки лишней строкой не считается.</summary>
    private static int[] BuildLineStarts(string buffer)
    {
        var starts = new List<int>(16) { 0 };

        for (int i = 0; i < buffer.Length; i++)
        {
            if (buffer[i] != '\n') continue;
            if (i == buffer.Length - 1) break;
            starts.Add(i + 1);
        }

        return starts.ToArray();
    }

    private void MovePage(int delta)
    {
        if (!_settings.PaginateMode)
        {
            UpdateSaveState(Loc.T("Status.PaginationOff"));
            return;
        }

        if (_pages is null)
        {
            RebuildPages();
            return;
        }

        SaveCurrentChapter();
        ShowPage(_pageIndex + delta);
    }

    // ------------------------------------------------------------------ команды и горячие клавиши

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;

        // markdown: Ctrl+C кладёт в буфер и HTML, чтобы текст можно было вставить на сайт
        if (key == Key.C &&
            (modifiers & ModifierKeys.Control) == ModifierKeys.Control &&
            (modifiers & ModifierKeys.Alt) == 0 &&
            TryCopySelectionAsHtml())
        {
            e.Handled = true;
            return;
        }

        if (!HotkeyMap.TryFindAction(_settings.Hotkeys, modifiers, key, out var action)) return;

        e.Handled = true;
        Execute(action);
    }

    /// <summary>Копирование выделенного markdown-текста: в буфер уходит и HTML, и обычный текст.</summary>
    private bool TryCopySelectionAsHtml()
    {
        if (_book.TextFormat != TextFormatKind.Markdown) return false;

        var box = ActiveEditor;
        string text;

        try
        {
            text = box.Selection.IsEmpty
                ? string.Empty
                : EditorDocument.ExtractRange(box.Document, box.Selection.Start, box.Selection.End);
        }
        catch (Exception)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(text)) return false;

        try
        {
            Clipboard.SetDataObject(HtmlClipboard.BuildDataObject(text), copy: true);
        }
        catch (Exception error)
        {
            UpdateSaveState(Loc.T("Status.CopyFailed", error.Message));
            return false;
        }

        UpdateSaveState(Loc.T("Status.CopiedAsHtml"));
        return true;
    }

    private void Execute(HotkeyAction action)
    {
        switch (action)
        {
            case HotkeyAction.ChapterPrevious: PreviousChapter(); break;
            case HotkeyAction.ChapterNext: NextChapter(); break;
            case HotkeyAction.InsertChapter: InsertChapterHere(); break;
            case HotkeyAction.DeleteChapter: DeleteChapterAt(_index); break;
            case HotkeyAction.ChapterList: OpenChapterList(); break;
            case HotkeyAction.Save: SaveCurrentChapter(); break;
            case HotkeyAction.Settings: OpenSettings(null); break;
            case HotkeyAction.Export: OpenExport(); break;
            case HotkeyAction.ToggleFullscreen: SetFullscreen(!_fullscreen); break;
            case HotkeyAction.EscapeFullscreen: if (_fullscreen) SetFullscreen(false); break;
            case HotkeyAction.TogglePagination: TogglePagination(); break;
            case HotkeyAction.PagePrevious: if (_settings.PaginateMode) MovePage(-1); else ScrollEditor(-1); break;
            case HotkeyAction.PageNext: if (_settings.PaginateMode) MovePage(1); else ScrollEditor(1); break;
            case HotkeyAction.Bold: ToggleRich(true, false); break;
            case HotkeyAction.Italic: ToggleRich(false, true); break;
            case HotkeyAction.IncreaseFontSize: ChangeFontSize(+1); break;
            case HotkeyAction.DecreaseFontSize: ChangeFontSize(-1); break;
        }

        ShowNavPanelTemporarily();
    }

    private void ToggleRich(bool bold, bool italic)
    {
        var box = ActiveEditor;
        Keyboard.Focus(box);

        // Текст с разметкой форматируется самими символами разметки: «**» и «*» остаются
        // в строке, поэтому форматирование видно и оно попадает в файл как есть.
        // Оба признака применяются отдельно: жирный плюс курсив дают «***текст***».
        if (RenderMarkup)
        {
            if (bold) ToggleMarkupText(box, MarkdownInline.BoldMarker);
            if (italic) ToggleMarkupText(box, MarkdownInline.ItalicMarker);
            return;
        }

        try
        {
            if (bold) EditingCommands.ToggleBold.Execute(null, box);
            if (italic) EditingCommands.ToggleItalic.Execute(null, box);
        }
        catch (Exception)
        {
            try
            {
                if (bold) box.Selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Bold);
                if (italic) box.Selection.ApplyPropertyValue(TextElement.FontStyleProperty, FontStyles.Italic);
            }
            catch (Exception)
            {
                UpdateSaveState(Loc.T("Status.FormattingUnavailable"));
                return;
            }
        }

        _dirty = true;
        _lastEdit = DateTime.Now;

        UpdateSaveState(Loc.T("Status.MarkersEditorOnly"));
    }

    /// <summary>
    /// Жирный/курсив через разметку: вокруг выделения ставятся символы «**» или «*»,
    /// а если они уже стоят вокруг — снимаются. Курсор без выделения получает пустую
    /// пару маркеров, и всё, что напечатается дальше, окажется форматированным.
    /// </summary>
    private void ToggleMarkupText(RichTextBox box, string marker)
    {
        var first = box.Selection.IsEmpty ? box.CaretPosition : box.Selection.Start;
        var last = box.Selection.IsEmpty ? box.CaretPosition : box.Selection.End;
        var appearance = Appearance();

        var plans = new List<MarkupPlan>();

        try
        {
            foreach (var block in box.Document.Blocks)
            {
                if (block is not Paragraph paragraph) continue;

                // Строки вне выделения не трогаем. Строгое сравнение нужно, чтобы абзац,
                // на краю которого стоит курсор, всё же попал в обработку.
                if (paragraph.ContentEnd.CompareTo(first) < 0) continue;
                if (paragraph.ContentStart.CompareTo(last) > 0) continue;

                string whole = ParagraphText(paragraph);

                // Пустая строка получает пустую пару маркеров только если курсор стоит в ней;
                // пустые строки внутри длинного выделения остаются как были.
                if (whole.Length == 0 && !box.Selection.IsEmpty) continue;

                int from = Math.Clamp(OffsetInParagraph(paragraph, first), 0, whole.Length);
                int to = Math.Clamp(OffsetInParagraph(paragraph, last), 0, whole.Length);
                if (to < from) (from, to) = (to, from);

                plans.Add(WrapMarkup(paragraph, whole, marker, from, to));
            }
        }
        catch (Exception)
        {
            UpdateSaveState(Loc.T("Status.FormattingUnavailable"));
            return;
        }

        if (plans.Count == 0) return;

        bool caretOnly = box.Selection.IsEmpty;

        bool grouped = false;
        _restyling = true;
        try
        {
            box.BeginChange();
            grouped = true;

            foreach (var plan in plans)
                EditorDocument.RebuildParagraph(plan.Paragraph, plan.Text, appearance, parseMarkdownInline: true);

            if (caretOnly)
            {
                box.CaretPosition = CaretInParagraph(plans[0].Paragraph, plans[0].Caret);
            }
            else
            {
                box.Selection.Select(
                    CaretInParagraph(plans[0].Paragraph, plans[0].Start),
                    CaretInParagraph(plans[^1].Paragraph, plans[^1].End));
            }
        }
        catch (Exception)
        {
            UpdateSaveState(Loc.T("Status.FormattingUnavailable"));
        }
        finally
        {
            _restyling = false;
            if (grouped)
            {
                try { box.EndChange(); } catch (Exception) { /* с отменой может быть беда — ввод важнее */ }
            }
        }

        _dirty = true;
        _lastEdit = DateTime.Now;
    }

    /// <summary>Один абзац с добавленными (или снятыми) маркерами и места, куда вернуть выделение.</summary>
    private readonly record struct MarkupPlan(Paragraph Paragraph, string Text, int Start, int End, int Caret);

    private static MarkupPlan WrapMarkup(Paragraph paragraph, string line, string marker, int from, int to)
    {
        string head = line.Substring(0, from);
        string body = line.Substring(from, to - from);
        string tail = line.Substring(to);

        // Выделение уже обёрнуто этим маркером — снимаем его.
        if (body.Length >= 2 * marker.Length && StartsMarkerRun(body, marker) && EndsMarkerRun(body, marker))
        {
            string inner = body.Substring(marker.Length, body.Length - 2 * marker.Length);
            return new MarkupPlan(paragraph, head + inner + tail, head.Length, head.Length + inner.Length, head.Length);
        }

        // Маркеры стоят снаружи выделения, а внутри только текст — снимаем их.
        if (EndsMarkerRun(head, marker) && StartsMarkerRun(tail, marker))
        {
            string newHead = head.Substring(0, head.Length - marker.Length);
            string newTail = tail.Substring(marker.Length);
            return new MarkupPlan(paragraph, newHead + body + newTail, newHead.Length, newHead.Length + body.Length, newHead.Length);
        }

        return new MarkupPlan(
            paragraph,
            head + marker + body + marker + tail,
            head.Length,
            head.Length + marker.Length + body.Length,
            head.Length + marker.Length);
    }

    /// <summary>
    /// Строка начинается маркером именно этого вида: одиночная или тройная звёздочка для курсива
    /// («*текст*» и «***текст***»), две и больше — для жирного. Нечётное число звёздочек
    /// означает, что снаружи есть слой курсива, и снимать надо именно его.
    /// </summary>
    private static bool StartsMarkerRun(string text, string marker)
    {
        int run = LeadingMarkerRun(text);
        return marker.Length == 2 ? run >= 2 : run == 1 || run == 3;
    }

    private static bool EndsMarkerRun(string text, string marker)
    {
        int run = TrailingMarkerRun(text);
        return marker.Length == 2 ? run >= 2 : run == 1 || run == 3;
    }

    private static int LeadingMarkerRun(string text)
    {
        int run = 0;
        while (run < text.Length && text[run] == '*') run++;
        return run;
    }

    private static int TrailingMarkerRun(string text)
    {
        int run = 0;
        while (run < text.Length && text[text.Length - 1 - run] == '*') run++;
        return run;
    }

    private static string ParagraphText(Paragraph paragraph) =>
        (new TextRange(paragraph.ContentStart, paragraph.ContentEnd).Text ?? string.Empty).TrimEnd('\n', '\r');

    private static int OffsetInParagraph(Paragraph paragraph, TextPointer pointer)
    {
        if (pointer.CompareTo(paragraph.ContentStart) <= 0) return 0;
        if (pointer.CompareTo(paragraph.ContentEnd) >= 0) return ParagraphText(paragraph).Length;

        return (new TextRange(paragraph.ContentStart, pointer).Text ?? string.Empty).TrimEnd('\n', '\r').Length;
    }

    private void ChangeFontSize(double delta)
    {
        _settings.FontSize = Math.Clamp(_settings.FontSize + delta, 8, 72);
        _settingsService.SaveGlobal(_settings);
        ApplyAppearance();
        ApplyLayout();
        UpdateStatus();
    }

    /// <summary>В обычном режиме Ctrl+Up/Down просто прокручивает колонку на экран.</summary>
    private void ScrollEditor(int direction)
    {
        double step = Math.Max(80, _boxHeight * 0.85);
        double target = Math.Max(0, Editor.VerticalOffset + direction * step);
        Editor.ScrollToVerticalOffset(target);
    }

    private void OnEditorTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_rendering) return;

        // Сначала автозамена символов: она сама перерисовывает абзац целиком.
        // Если она ничего не меняла, абзац под курсором перерисовывается ради разметки.
        if (!TryAutoReplaceAtCaret()) RestyleCaretParagraph();

        if (_settings.PaginateMode)
        {
            CommitPageText();
            return;
        }

        CommitEditorText();
        _dirty = true;
        _lastEdit = DateTime.Now;
        UpdateSaveState(Loc.T("Status.Typing"));
        UpdateStatus();
    }

    // ------------------------------------------------------------------ автозамена символов

    /// <summary>
    /// Автозамена в момент ввода, как в Google Docs и MS Word: «-- » становится «— »,
    /// «...» — «…», прямые кавычки становятся парными. Правится только тот абзац, где стоит
    /// курсор, и только когда текст изменил сам пользователь: открытый файл не переписывается.
    /// </summary>
    private bool TryAutoReplaceAtCaret()
    {
        if (_autoReplacing || _restyling || _restoringPosition || _committing) return false;
        if (!_settings.AutoReplaceEnabled) return false;

        var rules = _settings.AutoReplaceRules;
        bool smartQuotes = _settings.AutoReplaceQuotes;
        if (!smartQuotes && AutoReplace.ActiveRules(rules).Count == 0) return false;

        var box = ActiveEditor;
        var caret = box.CaretPosition;
        var paragraph = caret.Paragraph;
        if (paragraph is null) return false;

        string text = ParagraphText(paragraph);
        if (text.Length == 0) return false;

        int caretInParagraph = OffsetInParagraph(paragraph, caret);

        var (replaced, caretAfter) = AutoReplace.ApplyWithCaret(text, rules, smartQuotes, caretInParagraph);
        if (replaced == text) return false;

        _autoReplacing = true;
        try
        {
            // Абзац остаётся тот же (его отступ, межстрочный интервал и поля не меняются):
            // меняются только его части, ровно так же, как их собирает EditorDocument.Build.
            RewriteParagraph(box, paragraph, replaced, caretAfter);
        }
        finally
        {
            _autoReplacing = false;
        }

        return true;
    }

    /// <summary>
    /// Разметка появляется сразу при наборе: абзац под курсором собирается заново из своего
    /// текста. Символы разметки при этом остаются на месте, курсор тоже возвращается туда же.
    /// </summary>
    private void RestyleCaretParagraph()
    {
        if (_restyling || _autoReplacing || _restoringPosition || _committing) return;
        if (!RenderMarkup) return;

        var box = ActiveEditor;
        var caret = box.CaretPosition;
        var paragraph = caret.Paragraph;
        if (paragraph is null) return;

        string text;
        int caretInParagraph;
        int selectionStart = -1;
        int selectionEnd = -1;

        try
        {
            text = ParagraphText(paragraph);
            caretInParagraph = OffsetInParagraph(paragraph, caret);

            var selection = box.Selection;
            if (!selection.IsEmpty && ReferenceEquals(selection.Start.Paragraph, paragraph))
            {
                selectionStart = OffsetInParagraph(paragraph, selection.Start);
                selectionEnd = OffsetInParagraph(paragraph, selection.End);
            }
        }
        catch (Exception)
        {
            return;
        }

        // Абзац уже собран ровно из этой строки: менять нечего. Это же не даёт перерисовке
        // повторяться, когда событие изменения текста приходит после неё самой.
        if (!(paragraph.Tag is ParagraphMarkup rendered && rendered.Line == text))
            RewriteParagraph(box, paragraph, text, caretInParagraph, selectionStart, selectionEnd);

        // После Enter редактор создаёт новый абзац сам, и он может унести форматирование соседней
        // строки: заголовок не «переезжает» на следующую строку, а разбитая Enter'ом строка не
        // остаётся со старым кеглем. Смотрим абзацы вокруг курсора и собираем каждый из его же текста.
        RestyleNeighbour(box, paragraph.PreviousBlock as Paragraph);
        RestyleNeighbour(box, paragraph.NextBlock as Paragraph);
    }

    /// <summary>Соседний абзац пересобирается только если он не собран из своего теперешнего текста.
    /// Курсор при этом не двигается: правим не ту строку, в которой он стоит.</summary>
    private void RestyleNeighbour(RichTextBox box, Paragraph? neighbour)
    {
        if (neighbour is null) return;

        string line = ParagraphText(neighbour);
        if (neighbour.Tag is ParagraphMarkup built && built.Line == line) return;

        RewriteParagraph(box, neighbour, line, -1);
    }

    /// <summary>
    /// Перезаписывает части абзаца, не трогая сам абзац: его отступ, межстрочный интервал
    /// и его место в документе остаются прежними. Курсор возвращается туда же; выделение —
    /// если оно было (selectionStart < 0 значит выделения не было). caretOffset < 0 — курсор
    /// остаётся там, где был, потому что правим соседний абзац.
    /// </summary>
    private void RewriteParagraph(RichTextBox box, Paragraph paragraph, string text, int caretOffset,
        int selectionStart = -1, int selectionEnd = -1)
    {
        var caretBefore = box.CaretPosition;

        bool grouped = false;
        _restyling = true;
        try
        {
            box.BeginChange();
            grouped = true;

            EditorDocument.RebuildParagraph(paragraph, text, Appearance(), RenderMarkup);

            if (selectionStart >= 0 && selectionEnd > selectionStart)
            {
                box.Selection.Select(
                    CaretInParagraph(paragraph, selectionStart),
                    CaretInParagraph(paragraph, selectionEnd));
            }
            else if (caretOffset >= 0)
            {
                box.CaretPosition = CaretInParagraph(paragraph, caretOffset);
            }
            else
            {
                // абзац правим чужой: курсор трогать нельзя
                box.CaretPosition = caretBefore;
            }
        }
        catch (Exception)
        {
            // перерисовка абзаца не должна ломать набор текста
        }
        finally
        {
            _restyling = false;
            if (grouped)
            {
                try { box.EndChange(); } catch (Exception) { /* с отменой может быть беда — ввод важнее */ }
            }
        }
    }

    private static TextPointer CaretInParagraph(Paragraph paragraph, int offset)
    {
        if (offset <= 0) return paragraph.ContentStart;

        // Символы считаем сами по кускам текста абзаца: GetPositionAtOffset на границе между
        // кусками разметки («**» и словом) ставит каретку на символ раньше нужного места.
        foreach (Run run in LeafRuns(paragraph))
        {
            int length = run.Text.Length;

            if (offset < length)
                return run.ContentStart.GetPositionAtOffset(offset, LogicalDirection.Forward) ?? run.ContentStart;
            if (offset == length) return run.ContentEnd;

            offset -= length;
        }

        return paragraph.ContentEnd;
    }

    /// <summary>Куски текста абзаца в том порядке, в каком они стоят (курсив и жирный — внутри).</summary>
    private static IEnumerable<Run> LeafRuns(Paragraph paragraph)
    {
        foreach (Inline inline in paragraph.Inlines)
            foreach (Run run in LeafRuns(inline)) yield return run;
    }

    private static IEnumerable<Run> LeafRuns(Inline inline)
    {
        if (inline is Run run)
        {
            yield return run;
            yield break;
        }

        if (inline is Span span)
        {
            foreach (Inline nested in span.Inlines)
                foreach (Run nestedRun in LeafRuns(nested)) yield return nestedRun;
        }
    }

    // ------------------------------------------------------------------ кнопки

    private void OnPrevChapter(object sender, RoutedEventArgs e) => PreviousChapter();
    private void OnNextChapter(object sender, RoutedEventArgs e) => NextChapter();
    private void OnInsertChapter(object sender, RoutedEventArgs e) => InsertChapterHere();
    private void OnDeleteChapter(object sender, RoutedEventArgs e) => DeleteChapterAt(_index);
    private void OnChapterList(object sender, RoutedEventArgs e) => OpenChapterList();
    private void OnTogglePagination(object sender, RoutedEventArgs e) => TogglePagination();
    private void OnExport(object sender, RoutedEventArgs e) => OpenExport();
    private void OnSettings(object sender, RoutedEventArgs e) => OpenSettings(null);

    // ------------------------------------------------------------------ диалоги

    private void OpenChapterList()
    {
        SaveCurrentChapter();
        var window = new ChapterListWindow(this) { Owner = this };
        window.ShowDialog();
        ActiveEditor.Focus();
    }

    private void OpenExport()
    {
        SaveCurrentChapter();

        if (_chapters.Count == 0)
        {
            MessageBox.Show(this, Loc.T("Export.EmptyBook"), Loc.T("Export.Caption"),
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var draft = _book.Clone();
        var window = new ExportDialog(draft, _chapters, _settings.WorkingFolder) { Owner = this };

        if (window.ShowDialog() == true && window.Result is not null)
        {
            var options = window.Result;
            _book.ExportAuthorFirst = options.AuthorFirst;
            _book.ExportAuthorLast = options.AuthorLast;
            _book.ExportAuthor = string.Empty;   // прежнего поля «автор одной строкой» больше нет
            _book.ExportSequenceName = options.SequenceName;
            _book.ExportSequenceNumber = options.SequenceNumber;
            _book.ExportTitle = options.Title;
            _book.ExportGenre = options.Genre;
            _book.ExportAnnotation = options.Annotation;
            _settingsService.SaveBook(_settings.WorkingFolder, _book);

            try
            {
                if (options.Format == ExportFormatKind.Docx) DocxExporter.Export(options.OutputPath, _chapters, _book, _settings);
                else Fb2Exporter.Export(options.OutputPath, _chapters, _book, _settings);
                UpdateSaveState(Loc.T("Status.Done", Path.GetFileName(options.OutputPath)));
            }
            catch (Exception error)
            {
                MessageBox.Show(this, Loc.T("Export.Failed", error.Message), Loc.T("Export.Caption"),
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        ActiveEditor.Focus();
    }

    public void OpenSettings(string? note)
    {
        SaveCurrentChapter();

        var window = new SettingsWindow(_settingsService, _settings, _book, note) { Owner = this };
        if (window.ShowDialog() != true) return;

        var newFolder = window.ResultFolder;

        _settings = window.ResultSettings;
        _book = window.ResultBook;
        ApplyPendingLanguageDefault();
        _template = new ChapterTemplate(_book.ChapterTitleTemplate);

        // диалог уже записал выбранную папку в настройки: сравниваем с той, что окно реально открыло
        bool folderChanged = !string.Equals(newFolder, _sessionFolder ?? _settings.WorkingFolder, StringComparison.OrdinalIgnoreCase);

        _settingsService.SaveGlobal(_settings);
        UpdateButtonTooltips();
        ApplyAppearance();
        ApplyLayout();

        if (folderChanged)
        {
            // настройки книги сохраняем до открытия новой папки: OpenBook перечитывает
            // book.json с диска, иначе выбранный формат теряется
            if (!string.IsNullOrWhiteSpace(newFolder)) _settingsService.SaveBook(newFolder, _book);

            _index = 0;
            OpenBook(newFolder, askIfMissing: false);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(_settings.WorkingFolder))
            {
                _settingsService.SaveBook(_settings.WorkingFolder, _book);
                _settingsService.RememberRecent(_settings, _settings.WorkingFolder);

                // если сменились формат или раскладка, файлы книги должны остаться каноническими
                ReportBookChange(BookMigrator.EnsureCanonical(_settings.WorkingFolder, _settingsService, _book));

                _store = ChapterStoreFactory.Create(_settings.WorkingFolder, _settingsService, _book);
            }

            // позиция глав относится к конкретной папке: при смене папки берём её собственную
            if (!string.Equals(_sessionFolder, _settings.WorkingFolder, StringComparison.OrdinalIgnoreCase))
            {
                _session = _settingsService.LoadSession(_settings.WorkingFolder);
                _sessionFolder = _settings.WorkingFolder;
                _index = 0;
            }

            _caretMemory.Clear();
            ReloadAndFocus(Current?.Number);
        }

        if (_settings.PaginateMode) RebuildPages(); else RenderCurrentChapter();
        UpdateModeVisibility();
        SetFullscreen(_settings.Fullscreen);
        UpdateStatus();
        ActiveEditor.Focus();
    }

    // ------------------------------------------------------------------ статус

    private void UpdateStatus()
    {
        var chapter = Current;

        if (chapter is null)
        {
            ChapterInfoText.Text = Loc.T("Status.NoChapters");
            WordsText.Text = "";
        }
        else
        {
            var title = chapter.ResolveTitle(_template, _book.TitleFromFirstLine);
            ChapterInfoText.Text = Loc.T("Status.ChapterOf", chapter.Number, _chapters.Count, title);

            int words = chapter.WordCount;
            WordsText.Text = Loc.T("Status.Words", words);
        }

        if (_settings.PaginateMode && _pages is not null && _pages.Pages.Count > 0)
        {
            PageText.Visibility = Visibility.Visible;
            PageText.Text = Loc.T("Status.PageOf", _pageIndex + 1, _pages.Pages.Count, _pages.LinesPerPage);
        }
        else
        {
            PageText.Visibility = Visibility.Collapsed;
            PageText.Text = "";
        }

        var modes = new List<string>();
        if (_fullscreen) modes.Add(Loc.T("Status.Fullscreen"));
        if (_settings.PaginateMode) modes.Add(Loc.T("Status.Paginated"));
        modes.Add(Loc.T("Status.AutosaveIn", _settings.AutoSaveDelaySeconds));
        if (MarkersEnabled) modes.Add("Ctrl+B / Ctrl+I");
        modes.Add(Loc.T("Status.F11Hint"));
        ModeText.Text = string.Join("   ·   ", modes);

        FolderText.Text = string.IsNullOrWhiteSpace(_settings.WorkingFolder)
            ? Loc.T("Status.NoFolder")
            : _settings.WorkingFolder;

        // сообщение о перестройке файлов видно в строке статуса до первого сохранения
        if (!string.IsNullOrWhiteSpace(_statusNote)) SaveStateText.Text = _statusNote;
    }

    private void UpdateSaveState(string text) => SaveStateText.Text = text;
}
