using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Kith.Helpers;
using Kith.Models;
using Kith.Services;

namespace Kith.Views;

public partial class QuickSearchWindow : Window
{
    private const string AllCategoriesLabel = "All Categories";

    private readonly ContactFilterService _filterService;
    private readonly Action<Contact> _copyContact;
    private readonly Action<Contact> _openWhatsApp;
    private readonly Action<Contact> _openInKith;
    private readonly ObservableCollection<Contact> _results = new();

    private List<Contact> _latestContacts = new();
    private bool _isHiding;
    private bool _allowClose;

    public QuickSearchWindow(
        ContactFilterService filterService,
        Action<Contact> copyContact,
        Action<Contact> openWhatsApp,
        Action<Contact> openInKith)
    {
        _filterService = filterService;
        _copyContact = copyContact;
        _openWhatsApp = openWhatsApp;
        _openInKith = openInKith;

        InitializeComponent();
        ResultsList.ItemsSource = _results;
    }

    public void ShowForContacts(IEnumerable<Contact> contacts)
    {
        _latestContacts = contacts.ToList();
        SearchBox.Text = string.Empty;
        RefreshResults();

        var workArea = SystemParameters.WorkArea;
        Left = workArea.Left + ((workArea.Width - Width) / 2);
        Top = workArea.Top + (workArea.Height * 0.20);

        if (!IsVisible)
            Show();

        WindowState = WindowState.Normal;
        Activate();

        var handle = new WindowInteropHelper(this).Handle;
        if (handle != IntPtr.Zero)
            SetForegroundWindow(handle);

        Dispatcher.BeginInvoke(new Action(() =>
        {
            SearchBox.Focus();
            Keyboard.Focus(SearchBox);
            SearchBox.CaretIndex = SearchBox.Text.Length;

            var currentHandle = new WindowInteropHelper(this).Handle;
            if (currentHandle != IntPtr.Zero)
                SetForegroundWindow(currentHandle);
        }));
    }

    public void CloseForApplicationExit()
    {
        _allowClose = true;
        Close();
    }

    public void HideFromUser()
    {
        if (_isHiding || !IsVisible)
            return;

        _isHiding = true;

        try
        {
            Hide();
        }
        finally
        {
            _isHiding = false;
        }
    }

    private void SearchBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        RefreshResults();
    }

    private void RefreshResults()
    {
        var filtered = _filterService.FilterContacts(
            _latestContacts,
            SearchBox?.Text,
            AllCategoriesLabel,
            AllCategoriesLabel);

        _results.Clear();

        foreach (var contact in filtered)
            _results.Add(contact);

        ResultsList.SelectedIndex = _results.Count > 0 ? 0 : -1;

        if (ResultsList.SelectedItem is Contact selected)
            ResultsList.ScrollIntoView(selected);
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            HideFromUser();
            return;
        }

        if (e.Key == Key.Down)
        {
            e.Handled = true;
            MoveSelection(1);
            return;
        }

        if (e.Key == Key.Up)
        {
            e.Handled = true;
            MoveSelection(-1);
            return;
        }

        if (e.Key != Key.Enter)
            return;

        e.Handled = true;

        var contact = ResultsList.SelectedItem as Contact ??
                      ResultsList.Items.Cast<Contact>().FirstOrDefault();

        if (contact is null)
            return;

        if ((Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            _openWhatsApp(contact);
            HideFromUser();
        }
        else if ((Keyboard.Modifiers & ModifierKeys.Shift) == ModifierKeys.Shift)
        {
            HideFromUser();
            _openInKith(contact);
        }
        else
        {
            _copyContact(contact);
            HideFromUser();
        }
    }

    private void MoveSelection(int offset)
    {
        if (_results.Count == 0)
            return;

        var current = ResultsList.SelectedIndex;
        var next = current < 0
            ? 0
            : Math.Clamp(current + offset, 0, _results.Count - 1);

        ResultsList.SelectedIndex = next;
        ResultsList.ScrollIntoView(ResultsList.SelectedItem);
    }

    private void ResultsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ResultsList.SelectedItem is not Contact contact)
            return;

        _copyContact(contact);
        HideFromUser();
    }

    private void QuickSearchWindow_Deactivated(object? sender, EventArgs e)
    {
        HideFromUser();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!_allowClose)
        {
            e.Cancel = true;
            HideFromUser();
            return;
        }

        base.OnClosing(e);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);
}
