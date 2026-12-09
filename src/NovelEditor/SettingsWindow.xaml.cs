using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using NovelEditor.Core;

namespace NovelEditor;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _service;
    private readonly AppSettings _settings;
    private BookSettings _book;

    private string _folder;
    private string _backgroundImage = string.Empty;
    private bool _initialized;
    private bool _capturing;
    private TextBox? _captureTarget;
    private HotkeyAction _captureAction;

    public AppSettings ResultSettings => _settings;
    public BookSettings ResultBook => _book;
    public string ResultFolder => _folder;

    public sealed record GenreOption(string Code, string Label);

    public SettingsWindow(SettingsService service, AppSettings settings, BookSettings book, string? note)
    {
        InitializeComponent();

        _service = service;
        _settings = settings.Clone();
        _book = book.Clone();
        _folder = _settings.WorkingFolder ?? string.Empty;

        PreviewKeyDown += OnKeyDownCapture;

        if (!string.IsNullOrWhiteSpace(note))
        {
            NoteText.Text = note;
            NoteText.Visibility = Visibility.Visible;
        }

        BuildGenreList();
        BuildFontList();
        BuildLanguageCombo();

        FillGlobalFields();
        FillBookFields();
        UpdateTemplateHelp();
        BuildHotkeyRows();

        _initialized = true;
        RunInspector();
    }

    // ------------------------------------------------------------------ заполнение

    private void FillGlobalFields()
    {
        FolderBox.Text = _folder;
        RecentFolders.ItemsSource = _settings.RecentFolders;
        RecentFolders.SelectedIndex = -1;

        FontCombo.Text = _settings.FontFamily;
        SizeBox.Text = _settings.FontSize.ToString("0.##", CultureInfo.InvariantCulture);
        IndentBox.Text = _settings.ParagraphIndentChars.ToString("0.##", CultureInfo.InvariantCulture);
        SpacingBox.Text = _settings.LineSpacing.ToString("0.##", CultureInfo.InvariantCulture);

        WidthSlider.Value = Math.Clamp(_settings.EditorWidthPercent * 100, 10, 90);
        WidthLabel.Text = ((int)Math.Round(WidthSlider.Value)) + "%";

        HeightSlider.Value = Math.Clamp(_settings.EditorHeightPercent * 100, 35, 100);
        HeightLabel.Text = ((int)Math.Round(HeightSlider.Value)) + "%";

        BackgroundBox.Text = _settings.BackgroundColor;
        TextColorBox.Text = _settings.TextColor;
        BackgroundOpacitySlider.Value = Math.Clamp(_settings.BackgroundImageOpacity * 100, 5, 100);
        BackgroundOpacityLabel.Text = ((int)Math.Round(BackgroundOpacitySlider.Value)) + "%";
        _backgroundImage = _settings.BackgroundImage;
        UpdateBackgroundImageLabel();
        UpdateColorPreviews();

        AutoSaveDelayBox.Text = _settings.AutoSaveDelaySeconds.ToString(CultureInfo.InvariantCulture);
        HideCursorCheck.IsChecked = _settings.HideCursorWhenIdle;
        HideStatusBarCheck.IsChecked = _settings.HideStatusBar;
        MarkupCheck.IsChecked = _settings.ShowMarkdownMarkup;

        PaginateCheck.IsChecked = _settings.PaginateMode;
        AutoReplaceCheck.IsChecked = _settings.AutoReplaceEnabled;
        AutoQuotesCheck.IsChecked = _settings.AutoReplaceQuotes;
    }

    private void FillBookFields()
    {
        FormatCombo.SelectedIndex = _book.TextFormat == TextFormatKind.PlainText ? 0 : 1;
        LayoutCombo.SelectedIndex = _book.MarkdownLayout == MarkdownLayoutKind.SingleFile ? 0 : 1;
        LayoutRow.Visibility = _book.TextFormat == TextFormatKind.Markdown ? Visibility.Visible : Visibility.Collapsed;

        TemplateBox.Text = _book.ChapterTitleTemplate;
        TitleFromFirstLineCheck.IsChecked = _book.TitleFromFirstLine;

        AuthorFirstBox.Text = _book.ExportAuthorFirst;
        AuthorLastBox.Text = _book.ExportAuthorLast;
        SeriesBox.Text = _book.ExportSequenceName;
        SeriesNumberBox.Text = _book.ExportSequenceNumber > 0
            ? _book.ExportSequenceNumber.ToString(CultureInfo.InvariantCulture)
            : string.Empty;
        TitleBox.Text = _book.ExportTitle;
        AnnotationBox.Text = _book.ExportAnnotation;
        SelectGenre(_book.ExportGenre);
    }

    private void BuildFontList()
    {
        var families = Fonts.SystemFontFamilies
            .Select(f => f.Source)
            .Distinct()
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
            .ToList();

        FontCombo.ItemsSource = families;
    }

    private void BuildGenreList()
    {
        var options = Fb2Genres.All.Select(g => new GenreOption(g.Code, g.Label)).ToList();
        GenreCombo.ItemsSource = options;
    }

    private void SelectGenre(string code)
    {
        var options = GenreCombo.ItemsSource as List<GenreOption> ?? new List<GenreOption>();
        var match = options.FirstOrDefault(o => string.Equals(o.Code, code, StringComparison.OrdinalIgnoreCase));

        if (match is null && !string.IsNullOrWhiteSpace(code))
        {
            match = new GenreOption(code, Loc.T("Export.CustomGenre", code));
            var extended = new List<GenreOption>(options) { match };
            GenreCombo.ItemsSource = extended;
        }

        GenreCombo.SelectedItem = match ?? options.FirstOrDefault();
    }

    private void BuildHotkeyRows()
    {
        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            var panel = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 1, 0, 1) };

            var label = new TextBlock
            {
                Text = HotkeyMap.Label(action),
                Width = 176,
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            DockPanel.SetDock(label, Dock.Left);

            var capture = new Button
            {
                Style = (Style)FindResource("FlatButton"),
                MinWidth = 30,
                Height = 24,
                Content = "⌨",
                ToolTip = Loc.T("Settings.HotkeyAssignTooltip")
            };
            DockPanel.SetDock(capture, Dock.Right);

            var box = new TextBox
            {
                Style = (Style)FindResource("FieldBox"),
                Text = HotkeyMap.GestureFor(_settings.Hotkeys, action).Format()
            };

            box.TextChanged += (_, _) =>
            {
                if (!_initialized) return;
                _settings.Hotkeys[action.ToString()] = box.Text;
            };

            capture.Click += (_, _) => StartCapture(action, box);

            panel.Children.Add(label);
            panel.Children.Add(capture);
            panel.Children.Add(box);
            HotkeyPanel.Children.Add(panel);
        }
    }

    private void StartCapture(HotkeyAction action, TextBox box)
    {
        _captureAction = action;
        _captureTarget = box;
        _capturing = true;
        CaptureCheck.IsChecked = true;
        HotkeyHint.Text = Loc.T("Settings.HotkeyPressFor", HotkeyMap.Label(action));
    }

    private void OnCaptureToggled(object sender, RoutedEventArgs e)
    {
        _capturing = CaptureCheck.IsChecked == true;
        HotkeyHint.Text = _capturing ? Loc.T("Settings.HotkeyPress") : string.Empty;
    }

    private void OnKeyDownCapture(object sender, KeyEventArgs e)
    {
        if (!_capturing || _captureTarget is null) return;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key is Key.None
            or Key.LeftCtrl or Key.RightCtrl
            or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin)
        {
            e.Handled = true;
            return;
        }

        e.Handled = true;
        _capturing = false;
        CaptureCheck.IsChecked = false;

        var gesture = new Gesture(Keyboard.Modifiers, key);
        if (!Gesture.TryParse(gesture.Format(), out var parsed))
        {
            HotkeyHint.Text = Loc.T("Settings.HotkeyBadCombo");
            return;
        }

        var name = _captureAction.ToString();
        var previous = HotkeyMap.GestureFor(_settings.Hotkeys, _captureAction).Format();

        // если комбинация уже занята — меняем местами
        var conflict = HotkeyMap.FindConflict(_settings.Hotkeys, name, parsed);
        if (conflict is not null) _settings.Hotkeys[conflict] = previous;

        _settings.Hotkeys[name] = parsed.Format();
        _captureTarget.Text = parsed.Format();
        HotkeyHint.Text = Loc.T("Settings.HotkeyAssigned", HotkeyMap.Label(_captureAction), parsed.Format());
    }

    // ------------------------------------------------------------------ события

    private void OnChooseFolder(object sender, RoutedEventArgs e)
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = Loc.T("Settings.FolderBrowserDescription"),
            ShowNewFolderButton = true,
            UseDescriptionForTitle = true
        };

        if (Directory.Exists(_folder)) dialog.SelectedPath = _folder;

        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        ApplyFolder(dialog.SelectedPath);
    }

    private void OnRecentFolderSelected(object sender, SelectionChangedEventArgs e)
    {
        if (!_initialized) return;
        if (RecentFolders.SelectedItem is not string folder) return;
        ApplyFolder(folder);
        RecentFolders.SelectedIndex = -1;
    }

    private void ApplyFolder(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return;

        _folder = folder.Trim();
        FolderBox.Text = _folder;

        if (_service.HasMarker(_folder))
        {
            _book = _service.LoadBook(_folder);
            FillBookFields();
        }

        RunInspector();
    }

    private void OnFormatChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_initialized) return;

        _book.TextFormat = FormatCombo.SelectedIndex == 0 ? TextFormatKind.PlainText : TextFormatKind.Markdown;
        LayoutRow.Visibility = _book.TextFormat == TextFormatKind.Markdown ? Visibility.Visible : Visibility.Collapsed;
        RunInspector();
    }

    private void OnTemplateChanged(object sender, TextChangedEventArgs e)
    {
        if (!_initialized) return;

        _book.ChapterTitleTemplate = TemplateBox.Text;
        var template = new ChapterTemplate(TemplateBox.Text);
        UpdateTemplateHelp();
        RunInspector();
    }

    private void BuildLanguageCombo()
    {
        LanguageCombo.Items.Clear();
        foreach (var language in Loc.Languages)
        {
            var (open, close) = Loc.QuotePair(language);

            // Полное название языка показываем в списке, короткое и его кавычки — в подсказке.
            LanguageCombo.Items.Add(new ComboBoxItem
            {
                Content = Loc.NativeName(language),
                ToolTip = $"{Loc.ShortName(language)} · {open} {close}",
                Tag = language
            });
        }

        var current = Loc.FromCode(_settings.Language);
        foreach (var item in LanguageCombo.Items.OfType<ComboBoxItem>())
        {
            if ((AppLanguage)item.Tag == current)
            {
                LanguageCombo.SelectedItem = item;
                return;
            }
        }

        if (LanguageCombo.Items.Count > 0) LanguageCombo.SelectedIndex = 0;
    }

    // Что показывает выпадающий список языков — нужно проверке интерфейса (--uitype).
    internal IReadOnlyList<object> LanguageItemsForTest => LanguageCombo.Items.OfType<object>().ToList();

    // Хук автотеста: чекбокс форматирования разметки — как он заполнен и что отдаёт в настройки.
    internal bool MarkupCheckForTest
    {
        get => MarkupCheck.IsChecked == true;
        set => MarkupCheck.IsChecked = value;
    }

    internal bool CollectForTest() => CollectValues(out _);

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_initialized) return;
        if (LanguageCombo.SelectedItem is not ComboBoxItem item) return;

        var language = (AppLanguage)item.Tag;
        Loc.SetLanguage(language);
        _settings.Language = Loc.Code(language);
        _book.ChapterTitleTemplate = Loc.LocalizeChapterTemplate(_book.ChapterTitleTemplate);
        TemplateBox.Text = _book.ChapterTitleTemplate;
        RefreshLocalizedTexts();
    }

    /// <summary>Надписи окна перечитываются из таблицы нового языка.</summary>
    private void RefreshLocalizedTexts()
    {
        BuildGenreList();
        SelectGenre(_book.ExportGenre);
        HotkeyPanel.Children.Clear();
        BuildHotkeyRows();
        UpdateBackgroundImageLabel();
        UpdateTemplateHelp();
        RunInspector();
    }

    private void UpdateTemplateHelp()
    {
        var template = new ChapterTemplate(TemplateBox.Text);
        TemplateHelp.Text = ChapterTemplate.IsValid(TemplateBox.Text)
            ? Loc.T("Settings.TemplateHelpValid", template.Render(1), template.Render(42), template.Render(301))
            : Loc.T("Settings.TemplateNeedsToken");
    }

    private void OnInspectorRefresh(object sender, RoutedEventArgs e)    {
        if (!_initialized) return;

        _book.MarkdownLayout = LayoutCombo.SelectedIndex == 0 ? MarkdownLayoutKind.SingleFile : MarkdownLayoutKind.MultipleFiles;
        _book.TitleFromFirstLine = TitleFromFirstLineCheck.IsChecked == true;
        _settings.PaginateMode = PaginateCheck.IsChecked == true;
        _settings.AutoReplaceEnabled = AutoReplaceCheck.IsChecked == true;
        _settings.AutoReplaceQuotes = AutoQuotesCheck.IsChecked == true;
        RunInspector();
    }

    private void OnWidthChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        WidthLabel.Text = ((int)Math.Round(e.NewValue)) + "%";
    }

    private void OnHeightChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        HeightLabel.Text = ((int)Math.Round(e.NewValue)) + "%";
    }

    private void OnBackgroundSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        BackgroundOpacityLabel.Text = ((int)Math.Round(e.NewValue)) + "%";
    }

    private void OnColorTextChanged(object sender, TextChangedEventArgs e) => UpdateColorPreviews();

    private void UpdateColorPreviews()
    {
        BackgroundPreview.Background = BrushFromHex(BackgroundBox.Text, System.Windows.Media.Brushes.White);
        TextPreview.Background = BrushFromHex(TextColorBox.Text, System.Windows.Media.Brushes.Black);
    }

    private static System.Windows.Media.Brush BrushFromHex(string? hex, System.Windows.Media.Brush fallback)
    {
        try
        {
            var value = System.Windows.Media.ColorConverter.ConvertFromString((hex ?? string.Empty).Trim());
            return value is System.Windows.Media.Color color ? new System.Windows.Media.SolidColorBrush(color) : fallback;
        }
        catch (Exception)
        {
            return fallback;
        }
    }

    private void UpdateBackgroundImageLabel()
    {
        if (Backdrop.IsEmpty(_backgroundImage))
        {
            BackgroundImageText.Text = Loc.T("Settings.BackgroundNone");
            return;
        }

        if (Backdrop.IsDefaultToken(_backgroundImage))
        {
            BackgroundImageText.Text = Loc.T("Settings.BackgroundDefault");
            return;
        }

        BackgroundImageText.Text = Path.GetFileName(_backgroundImage);
    }

    private void OnChooseBackgroundImage(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = Loc.T("Settings.ImageDialogTitle"),
            Filter = Loc.T("Settings.ImageFilter"),
            CheckFileExists = true,
        };

        if (dialog.ShowDialog(this) != true) return;

        _backgroundImage = dialog.FileName;
        UpdateBackgroundImageLabel();
    }

    private void OnDefaultBackgroundImage(object sender, RoutedEventArgs e)
    {
        _backgroundImage = Backdrop.DefaultImageToken;
        UpdateBackgroundImageLabel();
    }

    private void OnClearBackgroundImage(object sender, RoutedEventArgs e)
    {
        _backgroundImage = string.Empty;
        UpdateBackgroundImageLabel();
    }

    /// <summary>Открывает окно правил автозамены. Принятые правила кладутся в черновик настроек.</summary>
    private void OnOpenReplacements(object sender, RoutedEventArgs e)
    {
        _settings.AutoReplaceEnabled = AutoReplaceCheck.IsChecked == true;
        _settings.AutoReplaceQuotes = AutoQuotesCheck.IsChecked == true;

        var window = new ReplacementsWindow(_settings.AutoReplaceRules) { Owner = this };
        if (window.ShowDialog() != true) return;

        var rules = window.ResultRules;
        AutoReplace.Normalize(rules);
        _settings.AutoReplaceRules = rules;
    }

    private void OnResetHotkeys(object sender, RoutedEventArgs e)
    {
        _settings.Hotkeys = HotkeyMap.Defaults();
        HotkeyPanel.Children.Clear();
        BuildHotkeyRows();
        HotkeyHint.Text = Loc.T("Settings.HotkeysResetDone");
    }

    private void RunInspector()
    {
        if (_book.TextFormat == TextFormatKind.PlainText)
        {
            MarkersNote.Text = _book.AllowMarkersInPlainText
                ? Loc.T("Settings.MarkersPlainOn")
                : Loc.T("Settings.MarkersPlainOff");
        }
        else
        {
            string layout = _book.MarkdownLayout == MarkdownLayoutKind.SingleFile
                ? Loc.T("Settings.LayoutSingleNote")
                : Loc.T("Settings.LayoutMultiNote");

            MarkersNote.Text = Loc.T("Settings.MarkdownNoteStart") + layout +
                               Loc.T("Settings.MarkdownNoteEnd");
        }

        var issues = BookFolderInspector.Inspect(_folder, _book, _service);
        var builder = new System.Text.StringBuilder();

        foreach (var issue in issues)
        {
            if (issue.Severity == IssueSeverity.Info && issues.Count > 3) continue;
            builder.AppendLine(issue.Message);
        }

        InspectorText.Text = builder.ToString().Trim();
        InspectorText.Foreground = BrushFor(issues);
    }

    private static System.Windows.Media.Brush BrushFor(IReadOnlyList<FolderIssue> issues)
    {
        if (issues.Any(i => i.Severity == IssueSeverity.Error)) return System.Windows.Media.Brushes.Firebrick;
        if (issues.Any(i => i.Severity == IssueSeverity.Warning)) return System.Windows.Media.Brushes.DarkGoldenrod;
        return System.Windows.Media.Brushes.DimGray;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (!CollectValues(out var problem))
        {
            ValidationText.Text = problem;
            return;
        }

        _settings.WorkingFolder = _folder;
        _settings.Normalize();
        _book.Normalize();

        var issues = BookFolderInspector.Inspect(_folder, _book, _service);
        if (BookFolderInspector.HasErrors(issues))
        {
            ValidationText.Text = Loc.T("Settings.FolderUnsuitable", issues.First(i => i.Severity == IssueSeverity.Error).Message);
            InspectorText.Text = BookFolderInspector.Summarize(issues);
            InspectorText.Foreground = BrushFor(issues);
            return;
        }

        if (!string.IsNullOrWhiteSpace(_folder)) _service.RememberRecent(_settings, _folder);

        DialogResult = true;
        Close();
    }

    private bool CollectValues(out string problem)
    {
        problem = string.Empty;

        if (_folder.Length == 0) { problem = Loc.T("Settings.NeedFolder"); return false; }
        if (!Directory.Exists(_folder)) { problem = Loc.T("Settings.FolderMissing"); return false; }

        if (!TryNumber(SizeBox.Text, 8, 72, out var fontSize)) { problem = Loc.T("Settings.NeedFontSize"); return false; }
        if (!TryNumber(IndentBox.Text, 0, 20, out var indent)) { problem = Loc.T("Settings.NeedIndent"); return false; }
        if (!TryNumber(SpacingBox.Text, 1.0, 3.0, out var spacing)) { problem = Loc.T("Settings.NeedSpacing"); return false; }
        if (!TryNumber(AutoSaveDelayBox.Text, 1, 120, out var delay)) { problem = Loc.T("Settings.NeedAutosaveDelay"); return false; }
        if (!Backdrop.LooksLikeColor(BackgroundBox.Text)) { problem = Loc.T("Settings.NeedBackgroundColor"); return false; }
        if (!Backdrop.LooksLikeColor(TextColorBox.Text)) { problem = Loc.T("Settings.NeedTextColor"); return false; }
        if (!Backdrop.IsEmpty(_backgroundImage) && !Backdrop.IsDefaultToken(_backgroundImage) && !File.Exists(_backgroundImage))
        {
            problem = Loc.T("Settings.ImageMissing", _backgroundImage);
            return false;
        }

        _settings.FontFamily = string.IsNullOrWhiteSpace(FontCombo.Text) ? "Georgia" : FontCombo.Text.Trim();
        _settings.FontSize = fontSize;
        _settings.ParagraphIndentChars = indent;
        _settings.LineSpacing = spacing;
        _settings.EditorWidthPercent = WidthSlider.Value / 100.0;
        _settings.EditorHeightPercent = HeightSlider.Value / 100.0;
        _settings.TextColor = TextColorBox.Text.Trim();
        _settings.BackgroundColor = BackgroundBox.Text.Trim();
        _settings.BackgroundImage = _backgroundImage;
        _settings.BackgroundImageOpacity = BackgroundOpacitySlider.Value / 100.0;
        _settings.AutoSaveDelaySeconds = (int)Math.Round(delay);
        _settings.HideCursorWhenIdle = HideCursorCheck.IsChecked == true;
        _settings.HideStatusBar = HideStatusBarCheck.IsChecked == true;
        _settings.ShowMarkdownMarkup = MarkupCheck.IsChecked == true;
        _settings.PaginateMode = PaginateCheck.IsChecked == true;
        _settings.AutoReplaceEnabled = AutoReplaceCheck.IsChecked == true;
        _settings.AutoReplaceQuotes = AutoQuotesCheck.IsChecked == true;

        _book.ExportAuthorFirst = AuthorFirstBox.Text.Trim();
        _book.ExportAuthorLast = AuthorLastBox.Text.Trim();
        _book.ExportAuthor = string.Empty;   // прежнего поля «автор одной строкой» больше нет
        _book.ExportSequenceName = SeriesBox.Text.Trim();
        _book.ExportSequenceNumber = int.TryParse(SeriesNumberBox.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : 0;
        _book.ExportTitle = TitleBox.Text.Trim();
        _book.ExportAnnotation = AnnotationBox.Text;
        _book.ExportGenre = GenreCombo.SelectedItem is GenreOption option ? option.Code : "roman";

        HotkeyMap.Normalize(_settings.Hotkeys);
        return true;
    }

    private static bool TryNumber(string text, double min, double max, out double value)
    {
        text = (text ?? string.Empty).Trim().Replace(',', '.');
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
               && value >= min && value <= max;
    }

    /// <summary>Хук автотеста: прокручивает настройки к нижним группам, чтобы снять их на экран.</summary>
    internal void ScrollSettingsForTest() => SettingsScroll.ScrollToVerticalOffset(SettingsScroll.ScrollableHeight * 0.5);

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
