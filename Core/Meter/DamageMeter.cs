namespace RimeToolsNext.Core.Meter;

internal sealed record MeterView(
    bool HasSession,
    bool Capturing,
    bool Learning,
    uint MyId,
    string Status,
    string Diagnostics,
    string CharacterName,
    FightSnapshot? Current,
    IReadOnlyList<FightSnapshot> History);

/// <summary>
/// Personal damage meter: listens to the game's network traffic, recognises damage packets and keeps only
/// the ones dealt by your own character.
/// </summary>
internal sealed class DamageMeter : IDisposable
{
    readonly object gate = new();
    readonly SelfIdentifier identifier = new();
    readonly FightTracker tracker = new();
    readonly PacketDebugLog debug = new();
    readonly OutgoingTrace outgoing = new();
    /// <summary>Hits seen while the player is still unidentified, so they are not lost once the id is known.</summary>
    readonly List<DamageEvent> pending = new();

    DamageParser? parser;
    IPacketCapture? capture;
    ClientSession? session;
    string characterName = "";
    string? lastError;
    volatile bool learning;
    Thread? learnThread;
    volatile uint myId;

    public MeterSettings Settings { get; } = MeterSettings.Load();

    public DamageMeter()
    {
        debug.Enabled = Settings.DebugLog;
        identifier.Learned += OnLearned;
    }

    /// <summary>Writes raw packet bytes around each HP drop to packet-debug.txt.</summary>
    public bool DebugLogging
    {
        get => debug.Enabled;
        set
        {
            debug.Enabled = value;
            Settings.DebugLog = value;
            Settings.Save();
        }
    }

    public void ClearDebugLog() => debug.Clear();

    public void Attach(ClientSession newSession)
    {
        Stop();
        session = newSession;
        characterName = newSession.ReadName() ?? "";
        myId = Settings.Ids.TryGetValue(CharacterKey, out var id) ? id : 0;
        lastError = null;
    }

    public void Detach()
    {
        Stop();
        session = null;
    }

    public bool Start(out string error)
    {
        error = "";
        var s = session;
        if (s == null)
        {
            error = "Attach to a game first (top bar).";
            lastError = error;
            return false;
        }
        if (capture != null) return true;

        parser = new DamageParser(PacketSignatures.LoadOrCreate());

        // Windows' own packet monitor sees traffic that raw sockets miss (inbound TCP passes the stack in ways a
        // raw socket does not receive on virtual/offloaded adapters), so it is tried first; a raw socket is the
        // fallback for machines where the monitor is unavailable.
        IPacketCapture c = new EtwCapture(s.Game.Id, OnChunk);
        if (!c.Start(out error))
        {
            c.Dispose();
            c = new RawCapture(s.Game.Id, OnChunk);
            if (!c.Start(out error))
            {
                c.Dispose();
                lastError = error;
                return false;
            }
        }

        lastError = null;
        capture = c;
        identifier.Reset();
        outgoing.Clear();
        lock (gate) pending.Clear();
        if (myId == 0) BeginLearning();
        return true;
    }

    public void Stop()
    {
        learning = false;
        learnThread?.Join(300);
        learnThread = null;

        var c = capture;
        capture = null;
        c?.Dispose();
        parser = null;
        outgoing.Clear();
        lock (gate) pending.Clear();
    }

    public void SetMyId(uint id)
    {
        learning = false;
        myId = id;
        lock (gate) pending.Clear();
        Settings.Ids[CharacterKey] = id;
        Settings.Save();
    }

    public void ForgetMyId()
    {
        myId = 0;
        lock (gate) pending.Clear();
        outgoing.Clear();
        Settings.Ids.Remove(CharacterKey);
        Settings.Save();
        identifier.Reset();
        if (capture != null && !learning) BeginLearning();
    }

    public void Reset()
    {
        lock (gate) tracker.Reset();
    }

