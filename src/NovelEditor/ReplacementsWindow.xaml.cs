using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using NovelEditor.Core;

namespace NovelEditor;

/// <summary>
/// Окно правил автозамены. Устроено как окно списка глав: подпись сверху, список строк,
/// кнопки справа внизу. Открывается кнопкой «Замены» в настройках приложения.
/// Правила правятся прямо в списке: галочка — правило работает, два поля — «из» и «в».
/// </summary>
public partial class ReplacementsWindow : Window
{
    private readonly ObservableCollection<AutoReplaceRule> _rules = new();

    /// <summary>Правила на момент закрытия окна (настройки применят их только если результат принят).</summary>
    public List<AutoReplaceRule> ResultRules =>
        _rules.Select(rule => new AutoReplaceRule(rule.From, rule.To, rule.Enabled)).ToList();

    public ReplacementsWindow(IEnumerable<AutoReplaceRule> rules)
    {
        InitializeComponent();

        foreach (var rule in rules ?? Enumerable.Empty<AutoReplaceRule>())
        {
            if (rule is null) continue;
            _rules.Add(new AutoReplaceRule(rule.From, rule.To, rule.Enabled));
        }

        RuleList.ItemsSource = _rules;
        RefreshSummary();
    }

    private void RefreshSummary()
    {
        int working = AutoReplace.CountEnabled(_rules);
        var (open, close) = Loc.QuotePair(Loc.Language);
        SummaryText.Text = Loc.T("Replacements.Summary", _rules.Count, working, AutoReplace.Preview(" "))
                           + "  ·  " + Loc.T("Replacements.QuotesNote", open, close);

        var rule = Selected();
        PreviewText.Text = rule is null || rule.From.Length == 0
            ? Loc.T("Replacements.PreviewEmpty")
            : Loc.T("Replacements.PreviewLine", AutoReplace.Preview(rule.From), AutoReplace.Preview(rule.To));

        DeleteSelectedButton.IsEnabled = Selected() is not null;
    }

    private AutoReplaceRule? Selected() => RuleList.SelectedItem as AutoReplaceRule;

    // Нужно проверке интерфейса (--uitype).
    internal string SummaryForTest => SummaryText.Text;

    private void OnRuleSelected(object sender, SelectionChangedEventArgs e) => RefreshSummary();

    private void OnRuleToggled(object sender, RoutedEventArgs e) => RefreshSummary();

    private void OnRuleTextChanged(object sender, TextChangedEventArgs e) => RefreshSummary();

    private void OnAdd(object sender, RoutedEventArgs e)
    {
        var rule = new AutoReplaceRule(string.Empty, string.Empty, true);
        _rules.Add(rule);
        RuleList.SelectedItem = rule;
        RuleList.ScrollIntoView(rule);
        RefreshSummary();
    }

    private void OnDeleteSelected(object sender, RoutedEventArgs e)
    {
        var rule = Selected();
        if (rule is null) return;

        _rules.Remove(rule);
        RefreshSummary();
    }

    private void OnDeleteRow(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element) return;
        if (element.DataContext is not AutoReplaceRule rule) return;

        _rules.Remove(rule);
        RefreshSummary();
    }

    private void OnReset(object sender, RoutedEventArgs e)
    {
        _rules.Clear();
        foreach (var rule in AutoReplace.DefaultRules()) _rules.Add(rule);
        RefreshSummary();
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
