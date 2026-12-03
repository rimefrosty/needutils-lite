using System.Diagnostics;
using System.Text;

namespace RimeToolsNext.Core;

/// <summary>
/// Starts NEED with or without astegrfmodified.grf by swapping the game's DATA_EN.INI between two versions.
/// The normal version is put back when the game closes, so other ways of starting the game load vanilla data.
/// </summary>
internal static class GameLaunch
{
    const string IniName = "DATA_EN.INI";
    const string ExeName = "NEED_EN.exe";

    // The game's processes. The launcher can start the client itself, so either one counts as "running".
    static readonly string[] ProcessNames = { "NEEDClient", "NEED_EN" };

    // Counts launches, so a finished watcher knows when a newer launch has taken over the data file.
    static int launchCount;

    public const string ModdedIni =
        "[Data]\r\n" +
        "0=astegrfmodified.grf\r\n" +
        "1=need_english.grf\r\n" +
        "2=need_data.grf\r\n" +
        "3=data.grf\r\n";

    public const string NormalIni =
        "[Data]\r\n" +
        "0=need_english.grf\r\n" +
        "1=need_data.grf\r\n" +
        "2=data.grf\r\n";

    static readonly string GameDirPath = Path.Combine(AppPaths.Root, "game-folder.txt");
    static readonly string PendingPath = Path.Combine(AppPaths.Root, "launch-pending.txt");

    /// <summary>The NEEDRO folder, the one that contains NEED_EN.exe and DATA_EN.INI.</summary>
    public static string GameDir
    {
        get => File.Exists(GameDirPath) ? File.ReadAllText(GameDirPath).Trim() : "";
        set
        {
            Directory.CreateDirectory(AppPaths.Root);
            File.WriteAllText(GameDirPath, value.Trim());
        }
    }

    /// <summary>Starts the game. Returns an error message, or null when the game was started.</summary>
    public static string? Launch(string gameDir, bool modded)
    {
        if (string.IsNullOrWhiteSpace(gameDir)) return "Pick the NEEDRO folder first.";

        var exe = Path.Combine(gameDir, ExeName);
        var ini = Path.Combine(gameDir, IniName);
        if (!File.Exists(exe)) return $"Could not find {ExeName} in that folder.";
        if (!File.Exists(ini)) return $"Could not find {IniName} in that folder.";


        // Keep the very first DATA_EN.INI, so it can always be recovered by hand.
        Directory.CreateDirectory(AppPaths.Root);
        var original = Path.Combine(AppPaths.Root, IniName + ".original");
        if (!File.Exists(original)) File.Copy(ini, original);

        var generation = Interlocked.Increment(ref launchCount);
        File.WriteAllText(ini, modded ? ModdedIni : NormalIni, Encoding.ASCII);
        File.WriteAllText(PendingPath, gameDir);

        try
        {
            Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = gameDir, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Restore(gameDir);
            AppLog.Error("Could not start NEED", ex);
            return "Could not start NEED: " + ex.Message;
        }

        AppLog.Info(modded ? "Launched NEED with astegrfmodified.grf" : "Launched NEED with the normal data");
        _ = Task.Run(() => WatchUntilClosed(gameDir, generation));
        return null;
    }

    /// <summary>
    /// Call at startup. If Need Utils closed while the modded data was still in place, put the normal data back.
    /// </summary>
    public static void RecoverIfNeeded()
    {
        if (!File.Exists(PendingPath) || IsRunning()) return;
        var gameDir = File.ReadAllText(PendingPath).Trim();
        if (Directory.Exists(gameDir)) Restore(gameDir);
        File.Delete(PendingPath);
    }

    static bool IsRunning()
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

    static async Task WatchUntilClosed(string gameDir, int generation)
    {
        var started = DateTime.UtcNow;
        var seen = false;
        DateTime? quietSince = null;

        while (true)
        {
            if (IsRunning())
            {
                seen = true;
                quietSince = null;
            }
            else if (seen)
            {
                // The launcher can exit before the client appears, so wait for a short quiet period before restoring.
                quietSince ??= DateTime.UtcNow;
                if (DateTime.UtcNow - quietSince.Value >= TimeSpan.FromSeconds(20)) break;
            }
            else if (DateTime.UtcNow - started > TimeSpan.FromMinutes(2))
            {
                break; // the game never appeared
            }

            await Task.Delay(2000);
        }

        // A newer launch has written its own data file, so leave it alone.
        if (generation != Volatile.Read(ref launchCount)) return;
        Restore(gameDir);
    }

