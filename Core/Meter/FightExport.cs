using System.Globalization;
using System.Text;

namespace RimeToolsNext.Core.Meter;

/// <summary>Writes fights to CSV: one row per skill, with the session totals repeated on each row.</summary>
internal static class FightExport
{
    const string Header =
        "session_start,seconds,total,damage_taken,hits,crits,misses,biggest_hit,biggest_taken,hits_taken,dps," +
        "skill,skill_damage,skill_hits,skill_max,skill_crits";

    public static void Save(string path, IEnumerable<FightSnapshot> fights)
    {
        var csv = new StringBuilder();
        csv.AppendLine(Header);

        foreach (var fight in fights)
        {
            var start = fight.Start.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

            if (fight.Skills.Count == 0)
            {
                csv.AppendLine(string.Join(",", Columns(start, fight, "", 0, 0, 0, 0)));
                continue;
            }

            foreach (var skill in fight.Skills)
                csv.AppendLine(string.Join(",", Columns(start, fight, Quote(skill.Name), skill.Damage, skill.Hits, skill.Max, skill.Crits)));
        }

        File.WriteAllText(path, csv.ToString());
    }

    static string[] Columns(string start, FightSnapshot fight, string skill, long damage, int hits, long max, int crits) => new[]
    {
        Isolate(start),
        Format(fight.Seconds, "0.#"),
        fight.Total.ToString(CultureInfo.InvariantCulture),
        fight.Taken.ToString(CultureInfo.InvariantCulture),
        fight.Hits.ToString(CultureInfo.InvariantCulture),
        fight.Crits.ToString(CultureInfo.InvariantCulture),
        fight.Misses.ToString(CultureInfo.InvariantCulture),
        fight.MaxHit.ToString(CultureInfo.InvariantCulture),
        fight.TakenMax.ToString(CultureInfo.InvariantCulture),
        fight.TakenHits.ToString(CultureInfo.InvariantCulture),
        Format(fight.Dps, "0.#"),
        skill,
        damage.ToString(CultureInfo.InvariantCulture),
        hits.ToString(CultureInfo.InvariantCulture),
        max.ToString(CultureInfo.InvariantCulture),
        crits.ToString(CultureInfo.InvariantCulture),
    };

    static string Format(double value, string format) => value.ToString(format, CultureInfo.InvariantCulture);

    static string Isolate(string value) => Quote(value);

    static string Quote(string value) =>
        value.Contains(',') || value.Contains('"') || value.Contains('\n')
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
}
