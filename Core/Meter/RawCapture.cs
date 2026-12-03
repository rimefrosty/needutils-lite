using System.Net;
using System.Net.Sockets;

namespace RimeToolsNext.Core.Meter;

internal readonly record struct FlowKey(uint RemoteIp, int RemotePort, int LocalPort);

/// <param name="fromServer">True for data the game received; false for data the game sent.</param>
/// <param name="continuous">True when this data directly follows the previous data of the same flow.</param>
internal delegate void ChunkHandler(FlowKey flow, bool fromServer, byte[] data, int offset, int count, bool continuous);

/// <summary>
/// Passively watches the game's incoming TCP traffic using a Windows raw socket (needs administrator rights,
/// no driver to install). It only listens: nothing is sent, and the game process is never touched.
/// </summary>
internal sealed class RawCapture : IPacketCapture
{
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
    readonly Dictionary<uint, Socket> sockets = new();
    readonly List<Thread> threads = new();

    volatile HashSet<(uint, int)> remotes = new();
    volatile HashSet<int> localPorts = new();
    volatile HashSet<uint> remoteIps = new();
    volatile string lastFromServer = "nothing yet";
    long fromServer, toServer;
    volatile string connectionText = "none yet";
    long rawPackets, tcpPackets;
    volatile bool running;
    Thread? maintenance;
    long segments, bytes;

    public RawCapture(int pid, ChunkHandler onChunk)
    {
        this.pid = pid;
        this.onChunk = onChunk;
    }

    public string Engine => "raw socket";
    public long Segments => Interlocked.Read(ref segments);
    public long Bytes => Interlocked.Read(ref bytes);
    public long RawPackets => Interlocked.Read(ref rawPackets);
    public long TcpPackets => Interlocked.Read(ref tcpPackets);
    public string ConnectionText => connectionText;

    /// <summary>Direction check: do packets from / to the game server's IP reach the capture at all?</summary>
    public string ServerTraffic =>
        $"from the game server IP: {Interlocked.Read(ref fromServer):N0}, to it: {Interlocked.Read(ref toServer):N0}, last from server: {lastFromServer}";
    /// <summary>The busiest incoming connections, e.g. "203.0.113.5:6900 412 KB". Helps confirm the map server is being seen.</summary>
    public string FlowSummary()
    {
        lock (gate)
        {
            if (flowBytes.Count == 0) return "none yet";
            return string.Join(", ", flowBytes.OrderByDescending(f => f.Value).Take(3)
                .Select(f => $"{new IPAddress(f.Key.RemoteIp)}:{f.Key.RemotePort} {f.Value / 1024:N0} KB"));
        }
    }
    public string Status { get; private set; } = "Starting…";

    public bool Start(out string error)
    {
        error = "";
        running = true;

        var openError = RefreshConnections();
        if (sockets.Count == 0)
        {
            if (openError != null)
            {
                error = openError;
                running = false;
                return false;
            }

            // The game has no TCP connection yet. Open one socket anyway so permission problems show up now.
            var fallback = LocalAddresses().FirstOrDefault();
            if (fallback == 0 || !TryOpen(fallback, out error))
            {
                if (fallback == 0) error = "No usable network adapter was found.";
                running = false;
                return false;
            }
        }

        maintenance = new Thread(MaintenanceLoop) { IsBackground = true, Name = "RimeTools capture upkeep" };
        maintenance.Start();
        return true;
    }

