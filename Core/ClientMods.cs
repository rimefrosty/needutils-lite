#if LITE
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;

namespace RimeToolsNext.Core;

internal enum ModState { NotBundled, NotInstalled, Installed, Outdated, Incomplete }

/// <summary>One add-on the Client mods page can install: its files plus the text that explains it.</summary>
internal sealed class ClientMod
{
    public required string Title { get; init; }
    public required string Summary { get; init; }
    public required string[] WhatItDoes { get; init; }
    public required string[] HowToUse { get; init; }

    /// <summary>The .asi files copied into the game folder (replaced when a newer version is bundled).</summary>
    public required string[] AsiFiles { get; init; }

    /// <summary>The settings file. Written only when it is missing, so a player's own settings are never overwritten.</summary>
    public required string ConfigFile { get; init; }
}

internal sealed record AddonLogCleanupResult(int DeletedCount, IReadOnlyList<string> FailedFiles, string? ErrorMessage);

/// <summary>
/// Installs the NEED RO client add-ons (.asi files that the game's ddraw loader picks up) into the game folder.
/// The files are bundled inside Need Utils Lite (embedded resources named NeedMods.*), so nothing is downloaded.
/// </summary>
internal static class ClientMods
{
    /// <summary>Size of the NEEDClient.exe these add-ons were built and tested against.</summary>
    const long SupportedClientSize = 15075840;

    const string ResourcePrefix = "NeedMods.";

    static readonly string[] ProcessNames = { "NEEDClient", "NEED_EN" };
    static readonly string[] AddonLogNames =
    {
        "NeedHud.log",
        "NeedHud.log.old",
        "NeedMapOverlay.log",
        "NeedMapOverlay.log.old",
        "NeedCmd.log",
    };

    public static readonly ClientMod[] All =
    {
        new()
        {
            Title = "Need HUD",
            Summary = "On-screen extras drawn inside the game window.",
            AsiFiles = new[] { "NeedHud.asi" },
            ConfigFile = "NeedHud.ini",
            WhatItDoes = new[]
            {
                "FPS and ping counter in the top-right corner.",
                "A bar under your character that shows your global skill delay (the wait after a cast).",
                "Countdown bars on your buff and debuff icons.",
                "Text fixes: improves how some client text is drawn.",
            },
            HowToUse = new[]
            {
                "Press Install, then start the game. It works on its own.",
                "To change it, press Edit settings and edit NeedHud.ini. For example fps=0 or ping=0 hides a counter, x and y move the counters, and center_dx / center_dy move the skill delay bar.",
                "Restart the game after changing the settings file.",
                "Remove deletes the add-on but keeps your settings file.",
            },
        },
        new()
        {
            Title = "Cast range overlay and chat commands",
            Summary = "Draws a circle on the ground around your character that shows your cast range, and lets you change it from the chat box.",
            AsiFiles = new[] { "NeedMapOverlay.asi", "NeedCmd.asi" },
            ConfigFile = "NeedMapOverlay.ini",
            WhatItDoes = new[]
            {
                "Shows a circle outline (or highlighted ground cells) at the range you choose.",
                "Changes apply straight away, no restart needed.",
                "Adds a few chat commands (below). Other chat and the game's own commands such as /sit work as usual.",
            },
            HowToUse = new[]
            {
                "Press Install, then start the game and enter a map.",
                "Type these in the chat box:",
                "     /range 12              set the radius in cells (1 to 32)",
                "     /overlay on            show the circle",
                "     /overlay off           hide the circle",
                "     /overlay alpha 150     opacity (0 to 255)",
                "     /overlay thick 6       line thickness (1 to 12)",
                "     /overlay color FF4D4D  circle color (RRGGBB)",
                "     /overlay mode circle   or  /overlay mode cells",
                "Short forms: /ol = /overlay, /rg = /range, and a / t / c / m = alpha / thick / color / mode. Example: /ol on, /ol a 150, /ol c FF4D4D.",
                "Hotkeys: Page Up or Numpad + raises the range by 1, Page Down or Numpad - lowers it by 1.",
                "Everything is saved in NeedMapOverlay.ini (Edit settings). Keep enabled=1 in that file; use /overlay off to hide the circle.",
            },
        },
    };

    // ---------------------------------------------------------------- checks

    /// <summary>Returns a problem with the game folder, or null when it looks right.</summary>
    public static string? CheckGameDir(string dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return "Set your NEEDRO folder in Settings first.";
        if (!Directory.Exists(dir)) return "The NEEDRO folder you set no longer exists. Pick it again in Settings.";
        if (!File.Exists(Path.Combine(dir, "NEEDClient.exe")) && !File.Exists(Path.Combine(dir, "NEED_EN.exe")))
            return "That folder does not look like the NEEDRO folder (NEEDClient.exe was not found).";
        return null;
    }

