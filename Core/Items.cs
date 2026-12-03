using System.Text.RegularExpressions;

namespace RimeToolsNext.Core;

/// <summary>An item's English name and description, as NEEDRO shows it in game.</summary>
internal sealed record ItemInfo(int Id, string Name, string Description);

/// <summary>
/// Item names and descriptions for the items in the drop table. Embedded from Core\Meter\items.tsv, which
/// tools\generate-item-info.ps1 builds from NEEDRO's English item info (SystemEN\itemInfo_*.lua).
/// </summary>
internal static class ItemCatalog
{
    const string ResourceName = "items.tsv";

    static readonly Regex ColourCode = new(@"\^[0-9A-Fa-f]{6}", RegexOptions.Compiled);
    static readonly Lazy<Dictionary<int, ItemInfo>> Items = new(Load);

    /// <summary>All items in name order, sorted once so each search can walk them without sorting.</summary>
    static readonly Lazy<ItemInfo[]> ByName = new(() =>
        Items.Value.Values.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToArray());

    public static int Count => Items.Value.Count;

    /// <summary>Most results Search returns at once.</summary>
    public const int SearchLimit = 200;

    /// <summary>
    /// Items whose id equals the text, then items whose name contains it (names starting with it first).
    /// Empty text returns the first items alphabetically.
    /// </summary>
    public static IReadOnlyList<ItemInfo> Search(string text, int max = SearchLimit)
    {
        var query = text.Trim();
        if (query.Length == 0)
        {
            return ByName.Value.Take(max).ToList();
        }

        var hits = new List<ItemInfo>();
        if (int.TryParse(query, out var wantedId) && Items.Value.TryGetValue(wantedId, out var byId))
            hits.Add(byId);

        var exactId = hits.Count > 0 ? hits[0].Id : -1;

        // Pass 0: names starting with the query. Pass 1: the other names containing it. Each pass is in name order.
        for (var pass = 0; pass < 2 && hits.Count < max; pass++)
        {
            foreach (var item in ByName.Value)
            {
                if (hits.Count >= max) break;
                if (item.Id == exactId) continue;

                var starts = item.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase);
                if (pass == 0 ? !starts : starts || !item.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                hits.Add(item);
            }
        }
        return hits;
    }

    public static ItemInfo? Find(int id) =>
        Items.Value.TryGetValue(id, out var info) ? info : null;

    /// <summary>Removes NEEDRO colour codes, so "^777777Garment^000000" becomes "Garment".</summary>
    public static string Clean(string text) => ColourCode.Replace(text, "");

    static Dictionary<int, ItemInfo> Load()
    {
        var result = new Dictionary<int, ItemInfo>();
        try
        {
            var assembly = typeof(ItemCatalog).Assembly;
            // Match by suffix so renaming the assembly cannot silently empty the table.
            var resource = Array.Find(assembly.GetManifestResourceNames(),
                n => n.EndsWith(ResourceName, StringComparison.OrdinalIgnoreCase));
            using var stream = resource == null ? null : assembly.GetManifestResourceStream(resource);
            if (stream == null)
            {
                AppLog.Error($"Item table '{ResourceName}' is missing from the build");
                return result;
            }

            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                var parts = line.Split('\t');
                if (parts.Length < 2 || !int.TryParse(parts[0].Trim(), out var id)) continue; // header and comment lines

                var name = Clean(parts[1]).Trim();
                if (name.Length == 0) continue;

                // One string per item keeps the table small: about 24,000 items are held in memory.
                var description = string.Join("\r\n", parts.Skip(2)
                    .Select(p => Clean(p).Trim())
                    .Where(p => p.Length > 0 && p.Trim('_').Length > 0)); // skip the "______" separator lines

                result[id] = new ItemInfo(id, name, description);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Item table could not be read", ex);
        }

        return result;
    }
}