    static IEnumerable<uint> LocalAddresses()
    {
        foreach (var address in Dns.GetHostAddresses(Dns.GetHostName()))
        {
            if (address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address)) continue;
            yield return BitConverter.ToUInt32(address.GetAddressBytes(), 0);
        }
    }

    void MaintenanceLoop()
    {
        while (running)
        {
            Thread.Sleep(2000);
            try { RefreshConnections(); }
            catch (Exception ex) { AppLog.Error("Capture upkeep failed", ex); }
        }
    }

    /// <summary>Re-reads the game's connections and opens a socket for any new local address. Returns the last open error, if any.</summary>
    string? RefreshConnections()
    {
        string? error = null;
        var set = new HashSet<(uint, int)>();
        var ips = new HashSet<uint>();
        var ports = new HashSet<int>();
        var text = new List<string>();
        var loopback = 0;

        foreach (var c in TcpTable.EstablishedFor(pid))
        {
            if (c.RemoteIp == 0x0100007F) { loopback++; continue; } // loopback traffic can't be seen this way
            set.Add((c.RemoteIp, c.RemotePort));
            ips.Add(c.RemoteIp);
            ports.Add(c.LocalPort);
            text.Add($"{new IPAddress(c.LocalIp)}:{c.LocalPort} -> {new IPAddress(c.RemoteIp)}:{c.RemotePort}");

            lock (gate)
            {
                if (!sockets.ContainsKey(c.LocalIp) && !TryOpen(c.LocalIp, out var e)) error = e;
            }
        }

        remotes = set;
        remoteIps = ips;
        localPorts = ports;
        connectionText = text.Count > 0
            ? string.Join("; ", text.Take(4))
            : loopback > 0
                ? $"only {loopback} loopback connection(s): the game may be going through a local proxy or booster"
                : "none found for this process";
        lock (gate)
        {
            Status = sockets.Count == 0
                ? "Waiting for the game to connect…"
                : $"Listening on {string.Join(", ", sockets.Keys.Select(k => new IPAddress(k)))} · {set.Count} game connection(s)";
        }
        return error;
    }

    bool TryOpen(uint localIp, out string error)
    {
        error = "";
        Socket? socket = null;
        try
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Raw, ProtocolType.IP);
            socket.Bind(new IPEndPoint(new IPAddress(localIp), 0));
            socket.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.HeaderIncluded, true);
            socket.IOControl(IOControlCode.ReceiveAll, new byte[] { 1, 0, 0, 0 }, new byte[4]);
            socket.ReceiveTimeout = 500;
            socket.ReceiveBufferSize = 1 << 20;
        }
        catch (SocketException ex)
        {
            socket?.Dispose();
            error = ex.SocketErrorCode == SocketError.AccessDenied
                ? "Administrator rights are required to watch network traffic. Restart RimeTools Next as administrator."
                : $"Could not start network capture ({ex.SocketErrorCode}).";
            AppLog.Error(error, ex);
            return false;
        }

        sockets[localIp] = socket;
        var thread = new Thread(() => ReceiveLoop(socket)) { IsBackground = true, Name = "RimeTools capture" };
        threads.Add(thread);
        thread.Start();
        return true;
    }

    void ReceiveLoop(Socket socket)
    {
        var buffer = new byte[65536];
        while (running)
        {
            int n;
            try
            {
                n = socket.Receive(buffer);
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.TimedOut)
            {
                continue;
            }
            catch
            {
                break; // socket closed
            }

            try { HandlePacket(buffer, n); }
            catch (Exception ex) { AppLog.Error("Packet handling failed", ex); }
        }
    }

    void HandlePacket(byte[] buf, int n)
    {
        Interlocked.Increment(ref rawPackets);
        if (n < 40 || (buf[0] >> 4) != 4 || buf[9] != 6) return; // IPv4 + TCP only
        Interlocked.Increment(ref tcpPackets);

        var ihl = (buf[0] & 0x0F) * 4;
        if (ihl < 20 || n < ihl + 20) return;

        var total = (buf[2] << 8) | buf[3];
        if (total == 0 || total > n) total = n; // large-send offload reports 0

        var srcIp = BitConverter.ToUInt32(buf, 12);
        var srcPort = (buf[ihl] << 8) | buf[ihl + 1];
        var dstPort = (buf[ihl + 2] << 8) | buf[ihl + 3];

        var dstIp = BitConverter.ToUInt32(buf, 16);
        var gamePorts = localPorts;
        var gameConnections = remotes;

        // Incoming: server -> one of the game's local ports. Outgoing: the game -> a server it is connected to.
        var incoming = gamePorts.Contains(dstPort) && gameConnections.Contains((srcIp, srcPort));
        var sending = !incoming && gamePorts.Contains(srcPort) && gameConnections.Contains((dstIp, dstPort));
        if (!incoming && !sending) return; // not traffic of the game's connections

        if (incoming)
        {
            Interlocked.Increment(ref fromServer);
            lastFromServer = $"port {srcPort} -> {dstPort}, flags 0x{buf[ihl + 13]:X2}, payload {total - ihl - (buf[ihl + 12] >> 4) * 4} bytes";
        }
        else
        {
            Interlocked.Increment(ref toServer);
        }

        var key = incoming ? new FlowKey(srcIp, srcPort, dstPort) : new FlowKey(dstIp, dstPort, srcPort);
        var flags = buf[ihl + 13];
        if ((flags & 0x02) != 0)
        {
            lock (gate) flows.Remove((key, incoming)); // SYN: a fresh connection
            return;
        }

        var start = ihl + (buf[ihl + 12] >> 4) * 4;
        var length = total - start;
        if (length <= 0) return;

        var seq = ((uint)buf[ihl + 4] << 24) | ((uint)buf[ihl + 5] << 16) | ((uint)buf[ihl + 6] << 8) | buf[ihl + 7];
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
                    // Retransmission or overlap: keep only the part we haven't seen.
                    skip = -diff;
                    if (skip >= length) return;
                    continuous = true;
                }
                else
                {
                    continuous = false; // a segment was lost; don't stitch across the gap
                }
            }
            state.Next = seq + (uint)length;
        }

        onChunk(key, incoming, buf, start + skip, length - skip, continuous);
    }

    public void Dispose()
    {
        running = false;
        List<Socket> toClose;
        lock (gate)
        {
            toClose = sockets.Values.ToList();
            sockets.Clear();
        }
        foreach (var s in toClose)
        {
            try { s.Dispose(); } catch { /* ignore */ }
        }
        foreach (var t in threads.ToList()) t.Join(300);
    }
}
