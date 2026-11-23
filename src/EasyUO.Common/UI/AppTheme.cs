// Copyright (c) 2026 credzba.
// This file is part of NeoEzUO. See LICENSE and THIRD-PARTY-NOTICES.md.

using System.Drawing;

namespace EasyUO.Common.UI
{
    /// <summary>
    /// The warm sandstone palette shared by EasyUO, the MENU Designer and the Updater. Keeping
    /// the colours in one place is what stops the three windows drifting apart, and gives a later
    /// Tools &gt; Dark Mode a single palette to replace.
    ///
    /// Script-created MENU windows keep their own colours: those are game UI, not app chrome.
    /// </summary>
    public static class AppTheme
    {
        /// <summary>The editing and dialog surface.</summary>
        public static readonly Color Background = Color.FromArgb(242, 232, 212);

        /// <summary>The slightly darker margin beside the editor.</summary>
        public static readonly Color Gutter = Color.FromArgb(232, 220, 198);

        /// <summary>The line separating the gutter from the text.</summary>
        public static readonly Color GutterEdge = Color.FromArgb(208, 192, 166);

        /// <summary>Primary text on <see cref="Background"/>.</summary>
        public static readonly Color Text = Color.Black;

        /// <summary>Breakpoint dots and other small warm-red accents.</summary>
        public static readonly Color Accent = Color.FromArgb(196, 32, 32);

        /// <summary>The designer canvas around a form: a shade darker than the chrome.</summary>
        public static readonly Color Workspace = Color.FromArgb(214, 200, 174);

        /// <summary>The grid dots on a form.</summary>
        public static readonly Color WorkspaceDot = Color.FromArgb(196, 180, 152);

        /// <summary>The title bar of the form on show.</summary>
        public static readonly Color Header = Color.FromArgb(179, 154, 116);

        /// <summary>The title bar of the other forms.</summary>
        public static readonly Color HeaderInactive = Color.FromArgb(205, 190, 162);

        /// <summary>Title text on <see cref="Header"/> and <see cref="HeaderInactive"/>.</summary>
        public static readonly Color HeaderText = Color.FromArgb(48, 36, 20);

        /// <summary>Selection outlines and handles on the designer canvas.</summary>
        public static readonly Color Selection = Color.FromArgb(150, 64, 32);

        /// <summary>A snap guide line.</summary>
        public static readonly Color Guide = Color.FromArgb(160, 40, 120);

        /// <summary>A panel's faint outline, since a panel is often its form's colour.</summary>
        public static readonly Color PanelOutline = Color.FromArgb(150, 130, 100);

        /// <summary>A property row the generator had to change: a warm warning tint.</summary>
        public static readonly Color Warning = Color.FromArgb(250, 220, 186);
    }
}