    /// <summary>True when NEEDClient.exe is the build these add-ons were made for, false when it is a different build, null when it can't be found.</summary>
    public static bool? ClientMatches(string dir)
    {
        try
        {
            var exe = Path.Combine(dir, "NEEDClient.exe");
            return File.Exists(exe) ? new FileInfo(exe).Length == SupportedClientSize : null;
        }
        catch { return null; }
    }

    public static bool GameRunning()
    {
        var running = false;
        foreach (var name in ProcessNames)
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                running = true;
                p.Dispose();   // each Process holds a native handle until disposed
            }
        }
        return running;
    }

    /// <summary>Returns existing log filenames created by the bundled add-ons in the game folder.</summary>
    public static string[] ExistingAddonLogs(string dir)
    {
        if (CheckGameDir(dir) != null) return Array.Empty<string>();
        return AddonLogNames.Where(name => File.Exists(Path.Combine(dir, name))).ToArray();
    }

    /// <summary>Deletes known add-on logs. Settings files and unrelated logs are left alone.</summary>
    public static AddonLogCleanupResult DeleteAddonLogs(string dir)
    {
        var problem = CheckGameDir(dir);
        if (problem != null) return new(0, Array.Empty<string>(), problem);
        if (GameRunning()) return new(0, Array.Empty<string>(), "Close NEED before deleting add-on logs.");

        var deleted = 0;
        var failed = new List<string>();
        foreach (var name in AddonLogNames)
        {
            var path = Path.Combine(dir, name);
            if (!File.Exists(path)) continue;

            try
            {
                File.Delete(path);
                if (File.Exists(path)) failed.Add(name);
                else deleted++;
            }
            catch (Exception ex)
            {
                failed.Add($"{name}: {ex.Message}");
                AppLog.Error($"Could not delete add-on log {path}", ex);
            }
        }

        if (deleted > 0) AppLog.Info($"Deleted {deleted} add-on log file(s) from {dir}");
        return new(deleted, failed, null);
    }

    // ---------------------------------------------------------------- bundled files

    /// <summary>Length and SHA-256 of each bundled file, computed once. Length is -1 when the file is not bundled.</summary>
    static readonly ConcurrentDictionary<string, (long Length, byte[] Hash)> bundledInfo = new();

    static (long Length, byte[] Hash) BundledInfo(string name) => bundledInfo.GetOrAdd(name, n =>
    {
        var data = Bundled(n);
        return data == null ? (-1L, Array.Empty<byte>()) : ((long)data.Length, SHA256.HashData(data));
    });

    /// <summary>True when the file on disk matches the bundled copy. Size is compared first, so a different file costs no hash.</summary>
    static bool SameAsBundled(string name, string path)
    {
        try
        {
            var info = BundledInfo(name);
            return new FileInfo(path).Length == info.Length
                   && SHA256.HashData(File.ReadAllBytes(path)).AsSpan().SequenceEqual(info.Hash);
        }
        catch { return false; }
    }

    static byte[]? Bundled(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + name);
        if (stream == null) return null;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    static bool Same(byte[] data, string path)
    {
        try
        {
            return new FileInfo(path).Length == data.Length &&
                   SHA256.HashData(File.ReadAllBytes(path)).AsSpan().SequenceEqual(SHA256.HashData(data));
        }
        catch { return false; }
    }

    // ---------------------------------------------------------------- state

    public static ModState GetState(string dir, ClientMod mod)
    {
        var present = 0;
        var outdated = false;
        foreach (var name in mod.AsiFiles)
        {
            if (BundledInfo(name).Length < 0) return ModState.NotBundled;

            var path = Path.Combine(dir, name);
            if (!File.Exists(path)) continue;
            present++;
            if (!SameAsBundled(name, path)) outdated = true;
        }

        if (present == 0) return ModState.NotInstalled;
        if (present < mod.AsiFiles.Length) return ModState.Incomplete;
        return outdated ? ModState.Outdated : ModState.Installed;
    }

    // ---------------------------------------------------------------- install / remove

    /// <summary>Copies the add-on into the game folder. Returns an error message, or null on success.</summary>
    public static string? Install(string dir, ClientMod mod)
    {
        var problem = CheckGameDir(dir);
        if (problem != null) return problem;
        var loaderPath = Path.Combine(dir, "ddraw.dll");
        var loader = File.Exists(loaderPath) ? null : Bundled("ddraw.dll");
        if (!File.Exists(loaderPath) && loader == null)
            return "ddraw.dll (the ASI loader) is missing from the game folder and is not included in this build of Need Utils Lite.";
        if (GameRunning()) return "Close NEED first. The game locks its add-ons while it runs.";

        var files = new List<(string Name, byte[] Data)>();
        foreach (var name in mod.AsiFiles)
        {
            var data = Bundled(name);
            if (data == null) return $"{name} is not included in this build of Need Utils Lite.";
            files.Add((name, data));
        }

        // Stage first: every new file is written beside its target as a .tmp. Nothing in the game folder is replaced yet.
        var staged = new List<string>();
        var swaps = new List<(string Target, string Temp)>();
        var replaced = new List<(string Target, byte[]? Previous)>();
        string? loaderTemp = null;
        string? createdLoader = null;
        string? createdConfig = null;
        try
        {
            foreach (var (name, data) in files)
            {
                var target = Path.Combine(dir, name);
                if (File.Exists(target) && Same(data, target)) continue;   // already identical: nothing to do

                var temp = target + ".tmp";
                File.WriteAllBytes(temp, data);
                staged.Add(temp);
                swaps.Add((target, temp));
            }

            // The ASI loader is only written when the game folder doesn't have one; an existing ddraw.dll is never replaced.
            if (loader != null)
            {
                loaderTemp = loaderPath + ".tmp";
                File.WriteAllBytes(loaderTemp, loader);
                staged.Add(loaderTemp);
            }

            var config = Path.Combine(dir, mod.ConfigFile);
            var defaults = File.Exists(config) ? null : Bundled(mod.ConfigFile);

            // Commit: swap each file. Its old bytes are kept so a later failure can put it back.
            foreach (var (target, temp) in swaps)
            {
                var previous = File.Exists(target) ? File.ReadAllBytes(target) : null;

                // Keep the previous version of a changed add-on, so it can be put back by hand.
                if (previous != null) File.Copy(target, target + ".bak", true);

                File.Move(temp, target, true);
                staged.Remove(temp);
                replaced.Add((target, previous));
            }

            if (loaderTemp != null)
            {
                if (File.Exists(loaderPath))
                {
                    TryDelete(loaderTemp);
                }
                else
                {
                    File.Move(loaderTemp, loaderPath);
                    createdLoader = loaderPath;
                }
                staged.Remove(loaderTemp);
            }

            if (defaults != null)
            {
                createdConfig = config;
                File.WriteAllBytes(config, defaults);
            }
        }
        catch (Exception ex)
        {
            Rollback(staged, replaced, createdLoader, createdConfig);
            AppLog.Error($"Could not install {mod.Title}", ex);
            return "Could not install: " + ex.Message;
        }

        AppLog.Info($"Installed {mod.Title} into {dir}");
        return null;
    }

    /// <summary>Puts the game folder back as it was before a failed install. Replaced files get their old bytes back; new files are removed.</summary>
    static void Rollback(List<string> staged, List<(string Target, byte[]? Previous)> replaced, string? loader, string? config)
    {
        foreach (var temp in staged) TryDelete(temp);

        for (var i = replaced.Count - 1; i >= 0; i--)
        {
            var (target, previous) = replaced[i];
            try
            {
                if (previous != null)
                {
                    var temp = target + ".tmp";
                    File.WriteAllBytes(temp, previous);
                    File.Move(temp, target, true);
                }
                else
                {
                    TryDelete(target);   // the file did not exist before this install
                }
            }
            catch (Exception ex)
            {
                AppLog.Error($"Could not roll back {target}", ex);
            }
        }

        if (loader != null) TryDelete(loader);
        if (config != null) TryDelete(config);
    }

    static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex)
        {
            AppLog.Error($"Could not delete {path}", ex);
        }
    }

    /// <summary>Deletes the add-on's .asi files. The settings file stays. Returns an error message, or null on success.</summary>
    public static string? Remove(string dir, ClientMod mod)
    {
        var problem = CheckGameDir(dir);
        if (problem != null) return problem;
        if (GameRunning()) return "Close NEED first. The game locks its add-ons while it runs.";

        try
        {
            foreach (var name in mod.AsiFiles)
            {
                var path = Path.Combine(dir, name);
                if (File.Exists(path)) File.Delete(path);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error($"Could not remove {mod.Title}", ex);
            return "Could not remove: " + ex.Message;
        }

        AppLog.Info($"Removed {mod.Title} from {dir}");
        return null;
    }

    /// <summary>Opens the add-on's settings file in the default editor. Returns an error message, or null on success.</summary>
    public static string? OpenConfig(string dir, ClientMod mod)
    {
        var path = Path.Combine(dir, mod.ConfigFile);
        if (!File.Exists(path)) return $"{mod.ConfigFile} does not exist yet. Install the add-on first.";
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            return null;
        }
        catch (Exception ex)
        {
            return "Could not open the settings file: " + ex.Message;
        }
    }
}
#endif
