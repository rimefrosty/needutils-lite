using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RimeToolsNext.Core.Meter;

/// <summary>
/// Describes where the interesting fields sit inside one kind of "something got hit" packet.
/// Kept as data (packets.json) so a different client version only needs an edited file, not new code.
/// All integers are little-endian and offsets count from the first byte of the packet (the 2-byte header).
/// </summary>
internal sealed class PacketSignature
{
    public string Name { get; set; } = "";
    /// <summary>Packet id in hex, e.g. "08C8".</summary>
    public string Header { get; set; } = "0000";
    public int Length { get; set; }
    public int SourceOffset { get; set; }
    public int TargetOffset { get; set; }
    public int DamageOffset { get; set; }
    /// <summary>2 (unsigned short) or 4 (unsigned int).</summary>
    public int DamageSize { get; set; } = 4;
    /// <summary>Offset of a 2-byte skill id, or -1 when the packet has none (basic attacks).</summary>
    public int SkillOffset { get; set; } = -1;
    /// <summary>Offset of a 2-byte hit count ("div"), or -1.</summary>
    public int HitsOffset { get; set; } = -1;
    /// <summary>Offset of the 1-byte action type, or -1.</summary>
    public int TypeOffset { get; set; } = -1;
    public bool Enabled { get; set; } = true;

    [JsonIgnore]
    public ushort HeaderValue =>
        ushort.TryParse(Header.Replace("0x", "", StringComparison.OrdinalIgnoreCase), NumberStyles.HexNumber,
            CultureInfo.InvariantCulture, out var v) ? v : (ushort)0;

    [JsonIgnore]
    public bool IsSkill => SkillOffset >= 0;

    public bool Validate(out string error)
    {
        error = "";
        if (HeaderValue == 0) { error = $"{Name}: header must be a non-zero hex value"; return false; }
        if (Length < 12 || Length > 255) { error = $"{Name}: length must be 12-255"; return false; }
        if (DamageSize != 2 && DamageSize != 4) { error = $"{Name}: damageSize must be 2 or 4"; return false; }
        if (!Fits(SourceOffset, 4) || !Fits(TargetOffset, 4) || !Fits(DamageOffset, DamageSize))
        { error = $"{Name}: an offset falls outside the packet"; return false; }
        if (SkillOffset >= 0 && !Fits(SkillOffset, 2)) { error = $"{Name}: skillOffset outside the packet"; return false; }
        if (HitsOffset >= 0 && !Fits(HitsOffset, 2)) { error = $"{Name}: hitsOffset outside the packet"; return false; }
        if (TypeOffset >= 0 && !Fits(TypeOffset, 1)) { error = $"{Name}: typeOffset outside the packet"; return false; }
        return true;
    }

    bool Fits(int offset, int size) => offset >= 2 && offset + size <= Length;
}

internal static class PacketSignatures
{
    public static string FilePath => Path.Combine(AppPaths.Root, "packets.json");

    /// <summary>Layouts of the common damage packets (rAthena-style clients). Unverified on your server until you test.</summary>
    public static List<PacketSignature> Defaults() => new()
    {
        new() { Name = "ZC_NOTIFY_ACT (0x008A)", Header = "008A", Length = 29, SourceOffset = 2, TargetOffset = 6, DamageOffset = 22, DamageSize = 2, HitsOffset = 24, TypeOffset = 26 },
        new() { Name = "ZC_NOTIFY_ACT3 (0x08C8)", Header = "08C8", Length = 34, SourceOffset = 2, TargetOffset = 6, DamageOffset = 22, DamageSize = 4, HitsOffset = 27, TypeOffset = 29 },
        new() { Name = "ZC_NOTIFY_SKILL (0x0114)", Header = "0114", Length = 31, SkillOffset = 2, SourceOffset = 4, TargetOffset = 8, DamageOffset = 24, DamageSize = 2, HitsOffset = 28, TypeOffset = 30 },
        new() { Name = "ZC_NOTIFY_SKILL2 (0x01DE)", Header = "01DE", Length = 33, SkillOffset = 2, SourceOffset = 4, TargetOffset = 8, DamageOffset = 24, DamageSize = 4, HitsOffset = 30, TypeOffset = 32 },
    };

    /// <summary>Loads packets.json, creating it with the defaults the first time.</summary>
    public static List<PacketSignature> LoadOrCreate()
    {
        try
        {
            AppPaths.Ensure();
            if (File.Exists(FilePath))
            {
                var list = JsonSerializer.Deserialize<List<PacketSignature>>(File.ReadAllText(FilePath), JsonOpts.Options);
                if (list != null)
                {
                    var usable = new List<PacketSignature>();
                    foreach (var s in list.Where(x => x.Enabled))
                    {
                        if (s.Validate(out var error)) usable.Add(s);
                        else AppLog.Error("Ignoring a packet definition: " + error);
                    }
                    if (usable.Count > 0) return usable;
                }
            }
            else
            {
                AppPaths.WriteAtomic(FilePath, JsonSerializer.Serialize(Defaults(), JsonOpts.Options));
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("packets.json could not be read; using the built-in definitions", ex);
        }
        return Defaults();
    }
}
