using System.Net;
using Microsoft.Diagnostics.Tracing;
using Microsoft.Diagnostics.Tracing.Session;

namespace RimeToolsNext.Core.Meter;

/// <summary>
/// Reads the game's TCP traffic from Windows' in-box packet capture (the same NDIS provider Packet Monitor uses).
/// Unlike a raw socket this sees packets that the TCP stack offloads or that a virtual adapter coalesces, which
/// is why it is the preferred engine. Nothing is sent and the game process is never touched.
/// </summary>
internal sealed class EtwCapture : IPacketCapture
{
    static readonly Guid Provider = new("2ed6006e-4729-4609-b423-3ee7bcd678ef"); // Microsoft-Windows-NDIS-PacketCapture
    const int PacketEventId = 1001;

    sealed class FlowState
    {
        public bool Init;
        public uint Next;
    }

    readonly int pid;
    readonly ChunkHandler onChunk;
    readonly object gate = new();
    readonly Dictionary<(FlowKey Flow, bool FromServer), FlowState> flows = new();
    readonly Dictionary<FlowKey, long> flowBytes = new();

    volatile HashSet<(uint, int)> remotes = new();
    volatile HashSet<int> localPorts = new();
    volatile string lastFromServer = "nothing yet";
    volatile string connectionText = "none yet";
    volatile string status = "Starting…";
    long fromServer, toServer;
    long rawPackets, tcpPackets;
    long segments, bytes;
    volatile bool running;

    TraceEventSession? session;
    Thread? processor;
    Thread? maintenance;

    public EtwCapture(int pid, ChunkHandler onChunk)
    {
        this.pid = pid;
        this.onChunk = onChunk;
    }

    public string Engine => "Windows Packet Monitor (ETW)";
    public long Segments => Interlocked.Read(ref segments);
    public long Bytes => Interlocked.Read(ref bytes);
    public long RawPackets => Interlocked.Read(ref rawPackets);
    public long TcpPackets => Interlocked.Read(ref tcpPackets);
    public string ConnectionText => connectionText;
    public string Status => status;

    public string ServerTraffic =>
        $"from the game server IP: {Interlocked.Read(ref fromServer):N0}, to it: {Interlocked.Read(ref toServer):N0}, last from server: {lastFromServer}";

    public string FlowSummary()
    {
        lock (gate)
        {
            if (flowBytes.Count == 0) return "none yet";
            return string.Join(", ", flowBytes.OrderByDescending(f => f.Value).Take(3)
                .Select(f => $"{new IPAddress(f.Key.RemoteIp)}:{f.Key.RemotePort} {f.Value / 1024:N0} KB"));
        }
    }

    public bool Start(out string error)
    {
        error = "";
        try { RefreshConnections(); }
        catch (Exception ex) { AppLog.Error("Could not read the game's connections", ex); }

        try
        {
            var name = "RimeToolsMeter-" + Guid.NewGuid().ToString("N")[..8];
            session = new TraceEventSession(name) { StopOnDispose = true };
            session.EnableProvider(Provider, TraceEventLevel.Verbose, ulong.MaxValue);
            session.Source.Dynamic.All += OnEvent;

            running = true;
            processor = new Thread(() =>
            {
                try { session.Source.Process(); }
                catch (Exception ex) { AppLog.Error("Packet monitor stopped", ex); }
            })
            { IsBackground = true, Name = "RimeTools packet monitor" };
            processor.Start();

            maintenance = new Thread(MaintenanceLoop) { IsBackground = true, Name = "RimeTools packet monitor upkeep" };
            maintenance.Start();

            lock (gate) status = "Listening with Windows Packet Monitor";
            return true;
        }
        catch (Exception ex)
        {
            running = false;
            try { session?.Dispose(); } catch { /* ignore */ }
            session = null;
            error = ex is UnauthorizedAccessException
                ? "Administrator rights are required to capture network traffic. Restart RimeTools Next as administrator."
                : $"Could not start the packet monitor ({ex.Message}).";
            AppLog.Error(error, ex);
            return false;
        }
    }

    void MaintenanceLoop()
    {
        while (running)
        {
            Thread.Sleep(2000);
            try { RefreshConnections(); }
            catch (Exception ex) { AppLog.Error("Packet monitor upkeep failed", ex); }
        }
    }

    void RefreshConnections()
    {
        var set = new HashSet<(uint, int)>();
        var ports = new HashSet<int>();
        var text = new List<string>();
        var loopback = 0;

        foreach (var c in TcpTable.EstablishedFor(pid))
        {
            if (c.RemoteIp == 0x0100007F) { loopback++; continue; }
            set.Add((c.RemoteIp, c.RemotePort));
            ports.Add(c.LocalPort);
            text.Add($"{new IPAddress(c.LocalIp)}:{c.LocalPort} -> {new IPAddress(c.RemoteIp)}:{c.RemotePort}");
        }

        remotes = set;
        localPorts = ports;
        connectionText = text.Count > 0
            ? string.Join("; ", text.Take(4))
            : loopback > 0
                ? $"only {loopback} loopback connection(s): the game may be going through a local proxy or booster"
                : "none found for this process";

        lock (gate)
        {
            status = set.Count == 0
                ? "Waiting for the game to connect…"
                : $"Listening to {set.Count} game connection(s)";
        }
    }

