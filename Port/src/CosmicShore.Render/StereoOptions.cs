using System;

namespace CosmicShore.Render
{
    /// <summary>
    /// The player's 3D output settings: whether it hands the compositor two eyes, and at what resolution each eye is drawn.
    /// Nothing else is offered: the packing is always full side by side, declared once, and every output format, the eye
    /// swap and the depth belong to the desktop (Stereo KWin's outputs and the person's depth limits).
    /// Set once at startup (the project settings, COSMIC_SHORE_STEREO / COSMIC_SHORE_STEREO_EYE, or the player's
    /// --stereo / --stereo-eye); the player reads them every frame.
    /// </summary>
    public static class StereoOptions
    {
        /// <summary>3D output on: the scene is drawn once per eye and handed over as one full side by side picture.</summary>
        public static bool Enabled;

        /// <summary>
        /// Render resolution per eye, in pixels; 0 = the size one eye is shown at (the window's own size). Each eye is
        /// drawn at exactly this size and never stretched or squeezed here; the compositor scales once, at the output.
        /// </summary>
        public static int EyeWidth, EyeHeight;

        public static void FromEnvironment()
        {
            var on = Environment.GetEnvironmentVariable("COSMIC_SHORE_STEREO");
            if (on is "1" or "on" or "true") Enabled = true;
            else if (on is "0" or "off" or "false") Enabled = false;
            if (TryParseSize(Environment.GetEnvironmentVariable("COSMIC_SHORE_STEREO_EYE"), out int w, out int h)) { EyeWidth = w; EyeHeight = h; }
        }

        /// <summary>"WxH" with both sides from 64 to 16384; anything else is refused (the caller says so).</summary>
        public static bool TryParseSize(string text, out int w, out int h)
        {
            w = h = 0;
            if (string.IsNullOrEmpty(text)) return false;
            var parts = text.Split('x', 'X');
            return parts.Length == 2 && int.TryParse(parts[0], out w) && int.TryParse(parts[1], out h)
                && w is >= 64 and <= 16384 && h is >= 64 and <= 16384;
        }
    }
}
