using System.Text;

namespace RimeToolsNext.Core.Meter;

/// <summary>
/// Troubleshooting aid. When your HP drops by N, it looks through the last couple of seconds of raw network data
/// for the number N and writes the surrounding bytes to a text file. That shows what the server's damage packet
/// really looks like, so packets.json can be corrected.
/// </summary>
internal sealed class PacketDebugLog
{
    const int KeepMilliseconds = 2500;
    const int MaxBufferedBytes = 512 * 1024;
    const long MaxFileBytes = 2 * 1024 * 1024;
    const int MaxDumpsPerDrop = 6;

    readonly object gate = new();
    readonly Queue<(DateTime Time, FlowKey Flow, byte[] Data)> recent = new();
    int bufferedBytes;
    long written;

    public static string FilePath => Path.Combine(AppPaths.Root, "packet-debug.txt");

    public bool Enabled { get; set; }

    public void Record(FlowKey flow, byte[] data, int offset, int count)
    {
        if (!Enabled || count <= 0) return;

        var copy = new byte[count];
        Buffer.BlockCopy(data, offset, copy, 0, count);
        var now = DateTime.UtcNow;

        lock (gate)
        {
            recent.Enqueue((now, flow, copy));
            bufferedBytes += count;
            while (recent.Count > 0 && (bufferedBytes > MaxBufferedBytes || (now - recent.Peek().Time).TotalMilliseconds > KeepMilliseconds))
                bufferedBytes -= recent.Dequeue().Data.Length;
        }
    }

    public void OnHpDrop(DateTime time, long drop)
    {
        if (!Enabled || drop <= 0 || drop > int.MaxValue || written > MaxFileBytes) return;

        var text = new StringBuilder();
        var dumps = 0;

        lock (gate)
        {
            foreach (var (chunkTime, flow, data) in recent)
            {
                if (dumps >= MaxDumpsPerDrop) break;
                if ((time - chunkTime).TotalMilliseconds is < -300 or > KeepMilliseconds) continue;

                for (var i = 0; i + 1 < data.Length && dumps < MaxDumpsPerDrop; i++)
                {
                    var asInt = i + 4 <= data.Length && BitConverter.ToInt32(data, i) == drop;
                    var asShort = drop <= short.MaxValue && i + 4 <= data.Length
                        && BitConverter.ToInt16(data, i) == drop
                        && BitConverter.ToUInt16(data, i + 2) is >= 1 and <= 20;
                    if (!asInt && !asShort) continue;

                    dumps++;
                    text.AppendLine($"--- value {drop} found as {(asInt ? "int32" : "int16")} at +{i} in a chunk of {data.Length} bytes, " +
                                    $"{(time - chunkTime).TotalMilliseconds:0} ms before the HP drop, from {new System.Net.IPAddress(flow.RemoteIp)}:{flow.RemotePort}");
                    AppendHex(text, data, Math.Max(0, i - 48), Math.Min(data.Length, i + 40), i);
                }
            }
        }

        if (dumps == 0)
        {
            text.AppendLine($"--- HP dropped by {drop} but that number was not found in the last {KeepMilliseconds} ms of incoming data");
        }

        Write($"=== {DateTime.Now:HH:mm:ss.fff}  HP dropped by {drop}\n{text}\n");
    }

    static void AppendHex(StringBuilder sb, byte[] data, int from, int to, int mark)
    {
        for (var row = from; row < to; row += 16)
        {
            sb.Append($"  +{row,4}: ");
            for (var j = row; j < row + 16 && j < to; j++)
                sb.Append(j == mark ? $"[{data[j]:X2}]" : $" {data[j]:X2} ");
            sb.AppendLine();
        }
    }

    void Write(string text)
    {
        try
        {
            AppPaths.Ensure();
            File.AppendAllText(FilePath, text);
            written += text.Length;
        }
        catch (Exception ex)
        {
            AppLog.Error("Could not write the packet debug log", ex);
        }
    }

    public void Clear()
    {
        lock (gate)
        {
            recent.Clear();
            bufferedBytes = 0;
        }
        try { File.Delete(FilePath); } catch { /* ignore */ }
        written = 0;
    }
}
