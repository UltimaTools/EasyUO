# Changelog

All notable changes to NeoEzUO are recorded here. The product was formerly
called EasyUO Reforged (C#).

## 0.1.0 - 2026-11-23

The first NeoEzUO release. It is the C# port of EasyUO, built on the EasyUO
Reforged Pascal port.

### Added

- The EasyUO script language: parser, expressions, interpreter, executor,
  control flow, SQL, TCP/SEND, waiting, hotkeys and the full client command set.
- MENU 1.5 and 1.6 windows, including the 1.6 report, geometry and image parity
  tests recorded from the original EasyUO 1.6.
- `NeoEzUO.exe`, a script editor and runner with find/replace, completion,
  variable view, call stack, breakpoints and the MENU Designer launch.
- `NeoEzUOMenuDesigner.exe`, the visual MENU 1.6 designer.
- `NeoEzUOUpdtr.exe`, the client-version and offset scanner.
- `uo.dll`, the NativeAOT shared library with the original 29 `_UO*` exports and
  the version-3 C ABI.
- `#NeoEzVer`, returning the same build version as `#ReforgedVer`.

### Compatibility

- `.euo` scripts keep their extension and run unchanged.
- `uo.dll` keeps its filename and ABI.
- `#EUOVer` still returns `1_50_00`.
- `#ReforgedVer` is kept for existing scripts.

### Changed

- The product, executables and registry keys are renamed from EasyUO Reforged to
  NeoEzUO. Existing `HKCU\Software\EasyUO` and designer settings are imported on
  first start.
- NeoEzUO's original C# code is closed source for now, under the proprietary
  terms in `LICENSE`. Use is personal and non-commercial; complete, unmodified
  release packages may be redistributed free of charge, and commercial use
  requires a separate written license. The license and attribution files
  separate it from the inherited BSD 2-Clause portions and other third-party
  work (`THIRD-PARTY-NOTICES.md`); reference copies of the old license texts
  are in `licenses/`.
- README, Help and About include the Cheffe attribution and the independence
  disclaimer.

### Known limitations

- The release is not code-signed. Windows SmartScreen and some antivirus tools
  may warn.
- Live-client checks require a running 32-bit UO client and are not part of the
  normal test run.
- The test fixtures contain UO client data and recordings and are not included in
  the release package.
