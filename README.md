# EasyUO Reforged (C#)

A C# rewrite of [EasyUO](http://www.easyuo.com/), the macro/scripting tool for
Ultima Online, built on the [EasyUO Reforged](../EasyUOReforged) Pascal port.

The goal is behavioural parity, not modernisation: existing `.euo` scripts must run
unchanged, down to the documented quirks. The Pascal repository is the specification and its
test suite and golden fixtures are the acceptance criteria.

**Status: stage M0 — repository scaffold.** The solution builds and the shared string,
collection and fixture tests pass; the application is a placeholder shell. See
[`PORTING.md`](PORTING.md) §9 for the stage plan and §6 for the deviation log.

## Requirements

- Windows (only).
- .NET SDK 10.0.4xx (`global.json` pins 10.0.404 and rolls forward within the band).
- A running Ultima Online client for anything that touches live memory.

No Pascal toolchain is needed; nothing in the build uses Free Pascal or Lazarus.

## Build and test

```
dotnet build EasyUO.sln
dotnet test  EasyUO.sln
```

Tests read `tests/fixtures/` from the working tree, so they must run from inside the
repository. Live-client tests are marked `[Explicit]` and are skipped unless you ask for
them.

## Layout

| Project | Output | Contents |
|---|---|---|
| `src/EasyUO.Common` | — | Process memory, PE parsing, locks, Latin-1 string rules. |
| `src/EasyUO.Engine` | — | Client attach, client data, variables, commands, events, tiles, pathfinding. |
| `src/EasyUO.Parser` | — | The script language: tokens, expressions, interpreter, executor. Headless. |
| `src/EasyUO.Menu` | — | MENU 1.5 and 1.6 windows, WinForms. |
| `src/EasyUO.App` | `EasyUO.exe` | The editor and main window. |
| `src/EasyUO.MenuDesigner` | `EUOMenuDesigner.exe` | The MENU designer tool. |
| `src/EasyUO.Updater` | `EUOUpdtr.exe` | The client-version/offset updater. |
| `src/EasyUO.UoDll` | `uo.dll` | The C ABI that external scripts call. |

`docs/architecture.md` describes the layers; `PORTING.md` describes how the C# build differs
from the Pascal one and why.

## Licence

BSD 2-Clause. See [`LICENSE`](LICENSE) and [`NOTICE`](NOTICE): EasyUO is
Copyright (c) 2000-2015 by Cheffe, EasyUO Reforged is Copyright (c) 2026 by the EasyUO
Reforged contributors. Not affiliated with or endorsed by the original author.
