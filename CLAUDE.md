# Claude Project Notes

Read `AGENTS.md` and `AGENT.md` before changing code. Treat the current source and project files as authoritative.

- Main and Lite share root source; Lite explicitly includes shared C# files and defines `LITE`.
- Follow existing WinForms theme and layout patterns. Keep Lite-only behavior out of Main where practical.
- Do not change game memory, profile formats, or client-mod safety behavior without an explicit request.
- Preserve comments and unknown keys when editing INI files.
- Keep edits narrow, verify the affected build, and distinguish compilation from runtime checks.
- Do not restore files from `_archive/` or revive the retired in-app wiki unless asked.
