// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;

// Shared types used across every EasyUO project.
//
// TARGET ADDRESSES. The Pascal original types addresses inside the UO client process
// as `TTargetAddr = type Cardinal` (common/uotypes.pas), deliberately NOT as a host
// pointer, because the target is always a 32-bit process while the host is 64-bit.
// The C# equivalent is a plain `uint`: keep it a uint everywhere, name it
// `address`/`targetAddress`, and convert to a nint/IntPtr only at the point of a
// Win32 call (ReadProcessMemory and friends). Never store one in a pointer-typed
// field or in a `ref` that outlives the call.

namespace EasyUO.Common
{
    /// <summary>
    /// The Pascal <c>TDelayFunc</c> (declared identically in uocommands.pas and
    /// uoevents.pas, unified in common/uotypes.pas): the engine's blocking waits call
    /// this instead of sleeping, so the interpreter's Stop / Pause / Break state can
    /// abort them. Returns False when the wait was interrupted and the caller must
    /// unwind.
    /// </summary>
    /// <param name="duration">Ticks, not milliseconds: 50 ms each, as everywhere in
    /// EasyUO except SLEEP.</param>
    public delegate bool DelayFunc(uint duration);
}
