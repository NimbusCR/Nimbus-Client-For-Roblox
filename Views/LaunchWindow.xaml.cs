using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Text.RegularExpressions;
using Nimbus.Games;
using Nimbus.Services;

namespace Nimbus.Views;

public partial class LaunchWindow : Window
{
    private readonly AppSettings _settings;
    private readonly string? _launchLink;
    private readonly CancellationTokenSource _cts = new();
    private bool _finished;

    /// <summary>True once Roblox was started.</summary>
    public bool Succeeded { get; private set; }

    private readonly bool _repair;

    public LaunchWindow(AppSettings settings, string? launchLink, bool repair = false)
    {
        InitializeComponent();
        _settings = settings;
        _launchLink = launchLink;
        _repair = repair;

        MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
        Loaded += async (_, _) => await RunAsync();
    }

    private async Task RunAsync()
    {
        // Progress<T> marshals reports back onto the UI thread for us.
        var progress = new Progress<InstallProgress>(p =>
        {
            StatusText.Text = p.Status;
            LoadBar.IsIndeterminate = p.Fraction <= 0 || p.Fraction >= 1;
            LoadBar.Value = p.Fraction * 100;
        });

        try
        {
            // Run off the UI thread so the window stays responsive during downloads/extraction.
            if (_repair)
            {
                await Task.Run(() => new GameLauncher().RepairAsync(_settings, progress, _cts.Token));
                _finished = true;
                Succeeded = true;
                StatusText.Text = "Roblox is repaired and ready to go.";
                LoadBar.IsIndeterminate = false;
                LoadBar.Value = 100;
                CancelButton.Content = "Close";
                return;
            }

            await Task.Run(() => new GameLauncher().LaunchAsync(_settings, _launchLink, progress, _cts.Token));
            _finished = true;
            Succeeded = true;
            Nimbus.Overlay.OverlayManager.NotifyLaunched();

            // Games started from the website also go into "Recently played"; this also gives
            // the user a moment to see "Starting Roblox..." before the window closes.
            await Task.WhenAll(RecordWebsiteGameAsync(), Task.Delay(1200));
            Close();
        }
        catch (OperationCanceledException)
        {
            _finished = true;
            Close();
        }
        catch (Exception ex)
        {
            Paths.Log($"Launch failed: {ex}");
            _finished = true;
            StatusText.Text = (_repair ? "Repair failed: " : "Couldn't start Roblox: ") + ex.Message;
            LoadBar.IsIndeterminate = false;
            LoadBar.Value = 0;
            CancelButton.Content = "Close";
        }
    }

    /// <summary>Pulls the place id out of a roblox-player: link from the website and saves it as recent.</summary>
    private async Task RecordWebsiteGameAsync()
    {
        if (Owner is not null || _launchLink is null) return; // launches from inside Nimbus record themselves
        var match = Regex.Match(Uri.UnescapeDataString(_launchLink), @"placeId=(\d+)", RegexOptions.IgnoreCase);
        if (!match.Success || !long.TryParse(match.Groups[1].Value, out var placeId)) return;

        try
        {
            var universeId = await RobloxApi.GetUniverseIdAsync(placeId);
            if (universeId is null) return;
            var game = new GameInfo { UniverseId = universeId.Value, PlaceId = placeId };
            await RobloxApi.UpdateDetailsAsync(new[] { game });
            _settings.AddRecent(new SavedGame(game.UniverseId, game.PlaceId, game.Name));
            SettingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            Paths.Log($"Couldn't record recent game: {ex.Message}");
        }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        if (_finished) Close();
        else
        {
            CancelButton.IsEnabled = false;
            StatusText.Text = "Cancelling...";
            _cts.Cancel();
        }
    }
}
