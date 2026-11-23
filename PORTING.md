# NeoEzUO porting notes

NeoEzUO (formerly EasyUO Reforged (C#)) is a C# rewrite of
[EasyUO Reforged](https://github.com/UltimaTools/EasyUOReforged), which is itself a
Lazarus/Free Pascal port of Cheffe's original Delphi 7 EasyUO. The Pascal repository is the
**specification**: its code is the behaviour, its tests are the acceptance criteria, and its
comments carry the reasoning. Nothing here is a redesign.

`docs/architecture.md` describes the layers and why they are shaped that way, and
`docs/pathfinding.md` the pathfinder's design; both were written for the Pascal build and still
apply. Like the header comments they quote, they name Pascal units (`uo/walkmap.pas`) rather than
C# files; the mapping is in the comment at the top of `src/EasyUO.Engine/EasyUO.Engine.csproj`.
This file covers what is different about the C# build, what is deliberately *not* different, and
the running log of every intentional deviation.

---

## 1. The behaviour contract

- Existing `.euo` scripts must run unchanged. That includes the quirks: the ones the Pascal
  headers document at length (command-name aliases, tick-based `Wait` at 50 ms, `#Journal`'s
  byte handling, MENU 1.5 vs 1.6 differences, `Str` edge cases, `CstDb.Update`'s
  "unrecognised version leaves the previous values in place" rule) are part of the spec.
- A failing ported test means the port is wrong, not the test. The only exception is a test
  annotated with a `// DEVIATION:` comment and listed in §6 below.
- Ship binaries: `NeoEzUO.exe`, `NeoEzUOMenuDesigner.exe`, `NeoEzUOUpdtr.exe`,
  `uo.dll`. The `uo.dll` filename and its C ABI are compatibility contracts.

---

## 2. Project map

| Project | Pascal source | Notes |
|---|---|---|
| `EasyUO.Common` | `common/` | Bottom layer: process memory, PE parsing, locks, string rules. References no other EasyUO project. |
| `EasyUO.Engine` | `uo/` (except the stack API) | Client attach, client data table, variables, commands, events, tiles, pathfinding. No UI. |
| `EasyUO.Parser` | `parser/` | Headless by design: no WinForms reference (see §4). |
| `EasyUO.Menu` | `parser/EuoMenu*.pas` | WinForms MENU 1.5 + 1.6, behind `IMenuEngine`. |
| `EasyUO.App` | `easyuo/` | `NeoEzUO.exe`: main window, editor, find, variable tree. |
| `EasyUO.MenuDesigner` | `tools/EUOMenuDesigner/` | `NeoEzUOMenuDesigner.exe`. |
| `EasyUO.Updater` | `tools/EUOUpdater/` | `NeoEzUOUpdtr.exe`. |
| `EasyUO.UoDll` | `uo.lpr`, `uodef`, `uowrap`, `stack`, `tables` | `uo.dll`: the C ABI external scripts call. |

Assembly names deliberately mirror the Pascal packages, so every old file has one obvious home
and a reviewer can navigate by the name they already know. Where a Pascal unit is large enough
to be hard to review, it becomes a `partial` class split by feature family (command groups,
menu control types) with the file names naming the family.

`tools/` holds development-only programs that ship with nothing. Today those are
`EasyUO.CstDbGen`, which regenerates the client data tables from the Pascal source, and
`EasyUO.WearablesGen`, which regenerates the wearables table (see §5).

---

## 3. Strings are bytes

Every string that reaches the interpreter, the engine's text results, or a script variable is a
.NET `string` whose characters are all in `0x00..0xFF`, decoded as Latin-1 and never as UTF-8.

Why: EasyUO's `Length`, `Copy`, `Pos`, `Str`, indexing and `Ord` count and address **bytes**. If
non-ASCII text were stored as UTF-16, an accented character would be one char here and two bytes
in the Pascal build, and every one of those operations would silently disagree.

Rules (enforced by `EasyUO.Common/Text/Latin1.cs` and its tests):

- `Latin1.FromBytes` / `Latin1.ToBytes` at every byte-buffer boundary; never
  `Encoding.UTF8`/`Encoding.Default` on a byte string.
- `Latin1.FromUtf8Text` is the only entry from a file or the editor;
  `Latin1.ToDisplayText` is the only exit to a WinForms control.
- Pascal's `UpperCase`/`LowerCase`/`SameText` are ASCII-only and length-preserving, so they are
  replaced by `AsciiUpper`/`AsciiLower`/`AsciiEqualsIgnoreCase`. .NET's culture-aware casing
  changes length (`ß` → `SS`) and touches letters the Pascal code never touched.
- `Latin1.AssertRepresentable` is a `DEBUG`-only tripwire for a char above `U+00FF` that has
  leaked into the scripting layer.

### Byte-string primitives

`EasyUO.Common/Text/ByteString.cs` holds the Pascal string operations so the rules live once
instead of being re-derived at ~250 call sites:

- `Trim` strips every character `<= ' '` (tab, CR, LF, NUL), not .NET's Unicode whitespace set.
- `Pos`/`LastPos` are 1-based and return 0 when absent.
- `Copy` is 1-based and clamped, and keeps FPC's quirk that an index below 1 reduces the count
  rather than being clamped (`Copy("abc", 0, 2)` is `"a"`).
- `Delete`/`Insert` are 1-based and ignore nonsense indices, as FPC does.

`NumberText` is the text↔number boundary: invariant formatting, and parsing that accepts
leading spaces, an optional sign, decimal digits or `$`/`0x` hex -- the spellings `EuoConversion`
allows. `VclColor` carries the three colour encodings (plain `$00BBGGRR`, LCL `$800000xx` system
colours, and the Delphi 7 `$FF0000xx` values scripts read and write) with the original's
`ColorToVcl`/`ColorFromVcl` conversions.

### Process memory

`EasyUO.Common/Interop/ProcessMemory.cs` is the port of `access.pas`, and its shape is load-bearing:

- `ReadMem` bisects a failed read and returns "some bytes arrived" rather than "all did", because a
  block that ends at a mapped region's edge fails as a whole while its first bytes are readable.
  The failed read leaves the buffer zeroed, which is why callers can rely on the unconsumed tail.
- `WriteMem` reports the API's own answer; there is no retry, and the code-cave writes need that.
- `PeImage` locates the image (a 32-bit client's PEB under WOW64, the legacy `$400000` otherwise),
  parses the PE header for the executable section range, and scans it with `BytePattern`, the
  managed port of the codebase's one inline-assembly routine.

`MCDefault`, the "move cursor" flag that lived in `access.pas` as a global, moves to the app's
settings object when the interpreter is ported (stage M2): it is a UI setting that two interpreter
commands read, not a property of process memory.

---

## 4. Two boundaries that did not exist in the Pascal build

The Pascal parser depends on LCL only for MENU and `DISPLAY`. In C# that dependency would drag
WinForms into the parser and make headless testing impossible, so:

- **`IMenuEngine`** (`EasyUO.Parser`) is implemented by `EasyUO.Menu`. The interpreter calls
  through it exactly where it called the menu unit before.
- **`IPlatformServices`** (`EasyUO.Parser`) covers `Display`, `Execute` and `Shutdown`;
  `EasyUO.App` implements it, tests substitute a stub.

Both calls are **synchronous from the script's point of view**, as in the Pascal build: the
interpreter releases the variable lock before blocking, the implementation marshals to the UI
thread and waits. The "never marshal while holding the variable lock" rule is preserved — it is
the existing deadlock guard, not a new convention.

---

## 5. Other in-flight decisions

- **Target addresses are `uint`.** The Pascal `TTargetAddr = type Cardinal` exists because the
  UO client is always 32-bit while the host is 64-bit. The same rule holds: keep addresses as
  `uint`, convert to `nint` only at the Win32 call.
- **`uo.dll` handles are ids, not pointers.** The Pascal build hands out pointers into its own
  tables. A managed build cannot promise pointer stability across a GC, so handles become
  monotonic dictionary keys. Externally these are opaque integers either way, which is all the
  ABI promises.
- **MENU images are 24 bpp `Bitmap`s.** The Pascal canvas primitives (`LineTo`, `Ellipse`,
  `FloodFill`, symbol-font remap, VCL colour encoding) are ported as they are, because the
  recorded golden pixels come from GDI and GDI+ draws differently.
- **Text metrics use `TextRenderer`** (`DrawTextW`), matching LCL's GDI path rather than GDI+'s
  `MeasureString`.
- **Data tables are generated, not retyped.** `uoclidata`'s 141 milestone deltas, 223 known
  versions, 126 signatures and the relocatable-build tables are emitted from the Pascal source by
  `tools/EasyUO.CstDbGen` into `src/EasyUO.Engine/ClientData/Generated/*.g.cs`, and the output is
  checked in. Retyping six thousand lines of hand-verified client offsets would put every value
  through a human hand a second time, which is the one thing the port must not risk.

  ```
  dotnet run --project tools/EasyUO.CstDbGen -- ../EasyUOReforged/uo/uoclidata.pas
  ```

  `tools/EasyUO.WearablesGen` does the same for `wearables.pas`'s 771-entry table:

  ```
  dotnet run --project tools/EasyUO.WearablesGen -- ../EasyUOReforged/uo/wearables.pas
  ```

  Both generators read tables, not code, and refuse to run when a table's declared `array[0..n]`
  bounds disagree with the rows they found -- so a source change shows up as a failed generation
  instead of a quietly shorter table. Each output file records the SHA-256 of the source it came
  from. The golden fixture remains the gate that proves the client-data generation faithful: it
  was extracted from the *original* Delphi 7 tables, independently of both this repository and
  the milestone rewrite.

---

## 6. Deviation log

Every entry is an intentional difference from the Pascal build. Anything not listed here is
supposed to be identical.

| # | Deviation | Reason | Observable? |
|---|---|---|---|
| 1 | MENU lives in `EasyUO.Menu` behind `IMenuEngine`; `DISPLAY`/`EXECUTE`/`SHUTDOWN` behind `IPlatformServices`. | Keeps `EasyUO.Parser` free of WinForms so the parser is testable headlessly. | No: same call sequence, same synchronous behaviour. |
| 2 | The updater references `EasyUO.Engine` instead of forking `uoselector`. | One implementation of client detection and offset scanning. | No for the user; the tool's output is the same. |
| 3 | `uo.dll` handles are dictionary ids rather than host pointers. | A GC may move objects; the ABI only promises an opaque handle. | Only if a caller inspects handle values, which the API never documented. |
| 4 | Non-Latin-1 characters in journal/system text are lost at the same place as before, then displayed as `U+FFFD`. | Inherited: `#Journal` is built from the low byte of each UTF-16 char (`uocommands.pas`), so `é` is already a bare `0xE9` before display, and a bare `0xE9` is not valid UTF-8. The Pascal build showed a replacement glyph for the same reason. | Same as the Pascal build; fixing it would change script-visible `#Journal` text. |
| 5 | `TCstDB`'s getter functions are read-only properties with the original names; the generated constant enumeration and its rows keep the original UPPER-CASE identifiers. | These names are an external identity: they are the golden fixture's keys, the row names in the generated tables, and the handle by which a value is traced between the two codebases. C# casing would make that trace a lookup table in the reader's head, and a mistyped constant is the one error this port must not make. | Source-level only; no script or user sees these names, and behaviour is unchanged. |
| 6 | Releasing a `ClientSelector` closes the client's process handle. | The Pascal `TUOSel.Free` did not, so every closed script tab leaked one handle until the process ended. Nothing can observe the closed handle: the handle is only ever read through the same object, and reading a freed object was undefined before. | No. |
| 7 | The client poller and its window/version lists are one `ClientPoller` instance instead of unit globals; the thread is a background thread and is signalled rather than killed. | The Pascal unit's globals existed because a unit has no object; the sharing they provided (one list for every script tab) is a property of this type, and making it explicit is what removes the `DllMain`-unsafe shutdown. `TerminateThread` was chosen there to avoid waiting under the loader lock; a background thread never needs to be waited for at all. | No: same poll cadence, same one-scan-per-new-client behaviour, same shutdown without a wait. |
| 8 | The tile-data reader answers "no such tile" for missing or truncated map data instead of raising, hanging, or reading uninitialised memory: a facet with no base map/statics files, a statics block whose index claims more bytes than the file holds, an empty patch list, a short read of a tiledata field, and a `.uop` container that ends inside its entry table. | A script may pass any facet number to `tile`. The Pascal build dereferenced nil for facets 2-5 when their files were absent, spun forever on a truncated statics file, and let unused tiledata outputs keep whatever the caller's variable held. False/0 is the only useful reading of the same situation, and none of these paths is reachable on a well-formed install. | Only on a corrupt or partial install, where the Pascal behaviour was a crash, a hang, or garbage. |
| 9 | The pathfinder's world model reads a statics index entry whose length cannot fit in one buffer as an empty block. | The entry's length field is a 32-bit count of 7-byte records, so a corrupt `staidx` can ask for 4 GB. The Pascal build raised `EOutOfMemory` out of the middle of a script's `pathfind`; an empty block lets the search route around it. | Only on a corrupt install, where the Pascal behaviour was an exception with no route. |
| 10 | A failed `OpenClient` registry access is treated as "no remembered path", and the shop/bill gump walks stop after 1024 nodes. A failed `tile init` leaves no tile object rather than the object it just freed. | All three are "the client is in a state the original did not handle": a locked registry made `OpenClient` raise instead of answering false; a cyclic gump list hung the shop reader; and `tile init` freed the old object before the new one was assigned, so a failure left a dangling pointer for the next `tile cnt`. None is reachable on a healthy client. | Only on a broken or locked-down client, where the Pascal behaviour was an exception, a hang, or a crash. |
| 11 | `PathPacked` and `BlockStr` answer byte arrays instead of Pascal strings used as byte buffers. | The Pascal built the route and the block of tile heights by writing bytes into a `String`; the bytes were never text. A byte array says what they are, and `uo.dll`'s ABI copies the same bytes. | Source-level only. |
| 12 | A registry that refuses to open leaves `*` persistent variables unpersisted instead of failing the run. | The Pascal `TVars` constructor opened `HKCU\Software\EasyUO` unguarded, so a locked-down registry raised out of interpreter creation and no script could run at all. | Only on a machine whose user registry is not writable. |
| 13 | `STR COUNT` with an empty search answers 0 instead of looping forever. | The Pascal loop deletes zero characters and repeats while `Pos` still answers 1, so a malformed line with no search token spins the script thread. No valid call reaches it, but a bad line should not hang the client; 0 is the "nothing found" answer the non-empty path already gives. | Only on a malformed `STR COUNT` line, where the Pascal behaviour was a hang. |
| 14 | The executor's shutdown waits three seconds and then leaves a still-busy background worker to process exit instead of calling `TerminateThread`. | .NET has no safe thread termination: `TerminateThread` can corrupt the CLR and leak managed locks. The worker is a background thread, every ported wait honours `Brk`, and the display-box close still runs. | Only if a native command ignores `Brk` for more than three seconds; the process exit then ends the thread. |
| 15 | The 7.0.98.1 stat block and inline journal are recognised from the live client even though no milestone row describes them. | This build keeps MaxHits/Stamina/Mana in the compact 7.0.30+ block, which no `B_*` row names, and walks an inline-text journal whose layout sits between the pre-7.0.108 records and the 7.0.108 fields. The legacy reads returned the mana value as `#MaxHits` and garbage as `#Journal`; the live shape is now detected instead of guessed from the version. | Only on a client whose live layout matches; every table-described client keeps its table layout. |
---

## 7. Inherited limitations (not deviations)

These are properties of the Pascal build that this port reproduces on purpose. They are listed
so nobody "fixes" them by accident.

- **Non-Latin-1 characters in journal and system text are lossy.** `#Journal` is built by
  taking the low byte of each UTF-16 character (`uocommands.pas`), so `é` (U+00E9) becomes the
  single byte `0xE9` and anything above U+00FF is truncated. A lone `0xE9` is not valid UTF-8,
  so it displays as `U+FFFD` — which is exactly what the Pascal build showed when LCL decoded
  the same bytes. Changing this would change script-visible `#Journal` content.
- **Script source is UTF-8 on disk and its bytes are the script's own text.** The Pascal build
  loaded the file into a byte string, so `Length` of a non-ASCII source line counts UTF-8
  bytes; `Latin1.FromUtf8Text` reproduces that.
- **Symbol-font remapping falls back to byte-as-codepoint** for strings that are not valid
  UTF-8 (`EuoMenuCommon.RemapForSymbolFont`). The port keeps both paths, including the
  fallback, because menu captions are byte strings too.
- **A client is recognised by the first 13 characters of its window class.** The class name is
  read into a 14-character buffer (`GetClassName(Wnd, @Buf, 14)`), and "Ultima Online" is exactly
  13 characters long, so the comparison can never see the end of a longer class name. Harmless in
  practice -- no real window has that prefix -- and preserved rather than widened.

---

## 8. Building and testing

```
dotnet build EasyUO.sln
dotnet test  EasyUO.sln
```

- SDK: pinned in `global.json` (`10.0.404`, roll forward to the latest feature band).
- Target framework: `net10.0-windows`, `x64` only. The app drives a 32-bit client from a
  64-bit host and uses Win32 interop; there is no other platform to support.
- Package versions are pinned centrally in `Directory.Packages.props`; never floating.
- `Nullable` and implicit usings are off solution-wide, because this is a translation of Pascal
  that names every type and every `uses` explicitly. New UI-only files may opt in.
- Tests run from the repository, not from a deployed directory: `EasyUO.TestSupport.RepoPaths`
  walks up from the test binary to find `EasyUO.sln`, then reads `tests/fixtures/` in place.
- Live-client tests are `[Explicit]`: they need an attached UO client and are never part of a
  normal `dotnet test` run.

### Test status

| Suite | State |
|---|---|
| `EasyUO.Common.Tests` | String rules, Pascal string primitives, number formatting and parsing, VCL colours, sorted search, lock semantics, process memory and PE parsing, layer rules. Green. |
| `EasyUO.Engine.Tests` | Client data table: the 220-version golden parity (every field of every version), the resolving quirks of `CstDb.Update`, the floor lookup and support gate, version-key normalization, fixture shape. Client detection: window-class matching against real windows (including the original's 13-character comparison), the version-resource reader, the poller's discovery/forget diffing, and the selector's out-of-range answers. Client variables: every accessor's "no client" answer, the ordered ignore list and its reset spellings. Tile data: the `.mul` readers (map, statics, patch overrides), Trammel's own files, Ter Mur's block numbering, the width taken from the index size, and the `.uop` fallback -- including the container's own stored hashes checked against the reader's name hash. Wearables: every layer boundary and every `GetWearableLayer` family, including the original's type-0 quirk. Pathfinder step rules: walls, the diagonal corner rule, the climb limit, stairs, head room, bridges over water, a floor over walkable ground, void land, and sloped-land edge heights. Pathfinder planner: straight and diagonal routes, a wall with one gap, an unreachable goal, the node budget, the stop callback, accuracy, a goal on a tree, stairs to an upper floor, blocks, avoid areas, links and the turn cost -- several cases pinning the exact route the original's heap order finds. World model: the facet size taken from staidx, the new tiledata format, land and static objects as ClassicUO makes them, the map edge, the dif files, Trammel's own files and its fallback to Felucca's. Live overlay: items, house pieces and mobiles over the map, doors left out at a cost, house doors kept shut, the character never in its own way, a planner routed around a live wall, thousands of objects landing on their own cells, learned blocks and their expiry by facet. Walker: the client's own search (budget, height tolerance, one tile off), waypoint limits (distance, lead, links, doors), and whole walks on a simulated client with simulated time -- steps and client modes, refusals bringing waypoints nearer, learned blocks, doors opened, teleport and gate links, timeouts and stops, put-backs, progress limits, the mounted pace, and the client check (a hidden wall, a hidden house probed in one go, a diagonal refused by its flank, doors and mobiles left alone, the height the client lands at). Commands: the cliloc passes (numbered arguments, nested and embedded references, the depth limit, markup to plain text), every no-client answer (items, journal, containers, skills, pixels, move), `ignoreitem`'s toggle and the ignore list's order, the skill table's sorted invariant, and the path-option parser. Events: the generated cave code checked at the Pascal suite's own offsets -- the drag and macro returns, the message cave's gate and call targets, both BlockInfo variants (including the sixth cdecl argument that crashed a live build), StepInfo's loop in both conventions, the property cave's request branch, the pathfind cave's fake tile, and 128 entries fitting before the done dword -- plus the text passes, a build with no addresses, and the big-endian ExEvent packets over a stand-in for the client's memory. Engine layer rule. Green. |
| `EasyUO.Parser.Tests` | `EuoConversion` ported with its Pascal suite (26 cases), the token list (`EuoTokens`, including the shared empty record optional arguments rely on), the frame state (`EuoScriptStack`: per-frame script and info lists, the 1001-entry GOSUB cap that checks before it increments, and the per-level call lines), the call-stack formatter (GoSub and CALL frames unwound innermost first, with each line number kept beside the text), the FINDJOURNAL window and match rules (the 500 boundary, the numbering restart, hidden lines, colour, the IN-style text test and the star), and STR REPLACE/PART/TRIM's text work (case-insensitive matching without overlap, edge and doubled separators, the '_' versus space rule), and the line-to-words steps (the continuation join, the '.' and ',' glue with the substitution hook that makes the array idiom work, and the variable-word test), and the pre-run MENU logic choice (forced modes, the nine 1.6-only sub-commands, the includecall scan of called files with cycle and runtime-name rules), plus the command registry (one name-to-handler table replacing the original's two scans, with the client gate, the explicit no-ops and duplicate rejection), and the editor's jump targets (GoSub's last-sub-wins, GoTo's nearest-label-below-first, the column test, and the names that only exist at run time having no target), and the block structure shared by folding and Format Script (braces versus one-line bodies, continuations, SUB versus RETURN, REPEAT/UNTIL, and idempotent re-indentation that changes nothing but leading whitespace, checked on the package's own two scripts -- 3000 lines each, formatted with only whitespace changing, a second pass changing nothing, and the self test already in house style). The three variable spaces (user, namespace local/global with the deliberate process-wide global store, and registry-persisted), the expression evaluator (the six precedence passes, parentheses by innermost pair, booleans as -1/0, the comparison asymmetry, IN/NOTIN and the bitwise not), conditional breakpoints (one comparison, numeric or case-insensitive text, malformed means always break), the SEND command's HTTP/1.0 POST against a loopback listener (the hand-built request, '$' as a line break, the read-until-close response and the header crop), and the OS command layer's testable half -- WAIT's duration and Cardinal wrapping, the shared key names, EXECUTE against a real harmless process, SOUND with a missing file, PIX with no window, both title accessors against a real window (DISPLAY and SHUTDOWN are left to the live client), and SQL -- the variable rewrite that turns `%x` into a bound parameter while leaving quotes, comments and arithmetic alone, byte-for-byte round-trips through SQLite, canonical-integer versus text versus NULL binding, row snapshots and counters, variable-safe column names, every failure landing in `LastError` rather than raising, the `euo_vars` key-value store across connections, and the progress handler aborting a long query on the break flag, plus the first interpreter slice -- the run state and `Clear`, the line engine (`PlayLine`, `ParseLine`, `LineInfo`, continuation joining, the comment rule), the sorted `#` variable table with the core system variables, SET's literal/arithmetic-shorthand forms and HALT/STOP, the MENU logic selection with its result variables, the interruptible Delay handshake, and the control-flow pass -- IF/ELSE including the extended lookahead, FOR up and down, WHILE/REPEAT/UNTIL, GOTO's outward search, GOSUB/SUB/RETURN with arguments and last-definition wins, CALL file loading, EXIT/EOF restart semantics, DELETEVAR and the local/global namespace stack; the text and waiting pass -- STR's full operation set (LEN/LOWER/UPPER/POS/COUNT/LEFT/RIGHT/MID/INS/DEL/REPLACE/PART/TRIM/JOIN/CONCAT), WAIT/WAITFOR/SLEEP with the `S_` seconds spelling and the tick bases, LINESPERCYCLE and ONHOTKEY; the SQL command end to end, from `SQL OPEN :memory:` through EXEC/QUERY/ROW/SAVE/LOAD/DELETE, the #Sql* counters and the break-flag interrupt; the OS command wrappers -- DISPLAY with its lock release, EXECUTE, SHUTDOWN, TERMINATE EUO/UO, UOXL, GET/SETUOTITLE, and BREAK/CONTINUE's loop-boundary scan; and the first client-gated command group (TILE, the shop pair, IGNOREITEM, HIDEITEM, SCANBUFFS, NEXTPOS/CONTPOS, CHOOSESKILL, TARGET, CMPPIX/SAVEPIX, MSG, MOVE, CLICK, KEY and IGNORECONT), registered with the client gate so they remain silent no-ops without a client, the full client-backed `#` read table -- character, container, item/find, journal, shop, tile, buff, mount and the read/write pair -- with the original's `if UOSel.Nr>0` N/A gate and `UScore` spelling; FINDITEM's visibility/container/ground/type filters, its underscore-separated ids and its 85 placeholders; and the journal pair -- SCANJOURNAL's 100-line window and DELETEJOURNAL bookmark, plus FINDJOURNAL's colour/text wait over `EuoJournalSearch`; EVENT/EXEVENT's property, drag, macro, container, skill/stat lock, pathfind, exmsg and custom EQUIP packet; SEND's HTTP POST response, run as a CALL frame named "send"; the executor -- the 50 ms worker, LPC batching, Play/Pause/Stop/StepInto/StepOver/StepOut transitions, breakpoint list and conditions, one-shot Run-to-Cursor, the display-box close on Stop, and the caught-exception LastError path; and PATH -- FIND/CAN/CHECK/SET/BLOCK/UNBLOCK/AVOID/LINK/GO/WALK/STEP/STOP/GET/FROM/CLEAR, the walker adapter over Position/PathFind/Step/OpenDoor/journal/live objects/Delay, and the path state words. Together with the parser's headless rule. Green. Deferred with the interpreter and the MENU engine: the Pascal suite's second fixture, which runs a script and a real MENU window to check #MenuButton, #MenuRes, the 1.6 notice and the 1.5 window being taken down. Green. |
| `EasyUO.Menu.Tests` | MENU 1.6 recording fixture integrity (23 probes, recorded from EasyUO 1.6 build 8921e689…), plus the MENU common primitives: the colour-keyed 24bpp image (including a draw after the first paint), flood fill, VCL/system colour conversion, Symbol-font PUA remapping, the form/button defaults; the 1.5 logic -- the named-control table, GET/SET/GETNUM, edit/memo/check/combo/list round trips, the interpreter dispatch, and the 1.6-only notice; the functional 1.6 surface -- form/panel/text/button/edit/memo/check/radio/combo/list/image/shape, the registry, the GET/SET answers and the compiled property table (GETPROP/SETPROP/GETDEF/SETDEF/PUSHDEF/POPDEF), plus the interpreter dispatch, the report-only golden replay -- nineteen report probes green, its recorded clicks injected with `MenuButton.PerformClick`; the forms geometry replay -- the recorded client sizes, positions and child bounds all green; and the explicit image pixel comparison -- the four captures pass within the recorded 15% rasterisation tolerance. |
| `EasyUO.App.Tests` | UI-thread marshalling round trip and product naming. Green. The editor shell (tabs, Run/Stop/Step, open/save, variable view) is built but not driven by a test yet. |

Last full run: 724 passed, 0 failed, 0 skipped. The client-data parity test -- the M1 gate --
runs as part of a normal test run: it is the 220-version comparison against the fixture extracted
from the original Delphi 7 tables.
The process-memory tests open a handle to the test process itself and claim fixed low addresses;
where the OS refuses, they skip with an explicit reason rather than failing. The client-detection
tests create their own invisible windows, so they need no UO client; what still needs one -- the
two version fingerprints and a real attach -- is exercised live.

---

## 9. Staging

| Stage | Content | Done when |
|---|---|---|
| M0 | Repository, build, string rules, fixture harness, three spikes | `dotnet build` and `dotnet test` green; a topmost window over the client, Scintilla fold levels, and a background-thread → UI `Invoke` round trip all demonstrated |
| M1 | `common/` + engine | The 220-version golden fixture matches value for value; tile, map and pathfinding fixtures green |
| M2 | Parser, executor, SQL, TCP comm | Ported parser tests green; `all-commands-test.euo` output matches the Pascal build |
| M3 | MENU 1.5 + 1.6 | `menu16` golden probes replay; geometry, alpha and pixels within the recorded tolerance |
| M4 | App shell, editor, find, variable tree | The app is a daily driver: open, edit, breakpoint, step, run |
| M5 | `uo.dll` exports (NativeAOT) | Native `uo.dll` loads externally; the 29 `_UO*` exports exist; `Version` returns 3 |
| M6 | Designer, updater, packaging | Pascal repository can retire (updater scanner and designer preview are in; the designer canvas/inspector and packaging remain) |

### Where the port had got to

`common/`, the whole `uo/` engine, seventeen parser units and the first interpreter slice are
ported and green (933 tests). The interpreter now has its state, `Clear`, the line engine, the
variable table, SET/HALT, the control-flow pass (IF/ELSE, FOR, WHILE/UNTIL, GOTO, GOSUB/SUB/
RETURN, CALL, EXIT, DELETEVAR and namespaces), the text/waiting pass (STR, WAIT/WAITFOR/SLEEP,
LINESPERCYCLE, ONHOTKEY), the SQL command end to end, and the OS wrappers (DISPLAY, EXECUTE,
SHUTDOWN, TERMINATE, UOXL, titles, BREAK/CONTINUE) and the simple client-gated group (tile, shop,
ignoreitem, hideitem, scanbuffs, container/target, pixels, msg/move/click/key, ignorecont). Its
interpreter is complete except for the MENU window layer. The MENU common layer, the 1.5 logic
and the functional 1.6 controls/commands are ported behind `IMenuEngine`. All nineteen 1.6
report probes replay green; the report replay now injects the recording's clicks, so the
`duplicates` probe (clicking the unreachable duplicate) is green too. The geometry replay is
green as well: every recorded `forms` step matches the port's captions, shown state, client
sizes, positions and child control bounds (the outer frame chrome and window styles are the
recording machine's, not script geometry). The four `image` captures pass the pixel
comparison within the recording's 15% rasterisation tolerance (currently 5.4%, 13%, 1% and
1.6%): the port draws through GDI+ where 1.6 used GDI pens, and keeps the last column of a
`menu image file` picture that 1.6's OLE loader lost. The executor runs scripts on its worker thread, and `NeoEzUO.exe` now has a
script-tab editor with Run/Pause/Stop/Step, open/save, a live variable view, a shared sandstone
palette (editor, designer and updater), the EasyUO syntax highlighter, Find/Replace window,
Ctrl+Space completion, the pause-time call-stack panel and the breakpoint commands (toggle, run
to cursor, condition and clear, with a dot in the editor's gutter and the line list in the status
bar). Its toolbar carries the Pascal icon set, and its registry settings (the move-cursor flag
behind `#Opts`, Find's options and history, the recent-file list and the panel's visibility) are
in. The MENU Designer
now opens/saves scripts and previews them through the real 1.6 engine, and its headless core is
ported and tested: the document model and type tables (`Menu.Design/MdModel`, `MdTypes`), the
canvas geometry (`MdGeometry`), the interpreter-faithful line reader (`MdScript`), the script
generator (`MdGenerate`) and the script importer (`MdImport`, which replays the lines through a
real `Menu16`), the canvas engine and preview (`MdEngine`), designer files (`MdFile`) and the
property inspector's headless value handling (`MdProperties`). Its palette, structure tree, one
tab and live canvas per form, property inspector, script pane and messages, undo/redo, grid and
snap settings and F9 preview are in; the canvas hosts the real 1.6 surfaces with a
`WM_NCHITTEST` window procedure in front so the designer gets the mouse. Its canvas is
gridded and snaps, its toolbar and palette use the Pascal icon sets (16x16 outline and 24x24
component glyphs), and its script pane is highlighted with the editor's own `EuoSyntax`
vocabulary, moved to `EasyUO.Common/Syntax` so both windows share it. Two MENU parity gaps
found on the way are fixed: `menu shape` registers as `MT_IMAGE` (as in 1.6) and keeps its line
and fill flags, so a shape in a script is no longer a filled panel. The Updater has its real scan
window. `uo.dll` is now a NativeAOT shared library: the 171-row function table, the parameter
masks, `Query`/`Execute`, the property Get/Set dispatch and the method calls are ported, and the
29 `_UO*` exports load from a native caller (`tools/uo-dll-smoke.ps1` runs Version, Query and
Execute against the published library). The live-client side of the new group is
verified by the engine tests, not yet end to end through a fake client. SQL was ported before the interpreter because `Clear` calls `Sql.Close`
and the unit is independently testable; its interpreter-driven cases can follow as `SqlProc`
lands.

The build stamps `#ReforgedVer`, the title bars and the generator's header with the Pascal
scheme `YY.MM.DD.<commit>`: `tools/gen-version.ps1` writes `src/EasyUO.Common/ReforgedVersion.cs`
before that project builds, and the file is git-ignored.

A live check of the published `uo.dll` against a 7.0.119.0 `client_beta.exe` attaches and answers
`CliNr`, `CliCnt`, `CliVer`, `Shard`, the character position, name and every status-gump value
(Hits/Mana/Stam, Str/Dex/Int, Gold, Weight, AR, followers) exactly as the client's status window
shows. That client no longer links the status gump from the character field the older layout
uses; `GetStat` now falls back to the `"status gump"` node in the client's gump list, which has
the same stat layout. The check also found `Gold` reading a compact-layout offset the original
never used (it is back to the original's `BSTATNAME + $34` dword), and `CharID` reading zero until
it falls back to the character object's serial eight bytes after the shared item-header offset.

The same session exercised the read-only method dispatch through the native `uo.dll` against the
release `client.exe` (7.0.118.46): `GetSkill`, `GetPix`, `ScanBuffs`, `ScanItems` (180 items),
`GetItem`, `ScanJournal`/`GetJournal`, `GetCont`, `GetShop`, `TileInit`/`TileCnt`/`TileGet`
(the floor under the character: type 1036, z 20, "wooden floor") and `PathCan` (ok at z 20) all
answered; clicks, movement and input were deliberately not sent.

One finding from starting the interpreter, recorded here so it is not rediscovered the hard way:
its `Clear` is a hub, not a reset. It clears the frame stack, the variables and the namespace
stack, and also calls `UOCmd.IgnoreItemReset`, `MenuStart` (MENU 1.5/1.6 selection), `Sql.Close`
(rolling back a transaction a stopped script left open), `PathReset` and `UOVar.IgnoreCont`. A
first slice of the interpreter therefore needs the *interfaces* of the commands, MENU, SQL and
path collaborators first -- which is why the plan's per-unit order (interpreter, then executor,
SQL and MENU) is not the build order. The practical order is:

1. the collaborators' contracts the interpreter touches in `Create`/`Clear`, then the
   interpreter's state, `Clear` and `PlayLine` -- done, with MENU's window layer still open;
2. `ParseLine`, `LineInfo` and the label/GOSUB/loop bookkeeping -- done;
3. the expression-driven commands, the client-gated group, FINDITEM, the journal pair, SEND,
   EVENT/EXEVENT and PATH -- done;
4. the MENU engine.

The deferred Pascal fixtures line up with that: `EuoMenuSelect`'s second fixture and the
`EuoBreakCondition` unit both need an interpreter that can run a script, and `EuoBlocks`' two
own-script cases are already green.
