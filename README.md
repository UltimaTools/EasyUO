# NeoEzUO

**EasyUO-compatible scripting for Ultima Online.**

NeoEzUO is a C# rewrite of [EasyUO](http://www.easyuo.com/), Cheffe's macro and
scripting tool for Ultima Online. It is built on the
[EasyUO Reforged](https://github.com/UltimaTools/EasyUOReforged) Pascal port,
which is the specification: its code defines the behaviour, its tests and golden
fixtures are the acceptance criteria, and its comments carry the reasoning.
Existing `.euo` scripts are meant to run unchanged, quirks included.

This is the third life of the same program:

| | |
|---|---|
| **EasyUO** | Cheffe's original Delphi 7 implementation (2000–2015). |
| **EasyUO Reforged** | The Lazarus/Free Pascal port of that source. |
| **NeoEzUO** | This C# behavioural port, formerly EasyUO Reforged (C#). |

## Thanks to Cheffe

EasyUO was created by Cheffe and maintained from 2000 to 2015. Its design, its
documentation, and the last public source release made both the Pascal port and
this C# port possible. The golden fixtures used by our tests were recorded from
EasyUO 1.6, and a great deal of this program's behaviour is his work, faithfully
preserved.

NeoEzUO is an independent project. It is not endorsed by, affiliated with, or an
official continuation of Cheffe's EasyUO. If you value this tool, the original
EasyUO and its community are worth remembering:
<http://www.easyuo.com/>.

## Status

NeoEzUO is a working pre-1.0 release, not a finished product. The engine, the
interpreter, the executor, the MENU 1.5/1.6 windows, the MENU Designer, the
updater scanner and the native `uo.dll` ABI are ported and covered by tests
(933 passing; the live-client checks are explicit and require a running client).
The recorded 1.6 reports, window geometry and four image captures are part of the
normal test suite. The image comparison allows the recording's 15% rasterisation
tolerance for GDI-vs-GDI+ pen drawing.

The source is not public at this time. The license reserves all source rights.

## Download and run

1. Download `NeoEzUO-<version>-win64.zip` from Releases.
2. Unzip it anywhere and run `NeoEzUO.exe`. There is no installer. Keep
   `uo.dll` next to it.
3. Start the UO client and log in first; NeoEzUO finds the running client by
   itself.

`NeoEzUOMenuDesigner.exe` lays out MENU windows and writes their script.
`NeoEzUOUpdtr.exe` is the client-offset scanner.

The release is **not code-signed**. Windows SmartScreen and some antivirus
scanners may warn because the program reads and writes another process's memory
and patches small hooks into it — the same techniques a debugger uses. Verify
your download against the published SHA-256 file, or build it from a trusted
source checkout if you have access.

## Requirements

For the released zip:

- Windows x64 (Windows 10 or 11).
- A running 32-bit Ultima Online client for anything that touches live memory.
- No .NET installation is needed: the release is self-contained.

For building (requires access to the source repository):

- .NET SDK 10.0.4xx (`global.json` pins 10.0.404 and rolls forward within the
  band).
- A C++ linker for the NativeAOT `uo.dll` (Visual Studio Build Tools).
- A UO client install for the explicit live-client tests; set
  `NEOEZUO_UO_DIR` to its folder (the old `EUO_UO_DIR` also works).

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
powershell -ExecutionPolicy Bypass -File tools/publish-release.ps1 -Version 0.1.0
```

The packaging script writes a self-contained `NeoEzUO-<version>-win64` folder,
a zip, and SHA-256 checksums under `artifacts/`. Pushing a `v*` tag runs two
workflows: `.github/workflows/release.yml` attaches the zip and its checksum to
the GitHub release, and `.github/workflows/publish-r2.yml` uploads them to the
`neouo-releases` bucket under `NeoEzUO/<version>/`. The R2 workflow keeps the
three newest version directories and writes a small `NeoEzUO/latest.json`
manifest pointing at the current one, so the download page needs no duplicate
`latest/` copy of the zip.

The R2 workflow needs repository secrets `R2_ACCOUNT_ID`, `R2_ACCESS_KEY_ID` and
`R2_SECRET_ACCESS_KEY` — the same three the NeoUO repo uses. The token needs read,
write and delete permission on the bucket. `R2_PUBLIC_BASE_URL` is optional and
only controls the download links the workflow prints.

## What is compatible

- `.euo` scripts keep their extension and their language.
- `uo.dll` keeps its filename and C ABI (`Version` = 3) for external callers.
- `#EUOVer` still returns `1_50_00`.
- `#ReforgedVer` is kept for old scripts; `#NeoEzVer` is the new name and returns
  the same build version.

## Layout

| Project | Output | Contents |
|---|---|---|
| `src/EasyUO.Common` | — | Process memory, PE parsing, locks, Latin-1 string rules. |
| `src/EasyUO.Engine` | — | Client attach, client data, variables, commands, events, tiles, pathfinding. |
| `src/EasyUO.Parser` | — | The script language: tokens, expressions, interpreter, executor. Headless. |
| `src/EasyUO.Menu` | — | MENU 1.5 and 1.6 windows, WinForms. |
| `src/EasyUO.App` | `NeoEzUO.exe` | The editor and main window. |
| `src/EasyUO.MenuDesigner` | `NeoEzUOMenuDesigner.exe` | The MENU designer tool. |
| `src/EasyUO.Updater` | `NeoEzUOUpdtr.exe` | The client-version/offset updater. |
| `src/EasyUO.UoDll` | `uo.dll` | The C ABI that external scripts call. |

The project names and C# namespaces keep the `EasyUO` name internally; the
product name is NeoEzUO.

`tools/` holds development-only generators that ship with nothing; the tables they
produce are committed.

## Documentation

- [`PORTING.md`](PORTING.md) — the behaviour contract, project map, every intentional
  deviation from the Pascal build, test status, and the staging plan.
- [`docs/menu-designer.md`](docs/menu-designer.md) — how to use the MENU Designer.
- [`docs/architecture.md`](docs/architecture.md) — the layers and why they are shaped
  that way.
- [`docs/pathfinding.md`](docs/pathfinding.md) — the pathfinder's design record.
- [`docs/live-testing.md`](docs/live-testing.md) — what to exercise against a real UO client and
  what is still known to be partial.
- [`CHANGELOG.md`](CHANGELOG.md) — what changed in each release.

The release zip contains these files beside the executables. **Help** opens the
local copies of Read me, Porting notes and the MENU Designer guide; **About**
carries the version and credits.

The architecture and pathfinding documents were written for the Pascal build and still
apply; they name Pascal units, and `PORTING.md` maps those names to the C# projects.

## License and credits

NeoEzUO is **closed source for now**. The original C# code, documentation and
other project materials are proprietary under [`LICENSE`](LICENSE); that license
grants a limited right to use the compiled release for personal, non-commercial
purposes and reserves the source. Complete, unmodified copies of the official
release package may be redistributed free of charge. Commercial use requires a
separate written license from the copyright holder.

The program is also built on BSD 2-Clause work by Cheffe and the EasyUO Reforged
Pascal contributors, and on BSD 2-Clause pathfinder rules from ClassicUO. Those
portions keep their own licenses; their notices and the full texts are in
[`THIRD-PARTY-NOTICES.md`](THIRD-PARTY-NOTICES.md). Reference copies of the
inherited license texts ship in [`licenses/`](licenses/).

The toolbar and palette icons are from the Lazarus general-purpose set by Roland
Hahn (CC0 1.0). The MENU 1.6 research was helped by the ScriptUO community; no
text or code from those discussions is included.

NeoEzUO is an independent project. It is not affiliated with, endorsed by, or an
official continuation of EasyUO, Electronic Arts, Broadsword or the Ultima
Online team. The program reads and writes another process's
memory; using it may violate the Ultima Online Terms of Service. It comes with
no warranty of any kind.
