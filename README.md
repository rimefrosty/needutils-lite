# Need Utils

A Windows helper for the NEEDRO Ragnarok Online client, written in C# / .NET 8 (WinForms).

It comes in two builds from the same source:

- **Need Utils** (`RimeToolsNext.csproj`): buffs and status rules, key spam, ATK x DEF, a damage meter, items and monster drops.
- **Need Utils Lite** (`NeedUtilsLite\NeedUtilsLite.csproj`): key spam, ATK x DEF, items and drops, client add-ons (NeedHud and the cast range circle), game launch buttons, and update checks. No buffs or damage meter.

It is **read-only**: it never writes to or injects into the game process. Everything is local, stored in `%APPDATA%\SpeedUtils`.

## Build

Requirements: Windows and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (or Visual Studio 2022 17.8+).

```
dotnet publish RimeToolsNext.csproj -c Release
dotnet publish NeedUtilsLite\NeedUtilsLite.csproj -c Release
```

Each publishes a single self-contained exe under `bin\Release\net8.0-windows\win-x64\publish\`.

Lite embeds `Mods\NeedHud.asi`, `Mods\NeedMapOverlay.asi`, `Mods\NeedCmd.asi`, their `.ini` defaults, and `Mods\ddraw.dll` when present. See `Mods\README.txt`.

## Using it

1. Start the game and log in with a character.
2. Open Need Utils, pick the game process, and press **Attach**. Saved clients and a built-in list of common addresses are tried automatically.
3. If the client isn't recognised, press **Calibrate**. Enter your HP, Max HP, SP and Max SP from the game's status window and press **Scan**. If several results appear, use a potion so the values change, enter the new numbers, and press **Narrow**. Then enter your character name and press **Find name**. Optionally, with a buff active, press **Find status buffer** (needed only for the Buffs tab). Press **Save**.
4. Set up the features you want, then press **Start** or your toggle key (default `End`, while the game is focused).

You can also import an existing 4RTools `supported_servers.json` with **Import 4RTools list…**.

## Features

**Key spam:** repeat a key while you hold it in the game window, with a modifier, a per-row delay, and an optional real left click.

**ATK x DEF:** two equipment sets, each with its own list of keys pressed in order. Switch with a hotkey, or with a toggle hotkey.

**Buffs & status (Need Utils only):** KeepActive rules press a key when a buff is missing. CureWhenPresent rules press a key while a bad status is active.

**Alerts:** low-HP and death alerts with a sound.

**Items & drops:** search items and monsters from the embedded tables. Drop rates are scaled by your server's rate.

**Damage meter (Need Utils only):** your damage per skill, DPS, hits, crit rate, damage taken, fights, an always-on-top overlay, and CSV export.

- It needs administrator rights, since Windows only allows packet capture for admins.
- Packet layouts live in `%APPDATA%\SpeedUtils\packets.json`. The defaults for `0x008A`, `0x08C8`, `0x0114` and `0x01DE` are unverified against the server. If the recognised-packet count stays at zero while you fight, your server uses other packet IDs or obfuscates them.
- Your character ID is detected automatically from your attacks, and can be typed in by hand.

**Client mods (Lite only):** install NeedHud (FPS and ping, buff countdown bars, skill delay bar) and the cast range circle with its chat commands (`/range`, `/overlay`, via NeedCmd) into your NEEDRO folder. Existing settings files are never overwritten, and the add-on's `.asi` is backed up before it is replaced. Installing and removing needs the game to be closed.

**Game launch (Lite only):** set your NEEDRO folder once in Settings, then launch with modded or normal data.

**Updates (Lite only):** checks GitHub Releases at startup and asks before installing. Downloads are checked against their SHA-256 checksum.

## Limits

- Clients protected by anti-cheat block process access. This is intended.
- Servers that encrypt or obfuscate packet IDs will not work with the damage meter.
- Non-ASCII character names can't be searched yet.
- Many servers forbid third-party automation. Check your server's rules.

## Layout

```
Native/            P/Invoke declarations
Core/              GameProcess, AddressScanner, ClientData, ClientResolver, Engine, Input, Profile,
                   GameLaunch, ClientMods, IniFile, ModSettings, AppUpdate, Drops, Items
Core/Meter/        Damage meter (Need Utils only) and the embedded skills, drops and items tables
Features/          Buffs, key spam, ATK x DEF (IFeature)
UI/                MainForm, pages, CalibrationForm, Theme
Mods/              Lite add-ons and their default settings
tools/             Scripts that generate the drops and items tables
_archive/          Retired material, not part of any build
```

See `AGENTS.md` and `AGENT.md` for contributor guidance, and `CHANGELOG_0.1.5.md` for release history.
