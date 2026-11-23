# Live-client verification

The headless suite covers the engine, parser, interpreter and most MENU reports. This checklist
is for the parts that only a real Ultima Online client can exercise.

## Build

```powershell
dotnet build EasyUO.sln -c Release
powershell -ExecutionPolicy Bypass -File tools/publish-release.ps1 -Version 0.1.0
```

The published folder is `artifacts/NeoEzUO-<version>-win64`:

- `NeoEzUO.exe`
- `NeoEzUOMenuDesigner.exe`
- `NeoEzUOUpdtr.exe`
- `uo.dll`

The apps are self-contained; `uo.dll` is the NativeAOT library (the Pascal export names) and
must stay next to the executables. A running 32-bit UO client is required. The app selects the
first running client when a script starts.

The current live client used for checks is `client.exe` 7.0.118.46; the earlier beta was
`client_beta.exe` 7.0.119.0. Both attach; the status gump is found through the gump-list fallback.

## NeoEzUO.exe

1. Start the UO client and log a character in.
2. Start `NeoEzUO.exe`, open a script, press **Run**.
3. Confirm a plain script works: `SET`, `MSG`, `KEY`, item scans, journal reads.
4. Check the variable list while it runs; `#CharPosX`/`#CharName`/`#FindID` should be live.
5. Try a MENU 1.5 script and a MENU 1.6 script; check the window, buttons, edits, combos and
   `#MenuButton`/`#MenuRes`.
6. Try `PATH FIND`, `PATH GO`, `PATH CHECK`; the world model comes from the client folder.
7. Try `SQL OPEN :memory:` and a query; this needs `winsqlite3.dll`, which Windows 10/11 has.
8. Press **Stop** during a `WAITFOR`, a `PATH WALK` and a SQL query; each should end promptly.
9. Check **Pause**, **Step Into** and a breakpoint.

## NeoEzUOMenuDesigner.exe

1. Open a MENU script and press **Preview**.
2. Confirm the 1.6 window and controls appear.
3. **Close windows** should dispose them; opening another preview should start clean.

## NeoEzUOUpdtr.exe

1. Start a client.
2. Paste scan strings in the left pane, press **Start**, and compare the addresses in the right pane
   with the Pascal updater's output.
3. If the client runs elevated, the one-time access warning should appear.

## Comparing variables with NeoUO

`tools/EasyUO.VarDump` attaches the real interpreter to the selected client and prints every
`#` variable as JSON. It uses the same `GetVarDump` call the editor's variable pane uses, so it
shows what a script sees:

```powershell
dotnet run --project tools/EasyUO.VarDump -c Release -- --client 1 --pretty
```

`--run script.euo` runs one script first (`halt` ends it), which is useful for exercising
`SCANJOURNAL`, `FINDITEM`, `EVENT` and the like before the dump. `--rawstat` adds the raw status
block and journal-chain words for diagnosing a layout no table row describes.

For a cross-check, run the NeoUO client's remote-port driver against the same client and compare
its `Player` values with the dump. The 7.0.98.1 status window, NeoUO's `Player` view and the dump
agreed on position, serial, name, body, sex, Str/Dex/Int, HP/Stam/Mana and their maximums,
weight, gold, AR, stat cap, followers, resists, luck, damage, tithing, shard and backpack/mount
ids.

## Known gaps to watch for

- MENU 1.6 has eighteen exact report probes green; the `duplicates` click probe and the
  geometry/pixel replay are still open. Focus first on the common controls and scripts, not every
  1.6 edge case.
- The app is a functional editor: a shared sandstone palette across the editor, designer and
  updater, syntax highlighting, Find/Replace, Ctrl+Space completion, the pause-time call-stack
  panel, the breakpoint commands (with the editor gutter dot and the line list in the status
  bar), the Pascal toolbar icon set, and the registry-backed settings (move cursor, Find state,
  recent files, call-stack visibility) are in.
- The designer has text editing and live preview, not the canvas or inspector.
- The updater has the scanner but not a save/compare workflow.
