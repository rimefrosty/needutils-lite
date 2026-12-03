using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;

namespace RimeToolsNext.Core;

/// <summary>A place in memory where a value was found, and the width it matched at (2 or 4 bytes).</summary>
internal readonly record struct ValueHit(long Address, int Size);

/// <summary>Search result: the hits, and how many memory blocks could not be read (non-zero means incomplete).</summary>
internal sealed record ValueScan(List<ValueHit> Hits, int UnreadableBlocks);

/// <summary>
/// Self-calibration: locates the character data in any client by searching memory for values the
/// user can see on screen. This replaces hand-maintained per-server address lists.
/// </summary>
internal static class AddressScanner
{
    const int Chunk = 1 << 20;
    const int PageBytes = 4096;

    /// <summary>Finds every place where [HP, MaxHP, SP, MaxSP] appear as four consecutive dwords.</summary>
    public static List<long> FindHpBlock(GameProcess game, Vitals target, CancellationToken ct)
    {
        var results = new List<long>();
        var buffer = new byte[Chunk + 12];

        foreach (var region in game.EnumerateWritableRegions())
        {
            ct.ThrowIfCancellationRequested();
            for (long offset = 0; offset < region.Size; offset += Chunk)
            {
                var length = (int)Math.Min(Chunk + 12, region.Size - offset);
                if (length < 16) break;
                if (!game.TryRead(region.Base + offset, buffer, length, out _)) continue;

                var words = MemoryMarshal.Cast<byte, uint>(buffer.AsSpan(0, length & ~3));
                for (var i = 0; i + 3 < words.Length; i++)
                {
                    if (words[i] == target.Hp && words[i + 1] == target.MaxHp
                        && words[i + 2] == target.Sp && words[i + 3] == target.MaxSp)
                    {
                        results.Add(region.Base + offset + i * 4L);
                    }
                }
            }
        }

        // Hits inside the main module's own data sections are far more likely to be the real thing.
        return results.OrderByDescending(game.ContainsModuleAddress).ThenBy(a => a).ToList();
    }

    /// <summary>Keeps only candidates that currently hold the given values (use after HP/SP changed in game).</summary>
    public static List<long> Narrow(GameProcess game, IEnumerable<long> candidates, Vitals target)
    {
        var kept = new List<long>();
        foreach (var address in candidates)
        {
            var w = game.ReadUInts(address, 4);
            if (w != null && w[0] == target.Hp && w[1] == target.MaxHp && w[2] == target.Sp && w[3] == target.MaxSp)
                kept.Add(address);
        }
        return kept;
    }

    /// <summary>Finds the character name string, nearest-first relative to the HP block.</summary>
    public static List<long> FindName(GameProcess game, string name, long nearAddress, CancellationToken ct)
    {
        var pattern = Encoding.Latin1.GetBytes(name).Append((byte)0).ToArray();
        var results = new List<long>();
        var buffer = new byte[Chunk + pattern.Length];

        foreach (var region in game.EnumerateWritableRegions())
        {
            ct.ThrowIfCancellationRequested();
            for (long offset = 0; offset < region.Size; offset += Chunk)
            {
                var length = (int)Math.Min(buffer.Length, region.Size - offset);
                if (length < pattern.Length) break;
                if (!game.TryRead(region.Base + offset, buffer, length, out _)) continue;

                var span = buffer.AsSpan(0, length);
                var position = 0;
                while (position < length)
                {
                    var index = span[position..].IndexOf(pattern);
                    if (index < 0) break;
                    var absolute = position + index;
                    if (absolute >= Chunk) break; // belongs to the next chunk
                    results.Add(region.Base + offset + absolute);
                    position = absolute + 1;
                }
            }
        }

        return results.OrderBy(a => Math.Abs(a - nearAddress)).Take(8).ToList();
    }

