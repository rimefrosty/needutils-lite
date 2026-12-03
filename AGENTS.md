# Need Utils — Project Instructions

Need Utils is a Windows desktop helper for the NEEDRO Ragnarok Online client. It is written in C# / .NET 8 WinForms and has two builds from shared source:

- Main (`RimeToolsNext.csproj`): includes Buffs, damage meter, key spam, ATK x DEF, and item/drop search.
- Lite (`NeedUtilsLite/NeedUtilsLite.csproj`, `LITE`): includes key spam, ATK x DEF, item/drop search, game launch, client mods, and self-update; it has no Buffs feature or damage meter.

The current release is v0.1.5. Read `README.md` for build and usage instructions, `CHANGELOG_0.1.5.md` for release notes, and `AGENT.md` for development rules.

## Rules

- Keep shared application code in the project root. Preserve intentional Main/Lite differences.
- Keep the game process read-only. Preserve client-mod safety checks, backups, rollback, and INI comment/unknown-key preservation.
- Do not include generated output, local workspace folders, archives, or copied project trees in commits. `.gitignore` lists these.
- Do not claim builds or runtime checks without matching evidence. A build does not prove runtime behavior.
- Keep changes scoped and report any unverified behavior clearly.
