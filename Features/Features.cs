using RimeToolsNext.Core;
using RimeToolsNext.Native;

namespace RimeToolsNext.Features;

internal sealed class TickContext
{
    public ClientSession Session = null!;
    public Profile Profile = null!;
    public Vitals Vitals;
    public long Now;
    public IntPtr Window;
    public bool GameForeground;
    public uint[]? Statuses;
    public bool StatusesFresh;

    public void Tap(Keys key) => InputSender.TapKey(Window, key, Profile.Input);
}

internal interface IFeature
{
    void Tick(TickContext c);
    void Reset();
}

/// <summary>Keeps buffs up and reacts to bad statuses, driven by the client's status-effect array.</summary>
internal sealed class BuffFeature : IFeature
{
    const uint MinHp = 20;

    readonly HashSet<uint> active = new();
    BuffRule[] rules = Array.Empty<BuffRule>();
    long[] due = Array.Empty<long>();
    bool haveStatuses;

    public void Reset()
    {
        active.Clear();
        haveStatuses = false;
        due = Array.Empty<long>();
    }

    public void Tick(TickContext c)
    {
        var b = c.Profile.Buffs;
        if (!b.Enabled) return;

        if (c.StatusesFresh && c.Statuses != null)
        {
            active.Clear();
            foreach (var s in c.Statuses) active.Add(s);
            rules = b.Rules.ToArray();
            if (due.Length != rules.Length) due = new long[rules.Length];
            haveStatuses = true;
        }

        if (!haveStatuses || c.Vitals.Hp < MinHp) return;

        for (var i = 0; i < rules.Length; i++)
        {
            var rule = rules[i];
            if (rule.Key == Keys.None) continue;

            var present = active.Contains(rule.StatusId);
            var needed = rule.Mode == RuleMode.KeepActive ? !present : present;
            if (!needed || c.Now < due[i]) continue;

            c.Tap(rule.Key);
            due[i] = c.Now + Math.Max(b.RetryMs, 100);
            return; // one key per tick so item/skill delays are respected
        }
    }
}

/// <summary>While a configured key is physically held in the game window, repeats it (and optionally clicks).</summary>
internal sealed class SpamFeature : IFeature
{
    /// <summary>
    /// How long the left button stays down. Clients sample the mouse once per frame, so a down/up pair a few
    /// microseconds apart can fall entirely between two samples and never register as a click.
    /// </summary>
    const int ClickHoldMs = 40;

    long[] due = Array.Empty<long>();
    volatile bool holding;     // read by the engine without the gate, so it is volatile
    long releaseAt;
    long nextNotice;
    SpamEntry[] snapshot = Array.Empty<SpamEntry>();   // reused while the profile's list is unchanged

    /// <summary>True while a click is down and waiting for its release time.</summary>
    public bool Holding => holding;

    public void Tick(TickContext c)
    {
        // Always finish a click that is still held, even if the key was released in the meantime.
        if (holding && c.Now >= releaseAt) Release();

        var s = c.Profile.Spam;
        if (!s.Enabled || !c.GameForeground) return;

        var list = s.Entries;
        if (!SameAs(snapshot, list)) snapshot = list.ToArray();
        var entries = snapshot;
        if (due.Length != entries.Length) due = new long[entries.Length];

        for (var i = 0; i < entries.Length; i++)
        {
            var e = entries[i];
            if (e.Key == Keys.None || !e.Enabled || c.Now < due[i]) continue;

            if (!NativeMethods.IsKeyDown(e.Key)) continue;

            InputSender.TapKeyWithModifier(c.Window, e.Key, e.Modifier, c.Profile.Input);

            if (e.Click)
            {
                if (!holding && TryClick(c)) holding = true;
            }

            // A click occupies the button for ClickHoldMs, so pace the next key + click to it and keep them paired.
            var delay = e.DelayMs > 0 ? e.DelayMs : s.DelayMs;
            var gap = e.Click ? Math.Max(delay, ClickHoldMs + 10) : delay;
            due[i] = c.Now + Math.Max(gap, 10);
        }
    }

    /// <summary>Called by the engine on every early return, so a held click is still released on time.</summary>
    public void ReleaseIfDue(long now)
    {
        if (holding && now >= releaseAt) Release();
    }

    /// <summary>True when the snapshot already holds exactly the same entries in the same order.</summary>
    static bool SameAs(SpamEntry[] snapshot, IList<SpamEntry> list)
    {
        if (snapshot.Length != list.Count) return false;
        for (var i = 0; i < snapshot.Length; i++)
            if (!ReferenceEquals(snapshot[i], list[i])) return false;
        return true;
    }

