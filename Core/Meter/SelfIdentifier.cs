namespace RimeToolsNext.Core.Meter;

/// <summary>
/// Works out which actor id is the player. Two independent clues are used: a damage packet whose attacker hit an
/// actor the client just asked to act on is your damage, and when a monster hits you the packet names you as the
/// target while your HP (read from the game) drops by exactly that amount. A couple of matching hits identify you,
/// so nothing has to be typed in.
/// </summary>
internal sealed class SelfIdentifier
{
    static readonly TimeSpan Window = TimeSpan.FromMilliseconds(800);

    readonly object gate = new();
    readonly List<(DateTime Time, uint Target, long Damage)> events = new();
    readonly List<(DateTime Time, long Drop)> drops = new();
    readonly Dictionary<uint, int> votes = new();

    public event Action<uint>? Learned;

    int eventsSeen, dropsSeen, matchesSeen, requestedSeen;

    /// <summary>Counters that show where identification is stuck.</summary>
    public string Summary =>
        $"damage packets seen: {Volatile.Read(ref eventsSeen)}, HP drops seen: {Volatile.Read(ref dropsSeen)}, matched: {Volatile.Read(ref matchesSeen)}, your attacks matched: {Volatile.Read(ref requestedSeen)}";

    public void Reset()
    {
        eventsSeen = dropsSeen = matchesSeen = requestedSeen = 0;
        lock (gate)
        {
            events.Clear();
            drops.Clear();
            votes.Clear();
        }
    }

    /// <summary>A damage packet was seen (any attacker, any target).</summary>
    /// <param name="attackedActorWasRequested">The game itself mentioned the attacked actor just before this hit.</param>
    public void OnEvent(DamageEvent e, bool attackedActorWasRequested)
    {
        if (e.Damage <= 0) return;
        Interlocked.Increment(ref eventsSeen);

        uint? learned = null;
        lock (gate)
        {
            Prune(e.Time);

            // The client asked to act on the target right before this packet arrived, so the attacker is the player.
            // This is what identifies you from the damage you deal, without having to be hit first.
            if (attackedActorWasRequested)
            {
                Interlocked.Increment(ref requestedSeen);
                learned ??= Vote(e.Source);
            }

            events.Add((e.Time, e.Target, e.Damage));
            foreach (var d in drops)
            {
                if (d.Drop == e.Damage && (e.Time - d.Time).Duration() <= Window)
                {
                    Interlocked.Increment(ref matchesSeen);
                    learned ??= Vote(e.Target);
                }
            }
        }
        if (learned != null) Learned?.Invoke(learned.Value);
    }

    /// <summary>The player's HP went down by this amount.</summary>
    public void OnHpDrop(DateTime time, long drop)
    {
        if (drop <= 0) return;
        Interlocked.Increment(ref dropsSeen);

        uint? learned = null;
        lock (gate)
        {
            Prune(time);
            drops.Add((time, drop));
            foreach (var ev in events)
            {
                if (ev.Damage == drop && (ev.Time - time).Duration() <= Window)
                {
                    Interlocked.Increment(ref matchesSeen);
                    learned ??= Vote(ev.Target);
                }
            }
        }
        if (learned != null) Learned?.Invoke(learned.Value);
    }

    void Prune(DateTime now)
    {
        var limit = TimeSpan.FromSeconds(2);
        events.RemoveAll(x => now - x.Time > limit);
        drops.RemoveAll(x => now - x.Time > limit);
    }

    uint? Vote(uint target)
    {
        votes[target] = votes.GetValueOrDefault(target) + 1;

        var ordered = votes.OrderByDescending(v => v.Value).ToList();
        var top = ordered[0];
        var second = ordered.Count > 1 ? ordered[1].Value : 0;
        return top.Value >= 2 && top.Value >= second * 2 ? top.Key : null;
    }
}
