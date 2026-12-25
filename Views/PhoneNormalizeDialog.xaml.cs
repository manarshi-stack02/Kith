using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using Kith.Services;

namespace Kith.Views;

public partial class PhoneNormalizeDialog : Window
{
    private readonly ObservableCollection<PhoneNormalizationItem> _items;

    public IReadOnlyList<PhoneNormalizationItem> SelectedChanges =>
        _items.Where(item => item.IsSelected).ToList();

    public PhoneNormalizeDialog(IEnumerable<PhoneNormalizationItem> previewItems)
    {
        ArgumentNullException.ThrowIfNull(previewItems);

        _items = new ObservableCollection<PhoneNormalizationItem>(previewItems);
        if (_items.Count == 0)
            throw new ArgumentException(
                "The phone normalisation preview cannot be empty.",
                nameof(previewItems));

        InitializeComponent();
        ((App)Application.Current).ThemeService.ApplyWindowTitleBar(this);

        ChangesItemsControl.ItemsSource = _items;
        var contactCount = _items
            .Select(item => item.ContactId)
            .Distinct(StringComparer.Ordinal)
            .Count();

        SummaryText.Text =
            $"{_items.Count} phone number(s) can be normalised across {contactCount} contact(s).";

        UpdateSelectionSummary();
    }

    private void SelectAll_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        SetAllSelected(true);
        e.Handled = true;
    }

    private void SelectNone_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        SetAllSelected(false);
        e.Handled = true;
    }

    private void SetAllSelected(bool selected)
    {
        foreach (var item in _items)
            item.IsSelected = selected;

        ChangesItemsControl.Items.Refresh();
        UpdateSelectionSummary();
    }

    private void SelectionCheckBox_Changed(object sender, RoutedEventArgs e) =>
        UpdateSelectionSummary();

    private void UpdateSelectionSummary()
    {
        var selectedCount = _items.Count(item => item.IsSelected);
        SelectedCountText.Text =
            $"{selectedCount} of {_items.Count} phone number(s) selected.";
        ApplySelectedButton.IsEnabled = selectedCount > 0;
    }

    private void ApplySelectedButton_Click(object sender, RoutedEventArgs e)
    {
        if (!_items.Any(item => item.IsSelected))
            return;

        DialogResult = true;
    }
}
