using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Nimbus.Services;

namespace Nimbus.Views;

/// <summary>Small notification popup in the top-right corner (where macOS shows its own).</summary>
public partial class ToastWindow : Window
{
    private static readonly List<ToastWindow> OpenToasts = new();
    private readonly DispatcherTimer _life;
    private readonly Action? _action;
    private bool _closing;

    public ToastWindow() : this("", "", null, null, null, TimeSpan.FromSeconds(1)) { }

    private ToastWindow(string title, string message, string? imageUrl, string? actionLabel, Action? action, TimeSpan duration)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        MessageText.IsVisible = !string.IsNullOrEmpty(message);

        try
        {
            if (imageUrl is not null) AsyncImageLoader.ImageLoader.SetSource(Pic, imageUrl);
            else Pic.Source = new Bitmap(AssetLoader.Open(new Uri("avares://Nimbus/Assets/nimbus.png")));
        }
        catch { /* image is optional */ }

        _action = action;
        if (actionLabel is not null && action is not null)
        {
            ActionText.Text = actionLabel.ToUpperInvariant();
            ActionButton.IsVisible = true;
        }

        _life = new DispatcherTimer { Interval = duration };
        _life.Tick += (_, _) => FadeOut();
        PointerEntered += (_, _) => _life.Stop();
        PointerExited += (_, _) => { if (!_closing) _life.Start(); };

        Opened += (_, _) =>
        {
            Nimbus.Mac.MacWindow.MakeOverlay(this, clickThrough: false);
            RepositionAll();
            Opacity = 1;
            _life.Start();
        };
        SizeChanged += (_, _) => RepositionAll();
        Closed += (_, _) => { OpenToasts.Remove(this); RepositionAll(); };
    }

    /// <summary>Shows a toast. Safe to call from any thread.</summary>
    public static void Notify(string title, string message = "", string? imageUrl = null,
        string? actionLabel = null, Action? action = null, double seconds = 6)
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                // Keep at most 3 on screen.
                while (OpenToasts.Count >= 3) { var oldest = OpenToasts[0]; OpenToasts.RemoveAt(0); oldest.Close(); }
                var toast = new ToastWindow(title, message, imageUrl, actionLabel, action, TimeSpan.FromSeconds(seconds));
                OpenToasts.Add(toast);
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
        var first = OpenToasts.FirstOrDefault();
        var screen = first?.Screens.Primary;
        if (screen is null) return;

        var area = screen.WorkingArea;  // in pixels
        double scale = screen.Scaling;
        int top = area.Y + (int)(8 * scale);
        foreach (var t in OpenToasts.AsEnumerable().Reverse())
        {
            int width = (int)(t.Bounds.Width * scale);
            t.Position = new PixelPoint(area.Right - width - (int)(8 * scale), top);
            top += (int)(t.Bounds.Height * scale);
        }
    }

    private async void FadeOut()
    {
        if (_closing) return;
        _closing = true;
        _life.Stop();
        Opacity = 0;
        await Task.Delay(250);
        Close();
    }

    private void Action_Click(object? sender, RoutedEventArgs e)
    {
        _action?.Invoke();
        Close();
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();
}
