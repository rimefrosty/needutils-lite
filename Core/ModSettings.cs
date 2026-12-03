#if LITE
namespace RimeToolsNext.Core;

internal enum SettingKind { Toggle, Number, Color, Choice, Text }

/// <summary>One option in an add-on's settings file, as the settings window shows it.</summary>
internal sealed class ModSetting
{
    public required string Section { get; init; }
    public required string Key { get; init; }
    public required string Label { get; init; }
    public required SettingKind Kind { get; init; }

    /// <summary>What the add-on uses when the key is missing from the file.</summary>
    public required string Default { get; init; }

    public string? Hint { get; init; }
    public decimal Min { get; init; }
    public decimal Max { get; init; }
    public int Decimals { get; init; }
    public int MaxLength { get; init; }
    public (string Value, string Text)[]? Choices { get; init; }
}

internal sealed record ModSettingsGroup(string Title, string? Description, ModSetting[] Settings);

/// <param name="Note">Shown at the top of the settings window (when the add-on picks changes up).</param>
/// <param name="AppliedMessage">Added to the "saved" message.</param>
internal sealed record ModSettingsSchema(string Note, string AppliedMessage, ModSettingsGroup[] Groups);

/// <summary>
/// Which options the settings window offers for each add-on. Only keys that were checked in the add-on's source
/// (NeedHud) or documented in its settings file (NeedMapOverlay) are listed; every other line in the file is left alone.
/// </summary>
internal static class ModSettings
{
    public static ModSettingsSchema? For(ClientMod mod) => mod.ConfigFile.ToLowerInvariant() switch
    {
        "needhud.ini" => NeedHud,
        "needmapoverlay.ini" => MapOverlay,
        _ => null,
    };

    const string H = "NeedHud";
    const string S = "SkillCooldown";
    const string M = "MapOverlay";

    // Defaults for NeedHud are the ones in NeedHud.cpp / iconbars.inc / skillcd.inc, i.e. what applies when a key is missing.
    static readonly ModSettingsSchema NeedHud = new(
        "Need HUD reads its settings when the game starts, so restart the game after saving.",
        "Restart the game to apply them.",
        new[]
        {
            new ModSettingsGroup("On-screen counters", "The FPS and ping text in the corner of the game window.", new[]
            {
                Toggle(H, "fps", "FPS counter", true),
                Toggle(H, "ping", "Ping counter", true),
                Num(H, "x", "Horizontal position", "8", -4000, 4000, "Negative = from the right edge"),
                Num(H, "y", "Vertical position", "8", -4000, 4000, "Negative = from the bottom edge"),
                Num(H, "scale", "Text size", "1.5", 1, 6, "1 to 6", decimals: 1),
                Col(H, "color", "Text color", "FFFFFF"),
            }),
            new ModSettingsGroup("Buff icon bars", "Countdown bars drawn on your buff and debuff icons.", new[]
            {
                Toggle(H, "icon_bars", "Countdown bars", true),
                Num(H, "icon_bar_height", "Bar height", "4", 1, 12),
                Num(H, "icon_bar_alpha", "Opacity", "235", 0, 255, "0 to 255"),
                Toggle(H, "icon_bar_pulse", "Blink when running out", true),
                Num(H, "icon_bar_warn_sec", "Blink in last seconds", "5", 0, 60),
                Col(H, "icon_bar_buff", "Buff color", "38BDF8"),
                Col(H, "icon_bar_warn", "Warning color", "FBBF24", "Blends in as a buff drains"),
                Col(H, "icon_bar_low", "Almost gone color", "F43F5E"),
                Col(H, "icon_bar_debuff", "Debuff color", "A78BFA"),
            }),
            new ModSettingsGroup("Icon bar placement", "Only change these if the bars do not line up with your buff icons.", new[]
            {
                Num(H, "icon_size", "Icon size", "32", 16, 64, "Pixels"),
                Num(H, "icon_bar_inset", "Side inset", "3", 0, 14),
                Num(H, "icon_bar_margin", "Bottom margin", "3", 0, 14),
                Num(H, "icon_dx", "Shift left / right", "0", -200, 200, "Pixels"),
                Num(H, "icon_dy", "Shift up / down", "0", -200, 200, "Pixels"),
            }),
            new ModSettingsGroup("Skill delay bar", "The bar that shows your wait after casting a skill.", new[]
            {
                Toggle(S, "enabled", "Show the bar", true),
                Toggle(S, "anchor", "Centered on character", true, "Off = use the corner position below"),
                Num(S, "center_dx", "Shift left / right", "0", -1000, 1000, "Pixels"),
                Num(S, "center_dy", "Shift up / down", "30", -1000, 1000, "Pixels"),
                Toggle(S, "show_countdown", "Show seconds", true),
                Toggle(S, "show_global_label", "Show label", false),
                Txt(S, "global_label", "Label text", "GLOBAL DELAY", 23, "Letters A-Z and digits only"),
                Num(S, "scale", "Size", "0", 0, 6, "0 = same as the counter text", decimals: 1),
                Num(S, "x", "Corner position X", "-8", -4000, 4000, "Only when not centered"),
                Num(S, "y", "Corner position Y", "120", -4000, 4000, "Only when not centered"),
            }),
            new ModSettingsGroup("Buff timer list", "A text list of your buffs. Off in the default settings.", new[]
            {
                Toggle(H, "timers", "Show the list", true),
                Num(H, "max_timers", "Most entries", "10", 1, 30),
                Toggle(H, "show_permanent", "Include permanent buffs", false),
                Toggle(H, "abbr", "Short names", true),
                Col(H, "bar_fill", "Bar color", "3FBF5F"),
                Col(H, "bar_dim", "Bar background", "303030"),
            }),
            new ModSettingsGroup("Ping", "How the ping counter measures the connection.", new[]
            {
                Pick(H, "ping_mode", "Method", "auto",
                    ("auto", "Automatic (ICMP, then TCP)"), ("icmp", "ICMP only"), ("tcp", "TCP only")),
                Txt(H, "host", "Server address", "", 63, "Empty = detect automatically"),
                Num(H, "port", "Port", "0", 0, 65535, "Leave at 0 unless you know it"),
            }),
        });