    public void Reset()
    {
        due = Array.Empty<long>();
        nextNotice = 0;
        Release();
    }

    bool TryClick(TickContext c)
    {
        if (InputSender.MouseDown(c.Window))
        {
            releaseAt = c.Now + ClickHoldMs;
            return true;
        }

        // Nothing was injected: post the messages instead (harmless, most clients ignore them) and say why.
        InputSender.PostClick(c.Window);
        Notice(c, "Key spam: the left click was not delivered. Keep the mouse cursor over the game window; " +
                  "if the game runs as administrator, run Need Utils as administrator too.");
        return false;
    }

    void Release()
    {
        if (!holding) return; // never send an unmatched button-up
        InputSender.MouseUp();
        holding = false;
        releaseAt = 0;
    }

    void Notice(TickContext c, string message)
    {
        if (c.Now < nextNotice) return;
        nextNotice = c.Now + 5000;
        AppLog.Error(message);
    }
}

/// <summary>
/// Two equipment/macro modes (ATK and DEF). A hotkey, or the buttons on the ATK x DEF page, switches mode and
/// presses that mode's keys in order, one every <c>DelayMs</c>, without ever blocking the engine loop.
/// </summary>
internal sealed class AtkDefFeature : IFeature
{
    readonly Queue<Keys> pending = new();
    int requested;
    long nextKey;
    bool primed;
    volatile bool resetRequested;
    bool atkWasDown, defWasDown, toggleWasDown;
    volatile AtkDefMode current = AtkDefMode.None;

    public AtkDefMode Current => current;

    /// <summary>Raised (on the engine thread) whenever a switch starts.</summary>
    public event Action<AtkDefMode>? ModeChanged;

    /// <summary>Asks for a switch from the UI. Picked up on the next engine tick.</summary>
    public void Request(AtkDefMode mode) => Interlocked.Exchange(ref requested, (int)mode);

    /// <summary>Called from the UI thread; the queue itself is only ever touched by the engine thread.</summary>
    public void Reset()
    {
        Interlocked.Exchange(ref requested, 0);
        resetRequested = true;
    }

    public void Tick(TickContext c)
    {
        if (resetRequested)
        {
            resetRequested = false;
            pending.Clear();
            primed = false;
        }

        var s = c.Profile.AtkDef;
        if (!s.Enabled)
        {
            pending.Clear();
            return;
        }

        // After (re)starting, remember which hotkeys are already held so they don't count as a fresh press.
        if (!primed)
        {
            atkWasDown = IsDown(s.AtkHotkey);
            defWasDown = IsDown(s.DefHotkey);
            toggleWasDown = IsDown(s.ToggleHotkey);
            primed = true;
        }

        var atk = Edge(s.AtkHotkey, ref atkWasDown, c.GameForeground);
        var def = Edge(s.DefHotkey, ref defWasDown, c.GameForeground);
        var toggle = Edge(s.ToggleHotkey, ref toggleWasDown, c.GameForeground);
        var fromUi = (AtkDefMode)Interlocked.Exchange(ref requested, 0);

        var target = AtkDefMode.None;
        if (fromUi != AtkDefMode.None) target = fromUi;
        else if (atk) target = AtkDefMode.Atk;
        else if (def) target = AtkDefMode.Def;
        else if (toggle) target = current == AtkDefMode.Atk ? AtkDefMode.Def : AtkDefMode.Atk;

        // Ignore a repeat of the mode whose keys are still being pressed.
        if (target != AtkDefMode.None && !(target == current && pending.Count > 0))
            Begin(target, s, c.Now);

        if (pending.Count > 0 && c.Now >= nextKey)
        {
            c.Tap(pending.Dequeue());
            nextKey = c.Now + Math.Max(s.DelayMs, 10);
        }
    }

    void Begin(AtkDefMode mode, AtkDefSettings s, long now)
    {
        pending.Clear();
        var keys = mode == AtkDefMode.Atk ? s.AtkKeys : s.DefKeys;
        foreach (var k in keys.ToArray())
        {
            if (k.Key != Keys.None) pending.Enqueue(k.Key);
        }

        nextKey = now;
        current = mode;
        ModeChanged?.Invoke(mode);
    }

    static bool IsDown(Keys key) => key != Keys.None && NativeMethods.IsKeyDown(key);

    static bool Edge(Keys key, ref bool wasDown, bool gameForeground)
    {
        if (key == Keys.None)
        {
            wasDown = false;
            return false;
        }

        var down = NativeMethods.IsKeyDown(key);
        var pressed = down && !wasDown && gameForeground;
        wasDown = down;
        return pressed;
    }
}
