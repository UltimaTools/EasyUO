// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System;

namespace EasyUO.UoDll
{
    /// <summary>
    /// The parts of the external API that need no client and no native host yet.
    ///
    /// The real surface is the Pascal <c>uo.lpr</c> export list: <c>_UOOpen@0</c>,
    /// <c>_UOClose@0</c>, <c>_UOVersion@0</c>, one entry per scripting function, all
    /// <c>stdcall</c>-decorated names. Those become NativeAOT exports in stage M4. Until
    /// then this type holds the two facts an external consumer can already rely on: the
    /// API version and the calling convention's stack direction assumptions.
    /// </summary>
    public static class UoApi
    {
        /// <summary>
        /// The value the original <c>Version</c> export returns. Consumers compare it
        /// against a minimum; changing it would make every existing caller think it talks to
        /// a different API.
        /// </summary>
        public const int ApiVersion = 3;

        /// <summary>Corresponds to <c>_UOVersion@0</c>.</summary>
        public static int Version()
        {
            return ApiVersion;
        }
    }
}
