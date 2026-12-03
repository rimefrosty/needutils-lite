namespace RimeToolsNext.Core.Meter;

internal sealed record SkillRow(int SkillId, string Name, long Damage, int Hits, long Max, int Crits);

internal sealed record TargetRow(uint Id, long Damage, int Hits);

internal sealed record FightSnapshot(
    DateTime Start, double Seconds, long Total, double Dps, int Hits, int Crits, int Misses,
    long MaxHit, bool Active, IReadOnlyList<SkillRow> Skills, IReadOnlyList<TargetRow> Targets,
    uint PrimaryTarget, long Taken, int TakenHits, long TakenMax);

internal sealed class MeterSettings
{
    public Dictionary<string, uint> Ids { get; set; } = new();
    public double IdleSeconds { get; set; } = 6;
    /// <summary>Some clients report per-hit damage in multi-hit packets. Turn on if totals come out too low.</summary>
    public bool MultiplyByHits { get; set; }
    /// <summary>Writes raw packet bytes around each HP drop to packet-debug.txt (for troubleshooting).</summary>
    public bool DebugLog { get; set; }

    static string FilePath => Path.Combine(AppPaths.Root, "meter.json");

    public static MeterSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = System.Text.Json.JsonSerializer.Deserialize<MeterSettings>(File.ReadAllText(FilePath), JsonOpts.Options);
                if (s != null) return s;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("meter.json could not be read; using defaults", ex);
        }
        return new MeterSettings();
    }

    public void Save()
    {
        try { AppPaths.WriteAtomic(FilePath, System.Text.Json.JsonSerializer.Serialize(this, JsonOpts.Options)); }
        catch (Exception ex) { AppLog.Error("Could not save meter settings", ex); }
    }
}

internal sealed class SkillAggregate
{
    public long Damage;
    public int Hits;
    public long Max;
    public int Crits;
}

internal sealed class TargetAggregate
{
    public long Damage;
    public int Hits;
}

internal sealed class Fight
{
    public DateTime Start;
    public DateTime Last;
    public long Total;
    public long Max;
    public int Hits;
    public int Crits;
    public int Misses;
    public long Taken;
    public int TakenHits;
    public long TakenMax;
    public readonly Dictionary<int, SkillAggregate> Skills = new();
    public readonly Dictionary<uint, TargetAggregate> Targets = new();

    public FightSnapshot Snapshot(DateTime now, bool active)
    {
        var end = active ? now : Last;
        var seconds = Math.Max(1.0, (end - Start).TotalSeconds);
        var rows = Skills
            .Select(kv => new SkillRow(kv.Key, FightTracker.SkillName(kv.Key), kv.Value.Damage, kv.Value.Hits, kv.Value.Max, kv.Value.Crits))
            .OrderByDescending(r => r.Damage)
            .ToList();
        var targets = Targets
            .Select(kv => new TargetRow(kv.Key, kv.Value.Damage, kv.Value.Hits))
            .OrderByDescending(t => t.Damage)
            .ToList();
        var primaryTarget = targets.Count > 0 ? targets[0].Id : 0;
        return new FightSnapshot(Start.ToLocalTime(), seconds, Total, Total / seconds, Hits, Crits, Misses, Max, active, rows, targets, primaryTarget, Taken, TakenHits, TakenMax);
    }
}

/// <summary>Groups the player's hits into fights: a fight ends after a few quiet seconds.</summary>
internal sealed class FightTracker
{
    const int HistoryLimit = 30;

    readonly List<FightSnapshot> history = new();
    Fight? current;

    public double IdleSeconds { get; set; } = 6;
    public bool MultiplyByHits { get; set; }

    public static string SkillName(int id) => SkillNames.Get(id);

    public void Add(DamageEvent e)
    {
        var miss = e.Damage == 0;

        if (current != null && (e.Time - current.Last).TotalSeconds > IdleSeconds) Close();
        if (current == null)
        {
            if (miss) return; // a swing that misses doesn't start a fight
            current = new Fight { Start = e.Time };
        }

        current.Last = e.Time;
        if (miss)
        {
            current.Misses++;
            return;
        }

        var damage = e.Damage * (MultiplyByHits ? Math.Max(e.Hits, 1) : 1);
        var crit = e.ActionType is 10 or 13;

        current.Total += damage;
        current.Hits++;
        if (crit) current.Crits++;
        if (damage > current.Max) current.Max = damage;
        if (!current.Targets.TryGetValue(e.Target, out var target))
        {
            target = new TargetAggregate();
            current.Targets[e.Target] = target;
        }
        target.Damage += damage;
        target.Hits++;

        if (!current.Skills.TryGetValue(e.SkillId, out var skill))
        {
            skill = new SkillAggregate();
            current.Skills[e.SkillId] = skill;
        }
        skill.Damage += damage;
        skill.Hits++;
        if (crit) skill.Crits++;
        if (damage > skill.Max) skill.Max = damage;
    }

    /// <summary>Adds a hit the player took. Damage taken counts towards the same session as the player's own hits.</summary>
    public void AddTaken(DamageEvent e)
    {
        if (e.Damage <= 0) return;

        if (current != null && (e.Time - current.Last).TotalSeconds > IdleSeconds) Close();
        current ??= new Fight { Start = e.Time };

        current.Last = e.Time;
        current.Taken += e.Damage;
        current.TakenHits++;
        if (e.Damage > current.TakenMax) current.TakenMax = e.Damage;
    }

    public (FightSnapshot? Current, IReadOnlyList<FightSnapshot> History) View(DateTime now)
    {
        if (current != null && (now - current.Last).TotalSeconds > IdleSeconds) Close();
        var live = current?.Snapshot(now, active: true);
        return (live, history.ToList());
    }

    public void Reset()
    {
        current = null;
        history.Clear();
    }

    void Close()
    {
        if (current == null) return;
        history.Insert(0, current.Snapshot(current.Last, active: false));
        if (history.Count > HistoryLimit) history.RemoveAt(history.Count - 1);
        current = null;
    }
}
