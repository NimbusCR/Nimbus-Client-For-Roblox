using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Nimbus.Services;

namespace Nimbus.Views;

/// <summary>Small notification popup in the bottom-right corner.</summary>
public partial class ToastWindow : Window
{
    private static readonly List<ToastWindow> Open = new();
    private readonly DispatcherTimer _life;
    private readonly Action? _action;

    private ToastWindow(string title, string message, string? imageUrl, string? actionLabel, Action? action, TimeSpan duration)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        MessageText.Visibility = string.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;

        try
        {
            ImageFill.ImageSource = new BitmapImage(new Uri(imageUrl ?? "pack://application:,,,/Assets/nimbus.png"));
        }
        catch { /* image is optional */ }

        _action = action;
        if (actionLabel is not null && action is not null)
        {
            ActionText.Text = actionLabel.ToUpperInvariant();
            ActionButton.Visibility = Visibility.Visible;
        }

        _life = new DispatcherTimer { Interval = duration };
        _life.Tick += (_, _) => FadeOut();
        MouseEnter += (_, _) => _life.Stop();
        MouseLeave += (_, _) => _life.Start();

        Loaded += (_, _) =>
        {
            RepositionAll();
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            _life.Start();
        };
        Closed += (_, _) => { Open.Remove(this); RepositionAll(); };
    }

    /// <summary>Shows a toast. Safe to call from any thread.</summary>
    public static void Notify(string title, string message = "", string? imageUrl = null,
        string? actionLabel = null, Action? action = null, double seconds = 6)
    {
        var app = Application.Current;
        if (app is null) return;
        app.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                // Keep at most 3 on screen.
                while (Open.Count >= 3) Open[0].Close();
                var toast = new ToastWindow(title, message, imageUrl, actionLabel, action, TimeSpan.FromSeconds(seconds));
                Open.Add(toast);
                toast.Show();
            }
            catch (Exception ex)
            {
                Paths.Log($"Toast failed: {ex.Message}");
            }
        });
    }

    private static void RepositionAll()
    {
        var area = SystemParameters.WorkArea;
        double bottom = area.Bottom - 8;
        foreach (var t in Open.AsEnumerable().Reverse())
        {
            t.Left = area.Right - t.ActualWidth - 8;
            t.Top = bottom - t.ActualHeight;
            bottom -= t.ActualHeight;
        }
    }

    private void FadeOut()
    {
        _life.Stop();
        var fade = new DoubleAnimation(Opacity, 0, TimeSpan.FromMilliseconds(250));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }

    private void Action_Click(object sender, RoutedEventArgs e)
    {
        _action?.Invoke();
        Close();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
