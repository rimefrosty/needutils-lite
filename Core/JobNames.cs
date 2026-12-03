namespace RimeToolsNext.Core;

/// <summary>
/// Job id to class name, generated from rAthena's e_job enum (src/common/mmo.hpp), which matches the ids the client uses.
/// Unknown ids fall back to "Job {id}".
/// </summary>
internal static class JobNames
{
    const string ResourceName = "jobs.tsv";

    static readonly Dictionary<uint, string> Names = Load();

    public static string Get(uint id) => Names.TryGetValue(id, out var name) ? name : $"Job {id}";

    static Dictionary<uint, string> Load()
    {
        var map = new Dictionary<uint, string>();
        try
        {
            var assembly = typeof(JobNames).Assembly;
            var resource = Array.Find(assembly.GetManifestResourceNames(),
                n => n.EndsWith(ResourceName, StringComparison.OrdinalIgnoreCase));
            using var stream = resource == null ? null : assembly.GetManifestResourceStream(resource);
            if (stream == null)
            {
                AppLog.Error($"Job name table '{ResourceName}' is missing from the build");
                return map;
            }

            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
            {
                var tab = line.IndexOf('\t');
                if (tab <= 0 || !uint.TryParse(line[..tab], out var id)) continue;
                map[id] = line[(tab + 1)..];
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("Job name table could not be read", ex);
        }
        return map;
    }
}
