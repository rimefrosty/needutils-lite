namespace RimeToolsNext.Core;

internal readonly record struct Vitals(uint Hp, uint MaxHp, uint Sp, uint MaxSp)
{
    public bool IsSane =>
        MaxHp > 0 && MaxHp <= 100_000_000 && Hp <= MaxHp && MaxSp <= 10_000_000 && Sp <= MaxSp;

    public int HpPercent => MaxHp == 0 ? 0 : (int)(Hp * 100UL / MaxHp);
    public int SpPercent => MaxSp == 0 ? 0 : (int)(Sp * 100UL / MaxSp);
}

/// <summary>Character details read from memory. Each field is null when it was not calibrated or can't be read.</summary>
internal readonly record struct CharacterInfo(uint? Job, string? Guild);

/// <summary>A game process plus the resolved addresses for one character's data.</summary>
internal sealed class ClientSession
{
    public const int StatusSlots = 100;

    public GameProcess Game { get; }
    public ClientDefinition Definition { get; }
    public long HpAddress { get; }
    public long NameAddress { get; }
    public long StatusAddress { get; }
    public long? GuildAddress { get; }

    public ClientSession(GameProcess game, ClientDefinition definition)
    {
        Game = game;
        Definition = definition;
        var baseAddress = definition.ModuleRelative ? game.ModuleBase : 0;
        HpAddress = baseAddress + definition.HpAddress;
        NameAddress = baseAddress + definition.NameAddress;
        StatusAddress = HpAddress + definition.StatusOffset;
        GuildAddress = definition.GuildAddress is { } guild ? baseAddress + guild : (long?)null;
    }

    /// <summary>HP, MaxHP, SP, MaxSP are four consecutive dwords.</summary>
    public Vitals? ReadVitals()
    {
        var v = Game.ReadUInts(HpAddress, 4);
        return v == null ? null : new Vitals(v[0], v[1], v[2], v[3]);
    }

    public uint[]? ReadStatuses() => Game.ReadUInts(StatusAddress, StatusSlots);

    /// <summary>Reads a value at its calibrated offset from the HP block, at its calibrated width.</summary>
    uint? ReadValue(ValueRef? r)
    {
        if (r == null) return null;
        var buffer = new byte[4];
        if (!Game.TryRead(HpAddress + r.Offset, buffer, r.Size, out _)) return null;
        return r.Size == 2 ? BitConverter.ToUInt16(buffer, 0) : BitConverter.ToUInt32(buffer, 0);
    }

    /// <summary>Reads a zero-terminated text field. Guild names are Korean (CP949), so they are decoded with that.</summary>
    string? ReadText(long? address)
    {
        if (address == null) return null;
        var buffer = new byte[32];
        if (!Game.TryRead(address.Value, buffer, buffer.Length, out _)) return null;
        var end = Array.IndexOf(buffer, (byte)0);
        var text = KoreanText.GetString(buffer, 0, end < 0 ? buffer.Length : end).Trim();
        return text.Length == 0 ? null : text;
    }

    static readonly System.Text.Encoding KoreanText = RegisterKorean();

    static System.Text.Encoding RegisterKorean()
    {
        System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);
        return System.Text.Encoding.GetEncoding(949);
    }

    /// <summary>Reads the calibrated character details (class and guild). Cheap: a few small reads.</summary>
    public CharacterInfo ReadInfo() => new(ReadValue(Definition.Job), ReadText(GuildAddress));

    public string? ReadName() => Game.ReadAnsi(NameAddress, 24);

    public bool Validate(out string detail)
    {
        var v = ReadVitals();
        if (v == null) { detail = "HP block is not readable"; return false; }
        if (!v.Value.IsSane) { detail = "HP/SP values are not plausible"; return false; }
        var name = ReadName();
        if (string.IsNullOrEmpty(name)) { detail = "character name is not readable"; return false; }
        detail = $"{name} — HP {v.Value.Hp}/{v.Value.MaxHp}, SP {v.Value.Sp}/{v.Value.MaxSp}";
        return true;
    }
}

internal static class ClientResolver
{
    /// <summary>
    /// Finds working addresses for a process: saved/imported definitions first, then the built-in known
    /// address list. Anything that validates is saved for next time. Returns null if calibration is needed.
    /// </summary>
    public static ClientSession? Resolve(GameProcess game, ClientStore store, out string how)
    {
        foreach (var def in store.ForProcess(game.Name))
        {
            var session = new ClientSession(game, def);
            if (session.Validate(out _))
            {
                how = def.Source;
                return session;
            }
        }

        foreach (var (hp, name) in KnownClients.Pairs)
        {
            var def = new ClientDefinition
            {
                ProcessName = game.Name,
                ModuleRelative = false,
                HpAddress = hp,
                NameAddress = name,
                Source = "known address",
            };
            var session = new ClientSession(game, def);
            if (!session.Validate(out _)) continue;

            store.Upsert(def);
            how = "known address";
            return session;
        }

        how = "";
        return null;
    }
}
