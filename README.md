# EasyUO Reforged (C#)

A C# rewrite of [EasyUO](http://www.easyuo.com/), the macro and scripting tool for
Ultima Online, built on the [EasyUO Reforged](https://github.com/UltimaTools/EasyUOReforged)
Pascal port.

This is the third life of the same program:

| | |
|---|---|
| **EasyUO** | Cheffe's original Delphi 7 implementation (2000–2015). |
| **EasyUO Reforged** | The Lazarus/Free Pascal port of that source. |
| **This repository** | A behavioural C# port of the Pascal code. |

The Pascal repository is the specification: its code defines the behaviour, its test
suite and golden fixtures are the acceptance criteria, and its comments carry the
reasoning. The goal is parity, not modernisation — existing `.euo` scripts must run
unchanged, including the quirks that the original documented and relied on.

**Status: pre-alpha.** The engine, the interpreter and its executor are ported and covered by
tests. The MENU windows are the last parser subsystem missing; `EasyUO.exe` now has a functional
script editor, and `uo.dll` and the full designer canvas/inspector are still to come; the updater scanner and a
MENU preview designer are in. There are no binary releases yet. See
[`PORTING.md`](PORTING.md) for the milestone plan and the deviation log.

## Requirements

- Windows x64.
- .NET SDK 10.0.4xx (`global.json` pins 10.0.404 and rolls forward within the band).
- A running Ultima Online client for anything that touches live memory. Most tests do
  not need one; the few that do are marked `[Explicit]` and take the client directory
  from `EUO_UO_DIR`.

No Pascal toolchain is needed. Nothing in the build uses Free Pascal or Lazarus.

## Build and test

```sh
dotnet build EasyUO.sln
dotnet test  EasyUO.sln
```

Tests read `tests/fixtures/` from the working tree, so run them from inside the
repository. For a release build:

```sh
dotnet build EasyUO.sln -c Release
```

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

`tools/` holds development-only generators that ship with nothing; the tables they
produce are committed.

## Documentation

- [`PORTING.md`](PORTING.md) — the behaviour contract, project map, every intentional
  deviation from the Pascal build, test status, and the staging plan.
- [`docs/architecture.md`](docs/architecture.md) — the layers and why they are shaped
  that way.
- [`docs/pathfinding.md`](docs/pathfinding.md) — the pathfinder's design record.
- [`docs/live-testing.md`](docs/live-testing.md) — what to exercise against a real UO client and
  what is still known to be partial.

Both documents were written for the Pascal build and still apply; they name Pascal
units, and `PORTING.md` maps those names to the C# projects.

## License

Distributed under the terms in [`LICENSE`](LICENSE), the same license as
[NeoUO](https://github.com/UltimaTools/NeoUO). This repository is a derivative of
Cheffe's EasyUO and of the EasyUO Reforged Pascal port, both BSD 2-Clause; those
notices and the BSD text are retained in [`NOTICE`](NOTICE), as that license requires.

EasyUO Reforged is an independent, community-driven project. It is not affiliated
with, endorsed by, or an official continuation of the original EasyUO project.