    public MeterView GetView(bool detailed = false)
    {
        (FightSnapshot? Current, IReadOnlyList<FightSnapshot> History) view;
        lock (gate)
        {
            tracker.IdleSeconds = Settings.IdleSeconds;
            view = tracker.View(DateTime.UtcNow);
        }

        var c = capture;
        var p = parser;
        var diagnostics = c == null || p == null || !detailed
            ? ""
            : $"engine: {c.Engine}\nnetwork: {c.RawPackets:N0} packets seen ({c.TcpPackets:N0} TCP), {c.Segments:N0} from the game ({c.Bytes / 1024:N0} KB)\n" +
              $"game connections: {c.ConnectionText}\n{c.ServerTraffic}\nbusiest: {c.FlowSummary()}\nrecognised: {p.MatchSummary()}" +
              (myId == 0 ? $"\nlearning: {identifier.Summary}" : "");

        string status;
        if (session == null) status = "Attach to a game first (top bar).";
        else if (c == null) status = lastError ?? "Ready. Press Start capture.";
        else if (myId == 0) status = "Capturing — learning your character ID: hit a monster (or let one hit you).";
        else status = $"Capturing for ID {myId}. {c.Status}";

        return new MeterView(session != null, c != null, learning, myId, status, diagnostics, characterName, view.Current, view.History);
    }

    string CharacterKey => string.IsNullOrEmpty(characterName) ? "default" : characterName;

    void OnChunk(FlowKey flow, bool fromServer, byte[] data, int offset, int count, bool continuous)
    {
        // What the game sends names the actors the player asked to act on; that is how the player is found.
        if (!fromServer)
        {
            outgoing.Add(data, offset, count);
            return;
        }

        var p = parser;
        if (p == null) return;

        debug.Record(flow, data, offset, count);
        var id = myId;
        p.Feed(flow, data, offset, count, continuous, id != 0 ? id : null, OnEvent);
    }

    void OnEvent(DamageEvent e)
    {
        if (myId == 0)
        {
            identifier.OnEvent(e, e.Damage > 0 && outgoing.Mentions(e.Target, e.Time));

            // Learning can happen inside the call above; if it did, keep this hit instead of buffering it.
            if (myId == 0)
            {
                Remember(e);
                return;
            }
        }

        // A batch parsed before the id was known also holds other actors' hits, so filter by id here.
        if (e.Source == myId)
        {
            lock (gate) Track(e);
        }
        else if (e.Target == myId)
        {
            lock (gate) TrackTaken(e);
        }
    }

    /// <summary>Adds damage the player took to the current fight. Callers hold <see cref="gate"/>.</summary>
    void TrackTaken(DamageEvent e)
    {
        tracker.IdleSeconds = Settings.IdleSeconds;
        tracker.MultiplyByHits = Settings.MultiplyByHits;
        tracker.AddTaken(e);
    }

    void OnLearned(uint id)
    {
        lock (gate)
        {
            if (myId != 0) return;
            myId = id;
            learning = false;

            // The hits that identified us are already in the buffer, so the fight starts from the first one.
            foreach (var e in pending.Where(p => p.Source == id || p.Target == id).OrderBy(p => p.Time))
            {
                if (e.Source == id) Track(e);
                else TrackTaken(e);
            }
            pending.Clear();
        }

        Settings.Ids[CharacterKey] = id;
        Settings.Save();
        AppLog.Info($"Damage meter: identified your character as ID {id}");
    }

    void Remember(DamageEvent e)
    {
        lock (gate)
        {
            pending.Add(e);
            var cutoff = e.Time.AddSeconds(-10);
            pending.RemoveAll(p => p.Time < cutoff);
            if (pending.Count > 200) pending.RemoveRange(0, pending.Count - 200);
        }
    }

    /// <summary>Adds a hit of the player to the current fight. Callers hold <see cref="gate"/>.</summary>
    void Track(DamageEvent e)
    {
        tracker.IdleSeconds = Settings.IdleSeconds;
        tracker.MultiplyByHits = Settings.MultiplyByHits;
        tracker.Add(e);
    }

    /// <summary>Watches HP closely so that hits taken can be matched to damage packets.</summary>
    void BeginLearning()
    {
        var s = session;
        if (s == null) return;

        learning = true;
        learnThread = new Thread(() =>
        {
            uint previous = 0;
            var have = false;
            while (learning)
            {
                var v = s.ReadVitals();
                if (v is { } vitals && vitals.IsSane)
                {
                    if (have && vitals.Hp < previous)
                    {
                        var now = DateTime.UtcNow;
                        var drop = previous - vitals.Hp;
                        identifier.OnHpDrop(now, drop);
                        debug.OnHpDrop(now, drop);
                    }
                    previous = vitals.Hp;
                    have = true;
                }
                Thread.Sleep(40);
            }
        })
        { IsBackground = true, Name = "RimeTools id learning" };
        learnThread.Start();
    }

    public void Dispose() => Stop();
}
