using System;
using System.Windows;
using System.Windows.Input;

namespace Nimbus.Views;

/// <summary>A small themed input dialog with one or two text fields.</summary>
public partial class PromptWindow : Window
{
    private readonly Func<string, string, string?>? _validate;

    private PromptWindow(string title, string message, string label1, string? label2, string okText,
        string initial1, Func<string, string, string?>? validate)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        Label1.Text = label1.ToUpperInvariant();
        Field1.Text = initial1;
        OkText.Text = okText.ToUpperInvariant();
        _validate = validate;

        if (label2 is not null)
        {
            Label2.Text = label2.ToUpperInvariant();
            SecondField.Visibility = Visibility.Visible;
        }

        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Loaded += (_, _) => { Field1.Focus(); Field1.SelectAll(); };
    }

    /// <summary>
    /// Shows the dialog. Returns (field1, field2) or null if cancelled. <paramref name="validate"/>
    /// returns an error message to keep the dialog open, or null to accept.
    /// </summary>
    public static (string First, string Second)? Ask(Window? owner, string title, string message, string label1,
        string? label2 = null, string okText = "OK", string initial = "", Func<string, string, string?>? validate = null)
    {
        var dialog = new PromptWindow(title, message, label1, label2, okText, initial, validate);
        if (owner is { IsVisible: true }) dialog.Owner = owner;
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        return dialog.ShowDialog() == true ? (dialog.Field1.Text.Trim(), dialog.Field2.Text.Trim()) : null;
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var error = _validate?.Invoke(Field1.Text.Trim(), Field2.Text.Trim());
        if (error is not null)
        {
            ErrorText.Text = error;
            ErrorText.Visibility = Visibility.Visible;
            return;
        }
        DialogResult = true;
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