    // Defaults for NeedMapOverlay are the ones in the shipped NeedMapOverlay.ini (its source is not in this project).
    static readonly ModSettingsSchema MapOverlay = new(
        "Changes show up in the game within about a second, no restart needed. Chat commands and the Page Up / Page Down hotkeys write to the same file.",
        "They show up in the game within a second or so.",
        new[]
        {
            new ModSettingsGroup("Cast range circle", "The circle on the ground around your character.", new[]
            {
                Toggle(M, "castrange", "Show the circle", true, "Same as /overlay on and off"),
                Num(M, "range", "Range", "10", 1, 32, "Cells. Same as /range"),
                Pick(M, "mode", "Style", "0", ("1", "Smooth circle outline"), ("0", "Highlighted ground cells")),
                Num(M, "thickness", "Line thickness", "2", 1, 12, "Pixels"),
                Num(M, "alpha", "Opacity", "110", 0, 255, "0 to 255"),
                Col(M, "castrange_color", "Circle color", "38BDF8"),
            }),
        });

    static ModSetting Toggle(string section, string key, string label, bool on, string? hint = null) => new()
    {
        Section = section, Key = key, Label = label, Kind = SettingKind.Toggle, Default = on ? "1" : "0", Hint = hint,
    };

    static ModSetting Num(string section, string key, string label, string def, decimal min, decimal max,
        string? hint = null, int decimals = 0) => new()
    {
        Section = section, Key = key, Label = label, Kind = SettingKind.Number, Default = def,
        Min = min, Max = max, Decimals = decimals, Hint = hint,
    };

    static ModSetting Col(string section, string key, string label, string def, string? hint = null) => new()
    {
        Section = section, Key = key, Label = label, Kind = SettingKind.Color, Default = def, Hint = hint,
    };

    static ModSetting Txt(string section, string key, string label, string def, int maxLength, string? hint = null) => new()
    {
        Section = section, Key = key, Label = label, Kind = SettingKind.Text, Default = def, MaxLength = maxLength, Hint = hint,
    };

    static ModSetting Pick(string section, string key, string label, string def, params (string Value, string Text)[] choices) => new()
    {
        Section = section, Key = key, Label = label, Kind = SettingKind.Choice, Default = def, Choices = choices,
    };
}
#endif
