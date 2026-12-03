using System;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Windows;

namespace Nimbus.Services;

/// <summary>
/// Keeps exactly one Nimbus running. A second launch (desktop shortcut, a Play click on
/// roblox.com, Start with Windows...) hands its arguments to the running copy and exits.
/// </summary>
public static class SingleInstance
{
    private static readonly string Suffix = Environment.UserName;
    private static readonly string MutexName = $"Nimbus.SingleInstance.{Suffix}";
    private static readonly string PipeName = $"Nimbus.SingleInstance.{Suffix}";
    private static Mutex? _mutex;

    /// <param name="waitMs">How long to wait for a previous Nimbus to exit (used after self-update).</param>
    public static bool TryBecomePrimary(int waitMs = 0)
    {
        _mutex = new Mutex(initiallyOwned: false, MutexName);
        try
        {
            return _mutex.WaitOne(waitMs);
        }
        catch (AbandonedMutexException)
        {
            return true; // previous Nimbus crashed; we own it now
        }
    }

    /// <summary>Sends this launch's arguments to the running Nimbus. Returns false if it couldn't be reached.</summary>
    public static bool SendToPrimary(string[] args)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            pipe.Connect(3000);
            using var writer = new StreamWriter(pipe);
            writer.Write(string.Join("\n", args));
            writer.Flush();
            return true;
        }
        catch (Exception ex)
        {
            Paths.Log($"Couldn't reach running Nimbus: {ex.Message}");
            return false;
        }
    }

    /// <summary>Listens for later launches; the callback runs on the UI thread.</summary>
    public static void Listen(Action<string[]> onArgs)
    {
        var dispatcher = Application.Current.Dispatcher;
        new Thread(() =>
        {
            while (true)
            {
                try
                {
                    using var server = CreateServer();
                    server.WaitForConnection();
                    using var reader = new StreamReader(server);
                    var args = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
                    dispatcher.InvokeAsync(() => onArgs(args));
                }
                catch (Exception ex)
                {
                    Paths.Log($"Instance pipe error: {ex.Message}");
                    Thread.Sleep(500);
                }
            }
        }) { IsBackground = true, Name = "Nimbus single-instance" }.Start();
    }

    /// <summary>
    /// The pipe normally only accepts programs with the same rights. When Nimbus runs as admin
    /// (for the FPS counter), a Play click on roblox.com starts a normal Nimbus, which then
    /// couldn't hand the game over ("Access is denied"). So explicitly let this Windows user in,
    /// admin or not. Nobody else gets access.
    /// </summary>
    private static NamedPipeServerStream CreateServer()
    {
        var me = WindowsIdentity.GetCurrent().User;
        if (me is null) return new NamedPipeServerStream(PipeName, PipeDirection.In, 1);

        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(me, PipeAccessRights.ReadWrite | PipeAccessRights.CreateNewInstance, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                                               PipeOptions.None, 0, 0, security);
    }
}
