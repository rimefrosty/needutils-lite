# Need Utils — Development Guide

## Project layout

- `RimeToolsNext.csproj` builds Main.
- `NeedUtilsLite/NeedUtilsLite.csproj` builds Lite with the `LITE` define and explicitly includes shared root C# files.
- `Core/`, `Features/`, `Native/`, and `UI/` contain the shared application source.
- `Core/Meter/` contains Main-only damage meter code and embedded data tables.
- `Mods/` contains the Lite-bundled add-ons and their default settings.

## Development rules

- Put shared C# application source in the repository root and preserve intentional Lite/Main behavior differences.
- Lite must remain free of Buffs behavior and the damage meter.
- Game process access is read-only. Preserve settings formats, INI comments and unknown keys, client-mod running-game guards, backups, and rollback behavior.
- Keep bundled `.asi` and `ddraw.dll` assets when changing client-mod packaging; Lite embeds these files from `Mods/`.
- The in-app wiki is retired. Do not restore it from archives.
- Keep version values aligned across `AppInfra.cs`, `RimeToolsNext.csproj`, and `NeedUtilsLite/NeedUtilsLite.csproj` when preparing a release.

## Build

Requires Windows and the .NET 8 SDK.

```powershell
dotnet build .\RimeToolsNext.csproj -c Release
dotnet build .\NeedUtilsLite\NeedUtilsLite.csproj -c Release
```

Publish the corresponding project with `dotnet publish <project> -c Release`. Publishing produces a self-contained, single-file Windows executable. Verify both targets separately; a successful build does not establish runtime behavior.
