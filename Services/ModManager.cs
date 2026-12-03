using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nimbus.Services;

/// <summary>A replaceable file (or set of files) inside Roblox's content folder.</summary>
public sealed record ModSlot(
    string Id,
    string Name,
    string Description,
    string FileFilter,      // for the Open File dialog
    string Extension,       // what the stored copy is saved as
    string[] Targets);      // paths relative to the version folder

/// <summary>
/// Cosmetic file swaps (cursor, death sound...). Files are copied into Roblox's content folder
/// at launch; the originals are backed up and restored when a mod is removed.
/// </summary>
public static class ModManager
{
    private const string BackupFolder = ".nimbus-originals";

    public static readonly string ModsFolder = Path.Combine(Paths.Root, "Mods");

    public static readonly IReadOnlyList<ModSlot> Slots = new[]
    {
        new ModSlot("cursor", "Mouse cursor",
            "Your own arrow cursor. A 64x64 PNG with a transparent background works best.",
            "PNG image|*.png", ".png",
            new[] { @"content\textures\Cursors\KeyboardMouse\ArrowCursor.png",
                    @"content\textures\Cursors\KeyboardMouse\ArrowFarCursor.png" }),

        new ModSlot("shiftlock", "Shift-lock cursor",
            "The crosshair shown while shift-lock is on.",
            "PNG image|*.png", ".png",
            new[] { @"content\textures\MouseLockedCursor.png" }),

        new ModSlot("death_sound", "Death sound",
            "Replace the death sound, e.g. bring back the classic \"oof\". Must be an .ogg file.",
            "OGG audio|*.ogg", ".ogg",
            new[] { @"content\sounds\ouch.ogg" }),
    };

    public static string StoredPath(ModSlot slot) => Path.Combine(ModsFolder, slot.Id + slot.Extension);

    public static bool IsSet(ModSlot slot) => File.Exists(StoredPath(slot));

    public static void Set(ModSlot slot, string sourceFile)
    {
        Directory.CreateDirectory(ModsFolder);
        File.Copy(sourceFile, StoredPath(slot), overwrite: true);
    }

    public static void Clear(ModSlot slot)
    {
        if (File.Exists(StoredPath(slot))) File.Delete(StoredPath(slot));
    }

    /// <summary>Brings the version folder in line with the chosen mods.</summary>
    public static void Apply(string versionFolder)
    {
        foreach (var slot in Slots)
        {
            var mod = StoredPath(slot);
            foreach (var relative in slot.Targets)
            {
                var target = Path.Combine(versionFolder, relative);
                var backup = Path.Combine(versionFolder, BackupFolder, relative);

                try
                {
                    if (File.Exists(mod))
                    {
                        if (!File.Exists(backup) && File.Exists(target))
                        {
                            Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                            File.Copy(target, backup);
                        }
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Copy(mod, target, overwrite: true);
                    }
                    else if (File.Exists(backup))
                    {
                        File.Copy(backup, target, overwrite: true);
                        File.Delete(backup);
                    }
                }
                catch (Exception ex)
                {
                    Paths.Log($"Mod {slot.Id} -> {relative} failed: {ex.Message}");
                }
            }
        }
    }
}
