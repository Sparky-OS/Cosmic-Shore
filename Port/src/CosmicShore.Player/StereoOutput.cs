using System;
using System.Runtime.InteropServices;
using CosmicShore.Engine;
using CosmicShore.Gameplay;
using CosmicShore.Render;
using Silk.NET.Windowing;

namespace CosmicShore.Player
{
    /// <summary>
    /// The player's 3D output on a Linux desktop whose compositor takes stereo declarations (Stereo KWin): the window is
    /// declared once as full side by side (libstereo-declare), the two eyes are drawn into its two halves, and the depth comes
    /// from the person's depth limits, which the compositor writes on the window (<c>_KDE_NET_WM_STEREO_DEPTH_LIMITS</c>,
    /// declaration support version 10) from the person's settings for the screen the window is on. The player offers no output
    /// format and no eye swap: every format is the desktop's. The window is an X11 window (Xwayland on a Wayland session).
    /// </summary>
    internal static unsafe class StereoOutput
    {
        const string DeclareLib = "libstereo-declare.so.1", X11Lib = "libX11.so.6";
        const int SbsFull = 3, ClassGame = 3, GameStereo3D = 2;
        /// <summary>The first declaration version that tells a window its depth limits.</summary>
        public const uint LimitsVersion = 10;
        /// <summary>The first declaration version that makes the declared X11 window hold both eyes (twice the created width).</summary>
        public const uint DoubledWindowVersion = 3;

        [DllImport(DeclareLib)] static extern uint stereo_supported_x11(nint display);
        [DllImport(DeclareLib)] static extern int stereo_declare_x11(nint display, nuint window, int layout, int contentClass, uint subclass);
        [DllImport(DeclareLib)] static extern int stereo_declare_x11_one_view_size(nint display, nuint window, uint width, uint height);
        [DllImport(DeclareLib)] static extern int stereo_remove_x11(nint display, nuint window);
        [DllImport(X11Lib)] static extern nint XInternAtom(nint display, [MarshalAs(UnmanagedType.LPStr)] string name, int onlyIfExists);
        [DllImport(X11Lib)] static extern int XGetWindowProperty(nint display, nuint window, nint property, nint offset, nint length, int delete,
            nint reqType, out nint actualType, out int actualFormat, out nuint nitems, out nuint bytesAfter, out nint prop);
        [DllImport(X11Lib)] static extern int XFree(nint data);
        [DllImport(X11Lib)] static extern int XFlush(nint display);

        static nint s_display, s_atomLimits;
        static nuint s_window;

        /// <summary>3D output is on: the window is declared and the compositor takes the declaration.</summary>
        public static bool Active { get; private set; }

        /// <summary>The compositor's declaration support version (0 when none); read at <see cref="Declare"/>.</summary>
        public static uint Support { get; private set; }

        /// <summary>The person's depth limits for this window's screen, in the screen's pixels: how far infinity sinks and how far the nearest point may pop.</summary>
        public static float SunkPx { get; private set; }
        public static float PoppedPx { get; private set; }
        public static bool HaveLimits { get; private set; }

        /// <summary>The size one eye is shown at, in the screen's pixels (the window's own size, or what <c>--size</c> asked for).</summary>
        public static int ShownWidth { get; private set; }

        /// <summary>One line for the person: what the 3D output is doing and why, said whatever the state.</summary>
        public static string Status { get; private set; } = "3D off";

        /// <summary>
        /// Declares <paramref name="window"/> as full side by side. Returns false, with <see cref="Status"/> saying why, when
        /// this window is not an X11 window or the desktop does not take declarations or does not hold both eyes in the
        /// window: the player then stays 2D and says so, never a half-working 3D.
        /// </summary>
        public static bool Declare(IView window, int shownWidth, int shownHeight, int eyeWidth, int eyeHeight)
        {
            Active = false;
            if (!OperatingSystem.IsLinux())
            {
                Status = "3D output through a compositor's stereo declaration is Linux only (libstereo-declare); the picture stays 2D";
                return false;
            }
            try { return DeclareLinux(window, shownWidth, shownHeight, eyeWidth, eyeHeight); }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
            {
                Status = $"3D output needs libstereo-declare (the libstereo-declare1 package) and libX11: {e.Message.Split('\n')[0]}; the picture stays 2D";
                return false;
            }
        }

