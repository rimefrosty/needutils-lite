using System.Text.Json;
using System.Text.Json.Serialization;

namespace RimeToolsNext.Core;

internal enum InputMode
{
    /// <summary>Posts window messages straight to the game window. Works while the game is in the background.</summary>
    PostMessage,
    /// <summary>Injects real keyboard/mouse input. Needed by clients that ignore posted messages; game must be focused.</summary>
    SendInput,
}

internal enum RuleMode
{
    /// <summary>Press the key whenever the status is NOT active (buffs).</summary>
    KeepActive,
    /// <summary>Press the key whenever the status IS active (cure items, stand up from sit, ...).</summary>
    CureWhenPresent,
}

internal enum ModifierKey
{
    None,
    Shift,
    Control,
    Alt,
}

internal sealed record StatusEntry(string Name, uint Id)
{
    public override string ToString() => $"{Name} ({Id})";
}

internal static class StatusCatalog
{
    public const string Custom = "Custom";

    public static readonly StatusEntry[] Entries =
    {
        new("Endure", 1), new("Concentration", 3), new("Quagmire", 8), new("Angelus", 9),
        new("Decrease AGI", 13), new("Magnificat", 20), new("Gloria", 21), new("Overthrust", 25),
        new("Hallucination", 34), new("Spear Quicken", 68), new("True Sight", 115), new("Wind Walk", 116),
        new("Bleeding", 124), new("Freezing", 351), new("Deep Sleep", 435), new("Sit", 622),
        new("Stun", 877), new("Poison", 883), new("Curse", 884), new("Silence", 885),
        new("Confusion", 886), new("Blind", 887),
    };

    public static readonly string[] Names = new[] { Custom }.Concat(Entries.Select(e => e.Name)).ToArray();

    public static string NameOf(uint id) => Entries.FirstOrDefault(e => e.Id == id)?.Name ?? Custom;

    public static bool TryGet(string name, out uint id)
    {
        var entry = Entries.FirstOrDefault(e => e.Name == name);
        id = entry?.Id ?? 0;
        return entry != null;
    }
}

internal sealed class BuffRule
{
    public uint StatusId { get; set; }
    public RuleMode Mode { get; set; } = RuleMode.KeepActive;
    public Keys Key { get; set; } = Keys.None;

    /// <summary>Grid-friendly alias: picking a preset fills in the id.</summary>
    [JsonIgnore]
    public string Preset
    {
        get => StatusCatalog.NameOf(StatusId);
        set { if (StatusCatalog.TryGet(value, out var id)) StatusId = id; }
    }
}

internal sealed class SpamEntry
{
    public Keys Key { get; set; } = Keys.None;
    public bool Click { get; set; } = true;

    /// <summary>Unticked keys stay in the list but are not repeated, so they can be paused without deleting them.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Held around every repeat, so Shift/1 style shortcuts can be spammed.</summary>
    public ModifierKey Modifier { get; set; } = ModifierKey.None;

    /// <summary>Repeat interval for this key; 0 uses the delay set on the page.</summary>
    public int DelayMs { get; set; }
}

internal sealed class BuffSettings
{
    public bool Enabled { get; set; }
    public int RetryMs { get; set; } = 800;
    public List<BuffRule> Rules { get; set; } = new();
}

internal sealed class SpamSettings
{
    public bool Enabled { get; set; }
    public int DelayMs { get; set; } = 20;
    public List<SpamEntry> Entries { get; set; } = new();
}

internal enum AtkDefMode
{
    None,
    Atk,
    Def,
}

/// <summary>One key in an ATK or DEF sequence (an equipment swap or a macro).</summary>
internal sealed class ModeKey
{
    public Keys Key { get; set; } = Keys.None;
}

internal sealed class AtkDefSettings
{
    public bool Enabled { get; set; }
    public Keys AtkHotkey { get; set; } = Keys.None;
    public Keys DefHotkey { get; set; } = Keys.None;
    /// <summary>Optional single key that flips between the two modes.</summary>
    public Keys ToggleHotkey { get; set; } = Keys.None;
    /// <summary>Pause between the keys of a sequence.</summary>
    public int DelayMs { get; set; } = 50;
    public List<ModeKey> AtkKeys { get; set; } = new();
    public List<ModeKey> DefKeys { get; set; } = new();
}

internal sealed class Profile
{
    public string Name { get; set; } = "Default";
    public InputMode Input { get; set; } = InputMode.PostMessage;
    public Keys ToggleKey { get; set; } = Keys.End;
    public bool PauseWhileAlt { get; set; } = true;
    public BuffSettings Buffs { get; set; } = new();
    public SpamSettings Spam { get; set; } = new();
    public AtkDefSettings AtkDef { get; set; } = new();

    /// <summary>Warn when HP drops to <see cref="LowHpPercent"/> or below.</summary>
    public bool LowHpAlert { get; set; } = true;
    public int LowHpPercent { get; set; } = 30;
    public bool DeathAlert { get; set; } = true;
}

internal sealed class ProfileStore
{
    public IReadOnlyList<string> List()
    {
        AppPaths.Ensure();
        return Directory.GetFiles(AppPaths.Profiles, "*.json")
            .Select(Path.GetFileNameWithoutExtension)
            .Where(n => !string.IsNullOrEmpty(n))
            .Select(n => n!)
            .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static string Sanitize(string name)
    {
        foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        name = name.Trim();
        return name.Length == 0 ? "Default" : name;
    }

    static string PathFor(string name) => Path.Combine(AppPaths.Profiles, Sanitize(name) + ".json");

    public string LastUsed()
    {
        try
        {
            if (File.Exists(AppPaths.LastProfileFile))
            {
                var name = File.ReadAllText(AppPaths.LastProfileFile).Trim();
                if (name.Length > 0) return name;
            }
        }
        catch { /* fall through */ }
        return "Default";
    }

    public Profile Load(string name)
    {
        AppPaths.Ensure();
        var path = PathFor(name);
        try
        {
            if (File.Exists(path))
            {
                var profile = JsonSerializer.Deserialize<Profile>(File.ReadAllText(path), JsonOpts.Options);
                if (profile != null)
                {
                    profile.Name = Sanitize(name);
                    return profile;
                }
            }
        }
        catch (Exception ex)
        {
            AppLog.Error($"Profile '{name}' is unreadable; keeping a backup and starting fresh", ex);
            try { File.Move(path, path + ".bad", true); } catch { /* ignore */ }
        }

        var created = new Profile { Name = Sanitize(name) };
        Save(created);
        return created;
    }

    public void Save(Profile profile)
    {
        profile.Name = Sanitize(profile.Name);
        AppPaths.WriteAtomic(PathFor(profile.Name), JsonSerializer.Serialize(profile, JsonOpts.Options));
        try { File.WriteAllText(AppPaths.LastProfileFile, profile.Name); } catch { /* ignore */ }
    }

    public void Delete(string name)
    {
        try { File.Delete(PathFor(name)); } catch (Exception ex) { AppLog.Error("Could not delete profile", ex); }
    }
}
