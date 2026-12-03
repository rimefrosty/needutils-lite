using System.Text.Json;

namespace RimeToolsNext.Core;

internal readonly record struct DropRow(string Item, int ItemId, double BasePercent);

internal sealed record MonsterDrops(int Id, IReadOnlyList<DropRow> Drops);

/// <summary>One drop of a matching item, along with the monster that drops it.</summary>
internal readonly record struct ItemDrop(string Monster, int MonsterId, DropRow Drop);

/// <summary>
/// Monster drops from rAthena's mob_db, embedded as monster id / monster / item id / item / rate-in-1/10000.
/// Regenerate with tools/generate-rathena-data.ps1.
/// </summary>
internal static class DropCatalog
{
    const string ResourceName = "drops.tsv";

    /// <summary>rAthena lists drop rates in 1/10000, so 10000 is 100%.</summary>
    const double RateDenominator = 10000.0;

    static readonly Lazy<Dictionary<string, MonsterDrops>> Monsters = new(Load);

    /// <summary>Monster names in display order, sorted once instead of on every search.</summary>
    static readonly Lazy<string[]> SortedNames = new(() =>
        Monsters.Value.Keys.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToArray());

    public static int MonsterCount => Monsters.Value.Count;

    public static IReadOnlyList<string> Search(string text, int max = 300)
    {
        var names = SortedNames.Value;
        var query = text.Trim();
        if (query.Length == 0) return names.Take(max).ToList();

        // Same results and order as filtering and then sorting, without sorting on every keystroke.
        var hits = new List<string>();
        foreach (var name in names)
        {
            if (hits.Count >= max) break;
            if (name.Contains(query, StringComparison.OrdinalIgnoreCase)) hits.Add(name);
        }
        return hits;
    }

    public static MonsterDrops? Find(string monster) =>
        Monsters.Value.TryGetValue(monster, out var info) ? info : null;

    /// <summary>Every monster drop whose item name contains the query, or whose item id matches it.</summary>
    public static IReadOnlyList<ItemDrop> SearchDrops(string item, int max = 400)
    {
        var query = item.Trim();
        if (query.Length == 0) return Array.Empty<ItemDrop>();

        var byId = int.TryParse(query, out var wantedId);
        var hits = new List<ItemDrop>();

        foreach (var (monster, info) in Monsters.Value)
        {
            foreach (var drop in info.Drops)
            {
                var match = drop.Item.Contains(query, StringComparison.OrdinalIgnoreCase)
                            || (byId && drop.ItemId == wantedId);
                if (match) hits.Add(new ItemDrop(monster, info.Id, drop));
            }
        }

        return hits
            .OrderByDescending(h => h.Drop.BasePercent)
            .ThenBy(h => h.Monster, StringComparer.OrdinalIgnoreCase)
            .Take(max)
            .ToList();
    }

    static Dictionary<string, MonsterDrops> Load()
    {
        var rows = new Dictionary<string, List<DropRow>>(StringComparer.OrdinalIgnoreCase);
        var ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var assembly = typeof(DropCatalog).Assembly;
            // Match by suffix so renaming the assembly cannot silently empty the table.
            var resource = Array.Find(assembly.GetManifestResourceNames(),
                n => n.EndsWith(ResourceName, StringComparison.OrdinalIgnoreCase));
            using var stream = resource == null ? null : assembly.GetManifestResourceStream(resource);
            if (stream == null)
            {
                AppLog.Error($"Drop table '{ResourceName}' is missing from the build");
                return new Dictionary<string, MonsterDrops>(StringComparer.OrdinalIgnoreCase);
            }

            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                var parts = line.Split('\t');
                if (parts.Length < 5) continue;

                if (!int.TryParse(parts[0].Trim(), out var monsterId)) continue;
                var monster = parts[1].Trim();
                if (!int.TryParse(parts[2].Trim(), out var itemId)) continue;
                var item = parts[3].Trim();
                if (!int.TryParse(parts[4].Trim(), out var rate) || rate <= 0) continue;
                if (monster.Length == 0 || item.Length == 0) continue;

                if (!rows.TryGetValue(monster, out var list))
                {
                    list = new List<DropRow>();
                    rows[monster] = list;
                    ids[monster] = monsterId;
                }

                list.Add(new DropRow(item, itemId, rate / RateDenominator * 100.0));
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Drop table could not be read", ex);
        }

        var result = new Dictionary<string, MonsterDrops>(StringComparer.OrdinalIgnoreCase);
        foreach (var (monster, list) in rows)
        {
            var sorted = list.OrderByDescending(d => d.BasePercent).ThenBy(d => d.Item).ToList();
            result[monster] = new MonsterDrops(ids[monster], sorted);
        }

        return result;
    }
}

/// <summary>How many times the server multiplies the listed drop rates.</summary>
internal sealed class DropSettings
{
    public double Rate { get; set; } = 1;

    public static string FilePath => Path.Combine(AppPaths.Root, "drops.json");

    public static DropSettings Load()
    {
        try
        {
            AppPaths.Ensure();
            if (File.Exists(FilePath))
            {
                var settings = JsonSerializer.Deserialize<DropSettings>(File.ReadAllText(FilePath), JsonOpts.Options);
                if (settings != null) return settings;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("drops.json could not be read; using a 1× rate", ex);
        }

        return new DropSettings();
    }

    public void Save()
    {
        try { AppPaths.WriteAtomic(FilePath, JsonSerializer.Serialize(this, JsonOpts.Options)); }
        catch (Exception ex) { AppLog.Error("Could not save drops.json", ex); }
    }

    /// <summary>A listed rate scaled by the server rate, in percent, never above 100%.</summary>
    public double Scaled(double basePercent) => Math.Min(100.0, Math.Max(0, basePercent) * Math.Max(0, Rate));
}
