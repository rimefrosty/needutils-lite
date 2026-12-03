using System.Diagnostics;
using RimeToolsNext.Features;
using RimeToolsNext.Native;

namespace RimeToolsNext.Core;

/// <summary>
/// One worker thread drives every feature. Vitals are read once per tick and shared, instead of each
/// feature running its own polling loop.
/// </summary>
internal sealed class Engine : IDisposable
{
    const int TickMs = 8;

    readonly Thread thread;
    readonly AtkDefFeature atkDef = new();
    readonly SpamFeature spam = new();
    readonly IFeature[] features;
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly TickContext ctx = new();
    readonly object gate = new();   // guards feature state shared between the UI thread and the engine thread

    volatile bool running = true;
    volatile bool enabled;
    volatile ClientSession? session;
    volatile Profile profile = new();

    long nextAlive, nextStatus, nextUi, nextRead;
    Vitals cachedVitals;
    bool toggleWasDown, failureLogged;
    int readFailures;
    IntPtr window;
    uint[]? statuses;

    public event Action<Vitals>? VitalsChanged;
    public event Action<bool>? EnabledChanged;
    public event Action<string>? SessionEnded;

    public Engine()
    {
#if LITE
        features = new IFeature[] { spam, atkDef };   // Lite has no buffs
#else
        features = new IFeature[] { new BuffFeature(), spam, atkDef };
#endif
        NativeMethods.timeBeginPeriod(1);
        thread = new Thread(Run) { IsBackground = true, Name = "RimeTools engine" };
        thread.Start();
    }

    public Profile Profile
    {
        get => profile;
        set => profile = value;
    }

    public bool Enabled => enabled;

    /// <summary>The ATK x DEF mode switcher (for the UI to request a switch and show the current mode).</summary>
    public AtkDefFeature AtkDef => atkDef;

    public void SetSession(ClientSession? value)
    {
        SetEnabled(false);
        lock (gate)
        {
            session = value;
            readFailures = 0;
            failureLogged = false;
            nextAlive = nextStatus = nextUi = nextRead = 0;
            statuses = null;
        }
        window = value?.Game.RefreshWindow() ?? IntPtr.Zero;
    }

    public void SetEnabled(bool value)
    {
        lock (gate)
        {
            if (enabled == value) return;
            enabled = value;
            foreach (var f in features) f.Reset();
        }
        EnabledChanged?.Invoke(value);
    }

    void Run()
    {
        var lastReport = DateTime.MinValue;
        var suppressed = 0;
        while (running)
        {
            try
            {
                Step();
            }
            catch (Exception ex)
            {
                // Log the first error, then at most one line every 30 seconds, so a repeating fault can't flood the log.
                if (DateTime.UtcNow - lastReport > TimeSpan.FromSeconds(30))
                {
                    AppLog.Error($"Engine error (repeated {suppressed} more times since the last report)", ex);
                    lastReport = DateTime.UtcNow;
                    suppressed = 0;
                }
                else
                {
                    suppressed++;
                }
                Thread.Sleep(250);
            }
        }
    }

    void Step()
    {
        var s = session;
        if (s == null) { Thread.Sleep(100); return; }

        var now = clock.ElapsedMilliseconds;

        // A click can be held when an early return below skips the features. Release it here so it never stays down.
        if (spam.Holding) lock (gate) spam.ReleaseIfDue(now);

        if (now >= nextAlive)
        {
            nextAlive = now + 1000;
            if (s.Game.HasExited)
            {
                session = null;
                SetEnabled(false);
                SessionEnded?.Invoke("The game process closed.");
                return;
            }
            window = s.Game.RefreshWindow();
        }

        var p = profile;
        var foreground = NativeMethods.IsProcessForeground(s.Game.Id);

        var toggleDown = p.ToggleKey != Keys.None && NativeMethods.IsKeyDown(p.ToggleKey);
        if (toggleDown && !toggleWasDown && foreground) SetEnabled(!enabled);
        toggleWasDown = toggleDown;

        // Idle (features off): only the 250 ms UI refresh needs vitals, so don't read game memory on every tick.
        if (!enabled && now < nextUi)
        {
            Thread.Sleep(20);
            return;
        }

        // Reading another process's memory is not free and can stall the game, so HP is refreshed every 100 ms
        // (plenty for buffs and the UI) instead of on every 8 ms tick. Key and click timing does not depend on it.
        if (now >= nextRead)
        {
            nextRead = now + 100;
            Vitals? read;
            lock (gate)
            {
                // Checked under the gate: SetSession clears session under the same lock before the GameProcess is disposed.
                if (session != s) return;
                read = s.ReadVitals();
            }
            if (read == null)
            {
                if (++readFailures >= 100 && !failureLogged)
                {
                    failureLogged = true;
                    AppLog.Error("Cannot read the game's memory any more. Re-attach, or recalibrate if the client was updated.");
                }
                Thread.Sleep(20);
                return;
            }
            readFailures = 0;
            cachedVitals = read.Value;
        }
        var vitals = cachedVitals;

        if (now >= nextUi)
        {
            nextUi = now + 250;
            VitalsChanged?.Invoke(vitals);
        }

        if (!enabled) { Thread.Sleep(20); return; }
        if (!vitals.IsSane) { Thread.Sleep(50); return; } // loading screen / map change
        if (p.PauseWhileAlt && NativeMethods.IsKeyDown(Keys.Menu)) { Thread.Sleep(TickMs); return; }
        if (p.Input == InputMode.SendInput && !foreground) { Thread.Sleep(TickMs); return; }

        var fresh = false;
        if (p.Buffs.Enabled && p.Buffs.Rules.Count > 0 && now >= nextStatus)
        {
            nextStatus = now + 150;
            lock (gate)
            {
                if (session != s) return;
                statuses = s.ReadStatuses();
            }
            fresh = statuses != null;
        }

        ctx.Session = s;
        ctx.Profile = p;
        ctx.Vitals = vitals;
        ctx.Now = now;
        ctx.Window = window;
        ctx.GameForeground = foreground;
        ctx.Statuses = statuses;
        ctx.StatusesFresh = fresh;

        lock (gate)
        {
            // Checked under the gate, so a Stop (SetEnabled) cannot be overtaken by a tick that starts afterwards.
            if (enabled)
            {
                foreach (var f in features) f.Tick(ctx);
            }
        }

        Thread.Sleep(TickMs);
    }

    public void Dispose()
    {
        SetEnabled(false);          // Reset releases any held click
        lock (gate) session = null; // no memory read can start after this point
        running = false;
        thread.Join(500);           // bounded: the thread is a background thread, so exit never waits on it
        NativeMethods.timeEndPeriod(1);
    }
}
