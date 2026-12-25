using System.Windows;
using Kith.Services;

namespace Kith.Views;

/// <summary>
/// A view-only settings surface. Database and import/export operations are
/// delegated to MainWindow through events so service ownership stays there.
/// </summary>
public partial class SettingsDialog : Window
{
    public event EventHandler? OpenFolderRequested;
    public event EventHandler? OpenDatabaseRequested;
    public event EventHandler? NewDatabaseRequested;
    public event EventHandler? RefreshRequested;
    public event EventHandler? ImportCsvRequested;
    public event EventHandler? ExportCsvRequested;
    public event EventHandler? ImportVCardRequested;
    public event EventHandler? ExportVCardRequested;
    public event EventHandler? NormalizePhoneNumbersRequested;

    public SettingsDialog(string databasePath)
    {
        InitializeComponent();
        ((App)Application.Current).ThemeService.ApplyWindowTitleBar(this);
        UpdateDatabasePath(databasePath);
    }

    public void UpdateDatabasePath(string? databasePath)
    {
        DatabasePathText.Text = string.IsNullOrWhiteSpace(databasePath)
            ? "No workbook selected"
            : databasePath;
        DatabasePathText.ToolTip = DatabasePathText.Text;
    }

    private void OpenFolderButton_Click(object sender, RoutedEventArgs e) =>
        OpenFolderRequested?.Invoke(this, EventArgs.Empty);

    private void OpenDatabaseButton_Click(object sender, RoutedEventArgs e) =>
        OpenDatabaseRequested?.Invoke(this, EventArgs.Empty);

    private void NewDatabaseButton_Click(object sender, RoutedEventArgs e) =>
        NewDatabaseRequested?.Invoke(this, EventArgs.Empty);

    private void RefreshButton_Click(object sender, RoutedEventArgs e) =>
        RefreshRequested?.Invoke(this, EventArgs.Empty);

    private void ImportCsvButton_Click(object sender, RoutedEventArgs e) =>
        ImportCsvRequested?.Invoke(this, EventArgs.Empty);

    private void ExportCsvButton_Click(object sender, RoutedEventArgs e) =>
        ExportCsvRequested?.Invoke(this, EventArgs.Empty);

    private void ImportVCardButton_Click(object sender, RoutedEventArgs e) =>
        ImportVCardRequested?.Invoke(this, EventArgs.Empty);

    private void ExportVCardButton_Click(object sender, RoutedEventArgs e) =>
        ExportVCardRequested?.Invoke(this, EventArgs.Empty);

    private void NormalizePhoneNumbersButton_Click(object sender, RoutedEventArgs e) =>
        NormalizePhoneNumbersRequested?.Invoke(this, EventArgs.Empty);
}
