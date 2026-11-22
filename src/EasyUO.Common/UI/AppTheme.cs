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
    }
}