    /// <summary>The DATA_EN.INI saved on the first launch. Restore only reads it; Launch creates it once and never replaces it.</summary>
    static string OriginalPath => Path.Combine(AppPaths.Root, IniName + ".original");

    // A normal data list is a few short lines. Anything bigger is not what was saved.
    const long MaxOriginalBytes = 16 * 1024;

    static void Restore(string gameDir)
    {
        var target = Path.Combine(gameDir, IniName);
        var temp = target + ".tmp";
        try
        {
            var (data, fromOriginal) = NormalIniData();
            File.WriteAllBytes(temp, data);
            File.Move(temp, target, true);
            AppLog.Info(fromOriginal
                ? "Restored DATA_EN.INI from the saved original"
                : "Restored DATA_EN.INI with the built-in normal list");
            if (File.Exists(PendingPath)) File.Delete(PendingPath);
        }
        catch (Exception ex)
        {
            TryDelete(temp);
            AppLog.Error("Could not restore the normal DATA_EN.INI. Copy DATA_EN.INI.original back by hand.", ex);
        }
    }

    /// <summary>
    /// The bytes to put back. The saved original is used only when CheckOriginal accepts it. In every other case
    /// (missing, unreadable, too large, unexpected contents) the built-in NormalIni is used. Never throws.
    /// </summary>
    static (byte[] Data, bool FromOriginal) NormalIniData()
    {
        var builtIn = Encoding.ASCII.GetBytes(NormalIni);
        try
        {
            var path = OriginalPath;
            if (!File.Exists(path))
            {
                AppLog.Info("No DATA_EN.INI.original was saved; using the built-in normal list.");
                return (builtIn, false);
            }
            if (new FileInfo(path).Length > MaxOriginalBytes)
            {
                AppLog.Error("DATA_EN.INI.original is too large to be a data list; using the built-in normal list.");
                return (builtIn, false);
            }

            var bytes = File.ReadAllBytes(path);
            var problem = CheckOriginal(bytes);
            if (problem != null)
            {
                AppLog.Error($"DATA_EN.INI.original is not a usable normal list ({problem}); using the built-in normal list.");
                return (builtIn, false);
            }
            return (bytes, true);
        }
        catch (Exception ex)
        {
            AppLog.Error("Could not read DATA_EN.INI.original; using the built-in normal list.", ex);
            return (builtIn, false);
        }
    }

    /// <summary>Returns why the bytes are not a normal data list, or null when they are one.</summary>
    static string? CheckOriginal(byte[] bytes)
    {
        if (bytes.Length == 0) return "empty file";

        // Skip a UTF-8 byte-order mark if there is one.
        var start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        var text = Encoding.Latin1.GetString(bytes, start, bytes.Length - start);

        // Blank lines and comment lines (';' or '#') are harmless and ignored.
        var lines = text.Replace("\r\n", "\n").Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && l[0] != ';' && l[0] != '#')
            .ToList();

        if (lines.Count == 0 || !string.Equals(lines[0], "[Data]", StringComparison.OrdinalIgnoreCase))
            return "no [Data] section";

        var entries = 0;
        for (var i = 1; i < lines.Count; i++)
        {
            var eq = lines[i].IndexOf('=');
            if (eq <= 0 || !int.TryParse(lines[i][..eq], out _)) return "unexpected line";

            var name = lines[i][(eq + 1)..].Trim();
            if (name.Length == 0 || !name.EndsWith(".grf", StringComparison.OrdinalIgnoreCase) || name.Any(char.IsControl))
                return "unexpected grf name";
            if (string.Equals(name, "astegrfmodified.grf", StringComparison.OrdinalIgnoreCase))
                return "it already lists astegrfmodified.grf";
            entries++;
        }

        return entries > 0 ? null : "no entries";
    }

    static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // Best effort: a leftover .tmp file is harmless.
        }
    }
}
