# Need Utils Lite

A smaller build of Need Utils for NEED RO. It has:

- **Startup**: pick your game, Attach, Start
- **Key spam**
- **ATK x DEF**
- **Items & drops**
- **Settings**: input method, alerts, profiles, calibration, log

Buffs & status, the Damage meter and the NEED wiki are left out.

## Build

From this folder:

```
dotnet publish -c Release
```

The program is written to `bin\Release\net8.0-windows\win-x64\publish\NeedUtilsLite.exe`.

## How it's organised

This project reuses the main app's source code (`..\`) and only differs by the `LITE` build flag, which hides the removed pages in `UI\MainForm.cs`. Fixes made in the main app apply here too. Don't edit files in this folder; there are no copies of the code here.