    void OnEvent(TraceEvent e)
    {
        if (!running || (int)e.ID != PacketEventId) return;

        byte[]? frame;
        try { frame = e.PayloadByName("Fragment") as byte[]; }
        catch { return; }

        if (frame == null || frame.Length < 20) return;
        Interlocked.Increment(ref rawPackets);

        try { HandleFrame(frame); }
        catch (Exception ex) { AppLog.Error("Packet handling failed", ex); }
    }

    void HandleFrame(byte[] frame)
    {
        // Packets are Ethernet frames (some stack layers hand over bare IPv4).
        var ip = 0;
        if (frame.Length >= 14 && frame[12] == 0x08 && frame[13] == 0x00) ip = 14;
        else if ((frame[0] >> 4) != 4) return;

        if (frame.Length < ip + 20 || (frame[ip] >> 4) != 4 || frame[ip + 9] != 6) return; // IPv4 + TCP only
        Interlocked.Increment(ref tcpPackets);

        var ihl = (frame[ip] & 0x0F) * 4;
        if (ihl < 20 || frame.Length < ip + ihl + 20) return;

        var total = (frame[ip + 2] << 8) | frame[ip + 3];
        if (total == 0 || total > frame.Length - ip) total = frame.Length - ip; // truncated by the provider

        var srcIp = BitConverter.ToUInt32(frame, ip + 12);
        var dstIp = BitConverter.ToUInt32(frame, ip + 16);
        var tcp = ip + ihl;
        var srcPort = (frame[tcp] << 8) | frame[tcp + 1];
        var dstPort = (frame[tcp + 2] << 8) | frame[tcp + 3];

        var gamePorts = localPorts;
        var gameConnections = remotes;
        var incoming = gamePorts.Contains(dstPort) && gameConnections.Contains((srcIp, srcPort));
        var sending = !incoming && gamePorts.Contains(srcPort) && gameConnections.Contains((dstIp, dstPort));
        if (!incoming && !sending) return; // not traffic of the game's connections

        if (incoming)
        {
            Interlocked.Increment(ref fromServer);
            lastFromServer = $"port {srcPort} -> {dstPort}, flags 0x{frame[tcp + 13]:X2}, payload {total - ihl - (frame[tcp + 12] >> 4) * 4} bytes";
        }
        else
        {
            Interlocked.Increment(ref toServer);
        }

        var key = incoming ? new FlowKey(srcIp, srcPort, dstPort) : new FlowKey(dstIp, dstPort, srcPort);
        var flags = frame[tcp + 13];
        if ((flags & 0x02) != 0)
        {
            lock (gate) flows.Remove((key, incoming)); // SYN: a fresh connection
            return;
        }

        var start = tcp + (frame[tcp + 12] >> 4) * 4;
        var length = total - ihl - (frame[tcp + 12] >> 4) * 4;
        if (length <= 0) return;

        var seq = ((uint)frame[tcp + 4] << 24) | ((uint)frame[tcp + 5] << 16) | ((uint)frame[tcp + 6] << 8) | frame[tcp + 7];
        Interlocked.Increment(ref segments);
        Interlocked.Add(ref bytes, length);
        lock (gate) flowBytes[key] = flowBytes.GetValueOrDefault(key) + length;

        bool continuous;
        var skip = 0;
        lock (gate)
        {
            if (!flows.TryGetValue((key, incoming), out var state))
            {
                state = new FlowState();
                flows[(key, incoming)] = state;
            }

            if (!state.Init)
            {
                state.Init = true;
                continuous = false;
            }
            else
            {
                var diff = (int)(seq - state.Next);
                if (diff == 0)
                {
                    continuous = true;
                }
                else if (diff < 0)
                {
                    // The provider logs every packet at several stack layers, so copies arrive here too.
                    skip = -diff;
                    if (skip >= length) return;
                    continuous = true;
                }
                else
                {
                    continuous = false; // a packet was lost; don't stitch across the gap
                }
            }
            state.Next = seq + (uint)length;
        }

        onChunk(key, incoming, frame, start + skip, length - skip, continuous);
    }

    public void Dispose()
    {
        running = false;
        try { session?.Stop(); } catch { /* ignore */ }
        try { session?.Dispose(); } catch { /* ignore */ }
        session = null;

        processor?.Join(1000);
        maintenance?.Join(300);
        processor = null;
        maintenance = null;
    }
}
