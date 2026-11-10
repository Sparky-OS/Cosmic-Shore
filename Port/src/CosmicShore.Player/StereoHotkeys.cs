using System;
using System.Diagnostics;
using CosmicShore.Engine.InputSystem;

namespace CosmicShore.Player
{
    /// <summary>
    /// The player's only 3D shortcut: F10 opens the desktop's Display Settings, where the screens' 3D modes, the eye swap and the
    /// depth limits are set (Plasma's System Settings, the Display and Monitor page). Everything else about 3D output belongs to the
    /// desktop; the player's own options are 3D on or off and the resolution of each eye (--stereo, --stereo-eye).
    /// </summary>
    static class StereoHotkeys
    {
        public static void Tick()
        {
            if (Keyboard.current is { } keys && keys.f10Key.wasPressedThisFrame) OpenDisplaySettings();
        }

        public static void OpenDisplaySettings()
        {
            // Plasma 6: System Settings' Display and Monitor module is kcm_kscreen.
            foreach (var (program, args) in new[] { ("systemsettings", "kcm_kscreen"), ("kcmshell6", "kcm_kscreen") })
            {
                try
                {
                    Process.Start(new ProcessStartInfo(program, args) { UseShellExecute = false })?.Dispose();
                    Console.WriteLine($"[stereo] opened Display Settings ({program} {args})");
                    return;
                }
                catch (System.ComponentModel.Win32Exception) { }
            }
            Console.WriteLine("[stereo] Display Settings could not be opened: neither systemsettings nor kcmshell6 is installed (Plasma's System Settings, Display and Monitor page)");
        }
    }
}
