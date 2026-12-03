namespace RimeToolsNext.Core.Meter;

internal readonly record struct DamageEvent(
    DateTime Time, uint Source, uint Target, long Damage, int SkillId, int Hits, int ActionType, bool IsSkill);

/// <summary>
/// Finds damage packets inside the raw TCP byte stream. It doesn't need to know every packet length:
/// it looks for the known damage headers and checks that the surrounding fields look sane, which also
/// means a lost segment only costs the packets inside it instead of breaking the whole stream.
/// </summary>
internal sealed class DamageParser
{
    readonly Dictionary<ushort, PacketSignature[]> byHeader;
    readonly Dictionary<FlowKey, byte[]> tails = new();
    readonly Dictionary<string, long> matches = new();
    readonly int maxLength;
    readonly bool[] headerBits = new bool[65536];   // fast pre-check: is this 16-bit value a known packet id?
    readonly object gate = new();

    public DamageParser(IEnumerable<PacketSignature> signatures)
    {
        var list = signatures.ToList();
        maxLength = list.Count == 0 ? 2 : list.Max(s => s.Length);
        byHeader = list.GroupBy(s => s.HeaderValue).ToDictionary(g => g.Key, g => g.ToArray());
        foreach (var h in byHeader.Keys) headerBits[h] = true;
    }

    /// <summary>Human-readable count of how many packets of each kind were recognised.</summary>
    public string MatchSummary()
    {
        lock (gate)
        {
            return matches.Count == 0
                ? "no damage packets recognised yet"
                : string.Join(", ", matches.OrderBy(m => m.Key).Select(m => $"{m.Key}: {m.Value:N0}"));
        }
    }

    /// <param name="onlyActor">When set, only events where this id is the attacker or the target are reported.</param>
    public void Feed(FlowKey flow, byte[] data, int offset, int count, bool continuous, uint? onlyActor, Action<DamageEvent> emit)
    {
        var found = new List<DamageEvent>();

        lock (gate)
        {
            var tail = continuous && tails.TryGetValue(flow, out var t) ? t : Array.Empty<byte>();
            var window = new byte[tail.Length + count];
            Buffer.BlockCopy(tail, 0, window, 0, tail.Length);
            Buffer.BlockCopy(data, offset, window, tail.Length, count);
            var oldLength = tail.Length;
            var now = DateTime.UtcNow;

            for (var i = 0; i + 1 < window.Length; i++)
            {
                var header = (ushort)(window[i] | (window[i + 1] << 8));
                if (!headerBits[header] || !byHeader.TryGetValue(header, out var candidates)) continue;

                foreach (var sig in candidates)
                {
                    if (i + sig.Length > window.Length) continue;      // incomplete: finished on the next segment
                    if (i + sig.Length <= oldLength) continue;         // entirely old bytes, already examined
                    if (!TryParse(window, i, sig, now, out var ev)) continue;
                    if (onlyActor is uint actor && ev.Source != actor && ev.Target != actor) continue;

                    found.Add(ev);
                    matches[sig.Header.ToUpperInvariant()] = matches.GetValueOrDefault(sig.Header.ToUpperInvariant()) + 1;
                }
            }

            var keep = Math.Min(window.Length, Math.Max(0, maxLength - 1));
            var newTail = new byte[keep];
            Buffer.BlockCopy(window, window.Length - keep, newTail, 0, keep);
            tails[flow] = newTail;
        }

        foreach (var ev in found) emit(ev);
    }

    static bool TryParse(byte[] w, int i, PacketSignature s, DateTime now, out DamageEvent ev)
    {
        ev = default;

        var source = U32(w, i + s.SourceOffset);
        var target = U32(w, i + s.TargetOffset);
        if (source == 0 || target == 0 || source == target) return false;

        long damage = s.DamageSize == 2 ? U16(w, i + s.DamageOffset) : U32(w, i + s.DamageOffset);
        if (damage < 0 || damage > 99_999_999) return false;

        var type = 0;
        if (s.TypeOffset >= 0)
        {
            type = w[i + s.TypeOffset];
            if (type > 13) return false;
        }

        var hits = 1;
        if (s.HitsOffset >= 0)
        {
            hits = U16(w, i + s.HitsOffset);
            if (hits > 60) return false;
            if (hits == 0) hits = 1;
        }

        var skill = s.SkillOffset >= 0 ? (int)U16(w, i + s.SkillOffset) : 0;

        // Action types that carry damage: normal, endure, splash, skill, repeat endure, multi-hit, multi-hit endure, critical, multi-hit critical.
        var carriesDamage = type is 0 or 4 or 5 or 6 or 7 or 8 or 9 or 10 or 13;
        if (!carriesDamage) return false;

        ev = new DamageEvent(now, source, target, damage, skill, hits, type, s.IsSkill);
        return true;
    }

    static uint U32(byte[] b, int o) => (uint)(b[o] | (b[o + 1] << 8) | (b[o + 2] << 16) | (b[o + 3] << 24));

    static ushort U16(byte[] b, int o) => (ushort)(b[o] | (b[o + 1] << 8));
}
