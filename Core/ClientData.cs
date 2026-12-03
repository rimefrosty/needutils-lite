using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RimeToolsNext.Core;

internal static class JsonOpts
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };
}

/// <summary>A value at an offset from the HP block, with its width in bytes (2 or 4).</summary>
internal sealed class ValueRef
{
    public long Offset { get; set; }
    public int Size { get; set; } = 4;
}

/// <summary>
/// Where a game client keeps its data. Addresses are offsets from the main module base when
/// <see cref="ModuleRelative"/> is true (ASLR-safe), otherwise absolute.
/// </summary>
internal sealed class ClientDefinition
{
    public string ProcessName { get; set; } = "";
    public string? Description { get; set; }
    public bool ModuleRelative { get; set; }
    public long HpAddress { get; set; }
    public long NameAddress { get; set; }
    /// <summary>Offset of the status-effect array from the HP block (legacy clients use 0x474).</summary>
    public long StatusOffset { get; set; } = 0x474;
    public string Source { get; set; } = "calibrated";

    /// <summary>Job id: offset and width from the HP block. Null when not calibrated.</summary>
    public ValueRef? Job { get; set; }

    /// <summary>Guild name address, same base as NameAddress. Null when not calibrated.</summary>
    public long? GuildAddress { get; set; }

    public bool SameLocation(ClientDefinition o) =>
        string.Equals(ProcessName, o.ProcessName, StringComparison.OrdinalIgnoreCase)
        && ModuleRelative == o.ModuleRelative && HpAddress == o.HpAddress && NameAddress == o.NameAddress;
}

internal static class KnownClients
{
    /// <summary>
    /// Absolute (HP block, name) address pairs seen on common client builds. Tried against any
    /// process, so many clients work with no setup. Anything that doesn't validate is ignored.
    /// </summary>
    public static readonly (uint Hp, uint Name)[] Pairs =
    {
        (0x00E8E434, 0x00E90C00), (0x00E4CAF4, 0x00E4D768), (0x010DCE10, 0x010DF5D8),
        (0x010DCE10, 0x010D5DA8), (0x0101A700, 0x0101CEB0), (0x011D1A04, 0x011D43E8),
        (0x00F4942C, 0x00F4BD70), (0x01017F38, 0x0101A6E0), (0x011D0A14, 0x011D33F8),
        (0x011D0A14, 0x011C9684), (0x01152F44, 0x01155980), (0x01144144, 0x01146A18),
        (0x00E73D3C, 0x00E749D8), (0x0083E1B4, 0x0083E674), (0x00F57704, 0x00F5A048),
        (0x01005F20, 0x010086C0), (0x01107BF0, 0x0110A5B0), (0x00E4CAF4, 0x00DEECA8),
        (0x00E8F434, 0x00E91C00), (0x00F48798, 0x00F45E58), (0x0101C740, 0x0101EEF0),
        (0x00F45E54, 0x00F48798), (0x00E4CAE4, 0x00E4D758), (0x00FCEA58, 0x00FD1220),
        (0x00E1392C, 0x00E14580), (0x00FFB858, 0x00FFDEF8), (0x0104D59C, 0x010467D0),
        (0x01138DDC, 0x0113B7B0), (0x01107BEC, 0x010E7888), (0x012BE4CC, 0x012C0F08),
        (0x011D1A04, 0x011CA674), (0x01107BEC, 0x0110A5B0),
    };
}

internal sealed class ClientStore
{
    readonly List<ClientDefinition> items = new();

    public IReadOnlyList<ClientDefinition> Items => items;

    public static ClientStore Load()
    {
        var store = new ClientStore();
        try
        {
            if (File.Exists(AppPaths.ClientsFile))
            {
                var list = JsonSerializer.Deserialize<List<ClientDefinition>>(
                    File.ReadAllText(AppPaths.ClientsFile), JsonOpts.Options);
                if (list != null) store.items.AddRange(list);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Could not read clients.json", ex);
        }
        return store;
    }

    public void Save() =>
        AppPaths.WriteAtomic(AppPaths.ClientsFile, JsonSerializer.Serialize(items, JsonOpts.Options));

    public void Upsert(ClientDefinition def)
    {
        items.RemoveAll(x => x.SameLocation(def));
        items.Insert(0, def);
        Save();
    }

    public IEnumerable<ClientDefinition> ForProcess(string processName) =>
        items.Where(i => string.Equals(i.ProcessName, processName, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>Imports a 4RTools-style supported_servers.json (name, hpAddress, nameAddress). Returns entries added.</summary>
    public int ImportLegacy(string path)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return 0;

        var added = 0;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var name = Str(e, "name");
            if (string.IsNullOrWhiteSpace(name)) continue;
            if (!TryHex(Str(e, "hpAddress"), out var hp) || !TryHex(Str(e, "nameAddress"), out var nm)) continue;

            var def = new ClientDefinition
            {
                ProcessName = Path.GetFileNameWithoutExtension(name),
                Description = Str(e, "description"),
                ModuleRelative = false,
                HpAddress = hp,
                NameAddress = nm,
                Source = "4RTools import",
            };
            if (items.Any(x => x.SameLocation(def))) continue;
            items.Add(def);
            added++;
        }
        if (added > 0) Save();
        return added;
    }

    static string? Str(JsonElement e, string prop) =>
        e.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static bool TryHex(string? s, out long value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(s)) return false;
        s = s.Trim();
        if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s[2..];
        if (!uint.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var u)) return false;
        value = u;
        return true;
    }
}