        static bool DeclareLinux(IView window, int shownWidth, int shownHeight, int eyeWidth, int eyeHeight)
        {
            var native = window.Native;
            if (native?.X11 is not { } x11)
            {
                Status = "3D output needs this player's X11 window (Xwayland on a Wayland session); this window is not one, so the picture stays 2D";
                return false;
            }
            s_display = x11.Display;
            s_window = x11.Window;
            Support = stereo_supported_x11(s_display);
            if (Support < DoubledWindowVersion)
            {
                Status = Support == 0
                    ? "3D output needs a desktop that takes stereo declarations (Stereo KWin); this one announces none, so the picture stays 2D"
                    : $"3D output needs declaration support version {DoubledWindowVersion} or later (this desktop announces {Support}), so the picture stays 2D";
                return false;
            }
            int r = stereo_declare_x11(s_display, s_window, SbsFull, ClassGame, GameStereo3D);
            if (r != 0)
            {
                Status = $"the desktop refused the 3D declaration (error {-r}), so the picture stays 2D";
                return false;
            }
            ShownWidth = shownWidth;
            if (eyeWidth != shownWidth || eyeHeight != shownHeight)
                stereo_declare_x11_one_view_size(s_display, s_window, (uint)shownWidth, (uint)shownHeight);
            XFlush(s_display);
            s_atomLimits = XInternAtom(s_display, "_KDE_NET_WM_STEREO_DEPTH_LIMITS", 0);
            Active = true;
            Camera.StereoOutput = true;
            Status = Support >= LimitsVersion
                ? "3D on: waiting for the desktop's depth limits"
                : $"3D on, but this desktop (declaration support version {Support}) gives no depth limits (version {LimitsVersion} does): both eyes are the same picture until it does";
            return true;
        }

        /// <summary>Takes the declaration back (3D off): the window is a plain 2D window again.</summary>
        public static void Remove()
        {
            if (!Active) return;
            stereo_remove_x11(s_display, s_window);
            XFlush(s_display);
            Active = false;
            HaveLimits = false;
            Camera.StereoOutput = false;
            Status = "3D off";
        }

        /// <summary>Reads the depth limits the compositor wrote on the window (two 24.8 fixed-point values: sunk, popped), when it has.</summary>
        public static void ReadLimits()
        {
            if (!Active || Support < LimitsVersion) return;
            int rc = XGetWindowProperty(s_display, s_window, s_atomLimits, 0, 2, 0, 0 /* AnyPropertyType */, out _, out int format, out nuint n, out _, out nint data);
            try
            {
                if (rc != 0 || data == 0 || format != 32 || n < 2)
                {
                    if (HaveLimits) { HaveLimits = false; Status = "3D on: the desktop withdrew the depth limits, both eyes are the same picture"; }
                    return;
                }
                long* v = (long*)data;   // Xlib hands 32-bit properties as C longs
                float sunk = v[0] / 256f, popped = v[1] / 256f;
                if (!HaveLimits || sunk != SunkPx || popped != PoppedPx)
                {
                    SunkPx = sunk; PoppedPx = popped; HaveLimits = true;
                    Status = $"3D on: depth limits from the desktop, sunk {sunk:0.##} px, popped {popped:0.##} px";
                    Console.WriteLine($"[stereo] {Status}");
                }
            }
            finally { if (data != 0) XFree(data); }
        }

        /// <summary>
        /// The distance from the camera to the zero-parallax plane: the vessel the camera follows (what the person looks at sits
        /// at the screen; nearer comes out of it, farther goes in), else the camera's own convergence (Unity's default 10).
        /// </summary>
        public static float PlaneDistance(Camera cam)
        {
            var follow = cam.GetComponent<CustomCameraController>()?.FollowTarget;
            if (follow != null)
            {
                float d = Vector3.Distance(cam.transform.position, follow.position);
                if (d > cam.nearClipPlane * 2f) return d;
            }
            return Math.Max(cam.stereoConvergence, cam.nearClipPlane * 2f);
        }

        /// <summary>
        /// Sets the camera's separation so that infinity sinks exactly <see cref="SunkPx"/> screen pixels: with a plane at
        /// <c>C</c> and the projection's horizontal scale <c>m00</c> (tangent units to normalised x), the two eyes' images of a point
        /// at infinity are <c>e m00 / C</c> apart in normalised x, that is <c>e m00 w / (2 C)</c> pixels of an eye <c>w</c> wide.
        /// The limit is in the pixels the eye is shown at, so it is scaled by the eye's resolution over the size it is shown at.
        /// <paramref name="postScale"/> is how much the post stack magnifies a horizontal shift at its widest (<c>PostPass.PaniniParallaxScale</c>).
        /// No limits, no separation: both eyes are the same picture (said in <see cref="Status"/>).
        /// </summary>
        public static void Apply(Camera cam, int eyeWidth, float postScale = 1f)
        {
            float c = PlaneDistance(cam);
            cam.stereoConvergence = c;
            if (!HaveLimits || cam.orthographic) { cam.stereoSeparation = 0f; return; }
            float m00 = cam.projectionMatrix.m00;   // the mono matrix: no eye is being drawn
            float sunkEyePx = SunkPx * eyeWidth / Math.Max(1, ShownWidth);
            // A lens in the post stack (the Panini projection) widens the parallax on the screen: the limit is the widest, so it is never exceeded.
            cam.stereoSeparation = 2f * c * sunkEyePx / (m00 * eyeWidth * Math.Max(1f, postScale));
        }

        /// <summary>How far the nearest point may be from the camera before it comes out of the screen past the popped limit: <c>C s / (s + p)</c>.</summary>
        public static float PoppedLimitDistance(float planeDistance)
            => SunkPx + PoppedPx > 0f ? planeDistance * SunkPx / (SunkPx + PoppedPx) : 0f;
    }
}