    /// <summary>
    /// Locates the status-effect array near the HP block using a buff the player currently has.
    /// Returns the offset from the HP block, or null if the buff id wasn't found.
    /// </summary>
    public static long? FindStatusOffset(GameProcess game, long hpAddress, uint activeStatusId)
    {
        const int before = 0x400;
        const int total = 0x2400;

        var start = hpAddress - before;
        if (start < 0) return null;
        var words = game.ReadUInts(start, total / 4);
        if (words == null) return null;

        var hpIndex = before / 4;
        var legacyIndex = (before + 0x474) / 4;

        var hits = new List<int>();
        for (var i = 0; i < words.Length; i++)
            if (words[i] == activeStatusId && (i < hpIndex || i >= hpIndex + 4)) hits.Add(i);
        if (hits.Count == 0) return null;

        // The well-known layout: confirm it first.
        if (hits.Any(i => i >= legacyIndex && i < legacyIndex + ClientSession.StatusSlots)) return 0x474;

        // Otherwise take the closest hit and walk back over plausible slot values to find the array start.
        var best = hits.OrderBy(i => Math.Abs(i - hpIndex)).First();
        var j = best;
        while (j > 0 && best - j < ClientSession.StatusSlots - 1 && IsPlausibleSlot(words[j - 1])) j--;
        return start + j * 4L - hpAddress;
    }

    /// <summary>
    /// Searches +/- window bytes around the HP block for a value stored as 16-bit or 32-bit. The HP/SP block is
    /// skipped. Hits are nearest first. Pages that can't be read are counted, not silently ignored.
    /// </summary>
    public static ValueScan FindValueNear(GameProcess game, long hpAddress, uint value, int window = 0x10000)
    {
        var hits = new List<ValueHit>();
        var unreadable = 0;
        var start = hpAddress - window;
        var length = window * 2L + 16;
        var buffer = new byte[PageBytes + 4];

        for (long offset = 0; offset < length; offset += PageBytes)
        {
            var size = (int)Math.Min(PageBytes + 4, length - offset);
            if (!game.TryRead(start + offset, buffer, size, out _))
            {
                unreadable++;
                continue;
            }
            ScanBuffer(buffer, size, start + offset, value, hits, hpAddress, hpAddress + 16, PageBytes);
        }

        return new ValueScan(hits.OrderBy(h => Math.Abs(h.Address - hpAddress)).ToList(), unreadable);
    }

    /// <summary>Keeps only the hits that still hold the value (use after the value changed in game).</summary>
    public static List<ValueHit> NarrowValue(GameProcess game, IEnumerable<ValueHit> hits, uint value)
    {
        var kept = new List<ValueHit>();
        foreach (var hit in hits)
        {
            var buffer = new byte[4];
            if (!game.TryRead(hit.Address, buffer, hit.Size, out _)) continue;
            var read = hit.Size == 2 ? BitConverter.ToUInt16(buffer, 0) : BitConverter.ToUInt32(buffer, 0);
            if (read == value) kept.Add(hit);
        }
        return kept;
    }

    /// <summary>
    /// Records matches whose start lies within the first <paramref name="limit"/> bytes of the buffer, so that
    /// overlapping reads don't report the same place twice. Positions inside [excludeFrom, excludeTo) are skipped.
    /// </summary>
    static void ScanBuffer(byte[] buffer, int size, long baseAddress, uint value, List<ValueHit> hits,
        long excludeFrom, long excludeTo, int limit)
    {
        var span = buffer.AsSpan(0, size);
        var fits16 = value <= 0xFFFF;
        for (var i = 0; i < Math.Min(limit, size); i++)
        {
            var address = baseAddress + i;
            if (address >= excludeFrom && address < excludeTo) continue;

            if (fits16 && address % 2 == 0 && i + 2 <= size
                && BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(i)) == value)
                hits.Add(new ValueHit(address, 2));

            if (address % 4 == 0 && i + 4 <= size
                && BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(i)) == value)
                hits.Add(new ValueHit(address, 4));
        }
    }

    static bool IsPlausibleSlot(uint v) => v == 0xFFFFFFFF || v <= 5000 || v == 210803216;
}
