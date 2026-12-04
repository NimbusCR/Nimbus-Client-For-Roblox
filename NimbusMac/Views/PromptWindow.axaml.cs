using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;

namespace Nimbus.Views;

/// <summary>A small themed dialog: one or two text fields, or just a question with OK / Cancel.</summary>
public partial class PromptWindow : Window
{
    private readonly Func<string, string, string?>? _validate;
    private bool _ok;

    public PromptWindow() : this("", "", null, null, "OK", "", null) { }

    private PromptWindow(string title, string message, string? label1, string? label2, string okText,
        string initial1, Func<string, string, string?>? validate)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        OkText.Text = okText.ToUpperInvariant();
        _validate = validate;

        if (label1 is null) FirstField.IsVisible = false;
        else
        {
            Label1.Text = label1.ToUpperInvariant();
            Field1.Text = initial1;
        }

        if (label2 is not null)
        {
            Label2.Text = label2.ToUpperInvariant();
            SecondField.IsVisible = true;
        }

        PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && e.Source is not TextBox) BeginMoveDrag(e);
        };
        Opened += (_, _) => { if (FirstField.IsVisible) { Field1.Focus(); Field1.SelectAll(); } };
    }

    /// <summary>
    /// Shows the dialog. Returns (field1, field2) or null if cancelled. <paramref name="validate"/>
    /// returns an error message to keep the dialog open, or null to accept.
    /// </summary>
    public static async Task<(string First, string Second)?> Ask(Window? owner, string title, string message, string label1,
        string? label2 = null, string okText = "OK", string initial = "", Func<string, string, string?>? validate = null)
    {
        var dialog = new PromptWindow(title, message, label1, label2, okText, initial, validate);
        return await ShowAsync(dialog, owner)
            ? ((dialog.Field1.Text ?? "").Trim(), (dialog.Field2.Text ?? "").Trim())
            : null;
    }

    /// <summary>A yes/no question (used instead of a system message box, so it matches the theme).</summary>
    public static Task<bool> Confirm(Window? owner, string title, string message, string okText = "OK", bool showCancel = true)
    {
        var dialog = new PromptWindow(title, message, null, null, okText, "", null);
        dialog.CancelButton.IsVisible = showCancel;
        return ShowAsync(dialog, owner);
    }

    /// <summary>A simple message with an OK button.</summary>
    public static Task Tell(Window? owner, string title, string message) => Confirm(owner, title, message, "OK", showCancel: false);

    private static async Task<bool> ShowAsync(PromptWindow dialog, Window? owner)
    {
        owner ??= (Avalonia.Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?
            .Windows.FirstOrDefault(w => w is ShellWindow && w.IsVisible);
        if (owner is { IsVisible: true })
        {
            await dialog.ShowDialog(owner);
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            var done = new TaskCompletionSource();
            dialog.Closed += (_, _) => done.TrySetResult();
            dialog.Show();
            await done.Task;
        }
        return dialog._ok;
    }

    private void Ok_Click(object? sender, RoutedEventArgs e)
    {
        var error = _validate?.Invoke((Field1.Text ?? "").Trim(), (Field2.Text ?? "").Trim());
        if (error is not null)
        {
            ErrorText.Text = error;
            ErrorText.IsVisible = true;
            return;
        }
        _ok = true;
        Close();
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close();
}
