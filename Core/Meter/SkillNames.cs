namespace RimeToolsNext.Core.Meter;

/// <summary>
/// Skill id to English name, generated from rAthena's db/re/skill_db.yml.
/// Unknown ids (custom server skills) fall back to "Skill {id}".
/// </summary>
internal static class SkillNames
{
    const string ResourceName = "skills.tsv";

    static readonly Dictionary<int, string> Names = Load();

    public static string Get(int id)
    {
        if (id == 0) return "Basic attack";
        return Names.TryGetValue(id, out var name) ? name : $"Skill {id}";
    }

    static Dictionary<int, string> Load()
    {
        var map = new Dictionary<int, string>();
        try
        {
            var assembly = typeof(SkillNames).Assembly;
            // Match by suffix so renaming the assembly cannot silently empty the table again.
            var resource = Array.Find(assembly.GetManifestResourceNames(),
                n => n.EndsWith(ResourceName, StringComparison.OrdinalIgnoreCase));
            using var stream = resource == null ? null : assembly.GetManifestResourceStream(resource);
            if (stream == null)
            {
                AppLog.Error($"Skill name table '{ResourceName}' is missing from the build");
                return map;
            }

            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                var tab = line.IndexOf('\t');
                if (tab <= 0 || !int.TryParse(line[..tab], out var id)) continue;
                map[id] = line[(tab + 1)..];
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Skill name table could not be read", ex);
        }
        return map;
    }
}
