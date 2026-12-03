namespace RimeToolsNext.Core.Meter;

/// <summary>
/// Remembers the last moment of traffic the game sent to the server. Searches for an actor id in it are enough
/// to tell that the player asked to act on that actor, regardless of how the client version numbers its packets.
/// </summary>
internal sealed class OutgoingTrace
{
    static readonly TimeSpan Window = TimeSpan.FromMilliseconds(1500);
    const int MaxBytes = 128 * 1024;

    readonly object gate = new();
    readonly Queue<(DateTime Time, byte[] Data)> chunks = new();
    int bufferedBytes;

    public void Add(byte[] data, int offset, int count)
    {
        if (count <= 0) return;

        var copy = new byte[count];
        Buffer.BlockCopy(data, offset, copy, 0, count);
        var now = DateTime.UtcNow;

        lock (gate)
        {
            chunks.Enqueue((now, copy));
            bufferedBytes += count;
            while (chunks.Count > 0 && (bufferedBytes > MaxBytes || now - chunks.Peek().Time > Window))
                bufferedBytes -= chunks.Dequeue().Data.Length;
        }
    }

    /// <summary>True when the game told the server about this actor id around the given time.</summary>
    public bool Mentions(uint id, DateTime when)
    {
        if (id == 0) return false;

        lock (gate)
        {
            foreach (var (time, data) in chunks)
            {
                if ((when - time).Duration() > Window) continue;

                for (var i = 0; i + 4 <= data.Length; i++)
                {
                    if (data[i] == (byte)id
                        && data[i + 1] == (byte)(id >> 8)
                        && data[i + 2] == (byte)(id >> 16)
                        && data[i + 3] == (byte)(id >> 24))
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    public void Clear()
    {
        lock (gate)
        {
            chunks.Clear();
            bufferedBytes = 0;
        }
    }
}
