using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Dex.Models;
using Dex.Services;

namespace Dex.Views;

/// <summary>
/// In-window help drawer. It contains no Window or dialog of its own.
/// The MainWindow owns presentation and handles clipboard/mail actions.
/// </summary>
public partial class HelpPanel : UserControl
{
    private readonly HelpContentService _helpContentService = new();
    private readonly ThemeService _themeService;

    public event EventHandler? CloseRequested;
    public event EventHandler? CopyEmailRequested;
    public event EventHandler? CopyEulaRequested;
    public event EventHandler? EmailSupportRequested;

    public string EulaText => EulaTextBox.Text;

    public HelpPanel()
    {
        InitializeComponent();

        _themeService = ((App)Application.Current).ThemeService;
        _themeService.ThemeChanged += ThemeService_ThemeChanged;
        UpdateBrandLogo(_themeService.CurrentTheme);

        ShortcutsItemsControl.ItemsSource = _helpContentService.Shortcuts;
        AboutVersionText.Text = $"DEX v{UpdateService.GetCurrentAppVersion()}";
        EulaTextBox.Text = _helpContentService.LoadEulaText();

        RenderFaqs();
    }

    private void ThemeService_ThemeChanged(AppTheme theme) =>
        UpdateBrandLogo(theme);

    private void UpdateBrandLogo(AppTheme theme)
    {
        var logoFile = theme is AppTheme.EspressoDark or AppTheme.ObsidianCopper
            ? "dex-logo-dark.png"
            : "dex-logo.png";
        BrandLogoImage.Source = new BitmapImage(
            new Uri($"pack://application:,,,/Assets/{logoFile}", UriKind.Absolute));
    }

    public void FocusSearchBox()
    {
        FaqSearchTextBox.Focus();
        Keyboard.Focus(FaqSearchTextBox);
        FaqSearchTextBox.CaretIndex = FaqSearchTextBox.Text.Length;
    }

    /// <summary>Restores the default FAQ view when the drawer is opened again.</summary>
    public void ResetView()
    {
        EulaView.Visibility = Visibility.Collapsed;
        MainHelpView.Visibility = Visibility.Visible;
        FaqSearchTextBox.Clear();
        MainHelpScrollViewer.ScrollToTop();
    }

    private void RenderFaqs()
    {
        var query = FaqSearchTextBox.Text;
        var matches = _helpContentService.FilterFaqs(query);
        var hasQuery = !string.IsNullOrWhiteSpace(query);

        FaqGroupsPanel.Children.Clear();

        foreach (var category in _helpContentService.AllFaqs
                     .Select(faq => faq.Category)
                     .Distinct(StringComparer.Ordinal))
        {
            var categoryFaqs = matches
                .Where(faq => string.Equals(faq.Category, category, StringComparison.Ordinal))
                .ToList();

            if (categoryFaqs.Count == 0)
                continue;

            var categoryHeading = new TextBlock
            {
                Text = category,
                FontSize = 11,
                FontWeight = FontWeights.Bold,
                Margin = new Thickness(0, 5, 0, 8),
                TextWrapping = TextWrapping.Wrap
            };
            categoryHeading.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
            FaqGroupsPanel.Children.Add(categoryHeading);

            foreach (var faq in categoryFaqs)
            {
                var question = new TextBlock
                {
                    Text = faq.Question,
                    FontSize = 11.5,
                    FontWeight = FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 17
                };
                question.SetResourceReference(TextBlock.ForegroundProperty, "TextPrimary");

                var answer = new TextBlock
                {
                    Text = faq.Answer,
                    FontSize = 11.5,
                    TextWrapping = TextWrapping.Wrap,
                    LineHeight = 19
                };
                answer.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

                var answerSurface = new Border
                {
                    CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(2, 7, 2, 1),
                    Child = answer
                };
                answerSurface.SetResourceReference(Border.BackgroundProperty, "SubtleSurfaceBg");

                var expander = new Expander
                {
                    Header = question,
                    Content = answerSurface,
                    IsExpanded = hasQuery,
                    Margin = new Thickness(0, 0, 0, 7),
                    Style = (Style)FindResource("HelpFaqExpanderStyle")
                };
                FaqGroupsPanel.Children.Add(expander);
            }
        }

        NoFaqMatchesPanel.Visibility = matches.Count == 0
            ? Visibility.Visible
            : Visibility.Collapsed;
        FaqSearchPlaceholder.Visibility = hasQuery
            ? Visibility.Collapsed
            : Visibility.Visible;
        ClearFaqSearchButton.Visibility = query.Length > 0
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void FaqSearchTextBox_TextChanged(object sender, TextChangedEventArgs e) =>
        RenderFaqs();

    private void ClearFaqSearchButton_Click(object sender, RoutedEventArgs e)
    {
        FaqSearchTextBox.Clear();
        FocusSearchBox();
    }

    private void ViewEulaButton_Click(object sender, RoutedEventArgs e)
    {
        MainHelpView.Visibility = Visibility.Collapsed;
        EulaView.Visibility = Visibility.Visible;
        EulaTextBox.ScrollToHome();
    }

    private void BackToFaqsButton_Click(object sender, RoutedEventArgs e)
    {
        EulaView.Visibility = Visibility.Collapsed;
        MainHelpView.Visibility = Visibility.Visible;
    }

    private void CopyEmailButton_Click(object sender, RoutedEventArgs e) =>
        CopyEmailRequested?.Invoke(this, EventArgs.Empty);

    private void EmailSupportButton_Click(object sender, RoutedEventArgs e) =>
        EmailSupportRequested?.Invoke(this, EventArgs.Empty);

    private void CopyEulaButton_Click(object sender, RoutedEventArgs e) =>
        CopyEulaRequested?.Invoke(this, EventArgs.Empty);

    private void CloseButton_Click(object sender, RoutedEventArgs e) =>
        CloseRequested?.Invoke(this, EventArgs.Empty);
}
