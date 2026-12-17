// Wallpaper mode: same design as the Electron edition's "就地融合" (in-place blend):
// keep panel position/size, adapt palette from the desktop wallpaper, click-through on
// empty areas, Alt+N mini/full toggle. True WorkerW parenting is deliberately NOT used -
// the Electron edition tried it and windows turn black (documented in main.js notes).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WallpaperMemo
{
    public class WallpaperMode
    {
        readonly Shell shell;
        string mode = "normal";      // normal | wallpaper

        // --- Win32 ---
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetWindowLong(IntPtr hWnd, int nIndex);
        [DllImport("user32.dll")]
        static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
        [DllImport("user32.dll")]
        static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
        [DllImport("user32.dll")]
        static extern bool UnregisterHotKey(IntPtr hWnd, int id);
        const int GWL_EXSTYLE = -20;
        const int WS_EX_TRANSPARENT = 0x20;
        const int WS_EX_LAYERED = 0x80000;
        const int WS_EX_TOPMOST = 0x8;
        static readonly IntPtr HWND_TOP = new IntPtr(0);
        static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        const uint MOD_ALT = 0x1;
        const uint VK_N = 0x4E;

        IntPtr hwnd;

        public WallpaperMode(Shell shell)
        {
            this.shell = shell;
            // NOTE: BtnMode.Click is bound by Shell AFTER construction (RebuildUi recreates
            // the button, so a constructor-time binding would be lost on skin switch)
            shell.SourceInitialized += (s, e) =>
            {
                hwnd = new WindowInteropHelper(shell).Handle;
                var src = HwndSource.FromHwnd(hwnd);
                src.AddHook(WndProc);
                RegisterHotKey(hwnd, 1, MOD_ALT, VK_N); // Alt+N
            };
            // global-cursor polling: a click-through window receives no MouseMove,
            // so the ONLY reliable way in/out of transparency is polling (Electron edition
            // uses the same design). Timer runs only in wallpaper mode.
            // 2026-12-17 user: Win+D must NOT shrink the wallpaper wall. Research + live
            // test showed the shell's show-desktop minimize arrives through NO interceptable
            // message (no WM_SYSCOMMAND, no WM_WINDOWPOSCHANGING — community Spy++ work and
            // a synthetic-key test on this machine both confirm). WorkerW desktop-layer
            // embedding (the wallpaper-engine route) was probed and REJECTED: the icon layer
            // (SysListView32) sits ABOVE the embed WorkerW and eats every desktop click
            // (WindowFromPoint proof), so an input-taking memo cannot live there.
            // WS_EX_TOPMOST survives Win+D but would cover every app window (rejected:
            // user explicitly wants non-topmost). => repair instead of prevent: a dedicated
            // 40ms timer (IsIconic is a ~1µs call) catches ANY minimize path and undoes it
            // with SW_SHOWNOACTIVATE within ~one tick — no visible flicker. Runs ONLY in
            // wallpaper mode; normal windows keep standard Win+D behavior.
            ctTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            ctTimer.Tick += (s, e) => { if (mode == "wallpaper") UpdateClickThrough(); };
            ctTimer.Start();
            // 2026-12-17 round 5 — user verdict on round 4: flicker gone, but the episode
            // TOPMOST leaked ("我用其他应用，他也会在上方"), and the goal was restated: the
            // wall belongs to the desktop — fused with the wallpaper, surviving Win+D /
            // show-desktop, NEVER covering apps. A promote/demote state machine cannot
            // guarantee that; one anchor invariant can:
            //
            //     THE WALL ALWAYS SITS DIRECTLY ABOVE THE DESKTOP LAYER.
            //
            // 200ms heartbeat (round 8): walk up for the nearest desktop-layer window
            // (Progman / WorkerW) above us. Win11 normally keeps such layers ABOVE the
            // wall's resting slot, so "desktop above" alone is NOT an episode signal —
            // the gate is the foreground: a real visible app (cameBack) => let the app
            // cover the wall (round-5 promoted unconditionally and fought every window:
            // flicker + swallowed clicks, user's Win11 report). Desktop above AND the
            // user left for the desktop (Win+D / desktop click / everything minimized)
            // => shell.Topmost=true once and ride the episode; a 1.5s post-demote
            // cooldown blocks ping-pong. Uncovered + episode really over (shell sank OR
            // user came back) => Topmost=false and glue directly above the icon-hosting
            // WorkerW (above SysListView32 so clicks reach us, below every app). No blind
            // hysteresis — it demoted mid-episode and re-promoted (2s flicker).
            repairTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
            repairTimer.Tick += (s, e) =>
            {
                if (mode != "wallpaper" || hwnd == IntPtr.Zero) return;
                RECT rc;
                GetWindowRect(hwnd, out rc);
                if (rc.Left <= -30000 || rc.Top <= -30000)
                {
                    // off-screen variant (SO#65028303): show-desktop moved us to -32000
                    WLog("OFFSCREEN rect=(" + rc.Left + "," + rc.Top + ") -> restoring to last good");
                    SetWindowPos(hwnd, HWND_TOP, lastGoodX, lastGoodY, 0, 0,
                        SWP_NOSIZE | SWP_NOACTIVATE | (lastGoodSet ? 0 : SWP_NOMOVE));
                    return;
                }
                if (rc.Right > rc.Left && rc.Bottom > rc.Top)
                {
                    lastGoodX = rc.Left; lastGoodY = rc.Top; lastGoodSet = true;
                }
                if (IsIconic(hwnd))
                {
                    WLog("MINIMIZE_DETECTED rect=(" + rc.Left + "," + rc.Top + ") -> restore");
                    ShowWindow(hwnd, SW_SHOWNOACTIVATE);
                    lastAnchorTick = 0;   // re-glue on the next 40ms tick, not after the heartbeat
                    return;
                }
                if (Environment.TickCount - lastAnchorTick < 200) return;
                lastAnchorTick = Environment.TickCount;

                // Round 9 signals. The user's Win11 windlog (2026-12-17 20:25-20:27)
                // proved: a stray WorkerW normally sits ABOVE the wall's resting slot,
                // so "desktop above" is the normal state, not an episode; and Progman
                // sits at the BOTTOM always, so "shell sank" (shellBottom) was a
                // permanently-true garbage signal that demoted every promote = the
                // oscillation. Both signals are gone. What remains:
                //   appsVisible = any visible non-desktop window outside our process
                //                 (show-desktop minimizes everything => false => episode)
                //   cameBack    = a real visible app is in the foreground
                IntPtr shellW = GetShellWindow();
                IntPtr fg = GetForegroundWindow();
                string fgc = fg == IntPtr.Zero ? "" : ClassOf(fg);
                bool cameBack = fg != IntPtr.Zero && fg != hwnd && !IsIconic(fg) && IsWindowVisible(fg)
                    && fgc != "Progman" && fgc != "WorkerW" && fgc != "#32768";
                uint selfPid = GetCurrentProcessId();
                bool appsVisible = false;
                EnumWindows(delegate(IntPtr h, IntPtr l)
                {
                    if (appsVisible) return false;
                    if (!IsWindowVisible(h) || IsIconic(h)) return true;
                    uint p2;
                    GetWindowThreadProcessId(h, out p2);
                    if (p2 == selfPid) return true;              // our own toast overlays etc.
                    string c2 = ClassOf(h);
                    if (c2 == "Progman" || c2 == "WorkerW" || c2 == "#32768"
                        || c2 == "Shell_TrayWnd" || c2 == "Shell_SecondaryTrayWnd") return true;
                    appsVisible = true;
                    return false;
                }, IntPtr.Zero);

                // 1) a desktop layer above us?
                IntPtr cover = IntPtr.Zero;
                IntPtr w = GetWindow(hwnd, GW_HWNDPREV);
                int guard = 0;
                while (w != IntPtr.Zero && guard++ < 250)
                {
                    clsSb.Clear();
                    GetClassName(w, clsSb, 64);
                    string c = clsSb.ToString();
                    if (c == "WorkerW" || c == "Progman") { cover = w; break; }
                    w = GetWindow(w, GW_HWNDPREV);
                }
                if (cover != IntPtr.Zero)
                {
                    if (!coveredLogged) { WLog("COVERED_BY " + ClassOf(cover) + " steps=" + guard); coveredLogged = true; }
                    if (appsVisible)
                    {
                        // Normal Win11 state: slot the wall directly above the covering
                        // layer — a pure Z-slot move, NO topmost band, so the wall stays
                        // below every app window (user complaint "点桌面跳到应用上方" dies
                        // here) and the next beat converges above the topmost layer.
                        IntPtr above = GetWindow(cover, GW_HWNDPREV);
                        if (above == hwnd) return;               // already in place: stable, no churn
                        if (above != IntPtr.Zero)
                        {
                            SetWindowPos(hwnd, above, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                            WLog("SLOTTED_ABOVE " + ClassOf(cover));
                        }
                        else
                        {
                            SetWindowPos(hwnd, HWND_TOP, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                            WLog("SLOTTED_TOP");
                        }
                        return;
                    }
                    // True episode (show-desktop: every app minimized): ride on top.
                    // Topmost flips go through the WPF property ONLY (round-4 lesson).
                    if (Environment.TickCount < promoteCooldownUntil) return;   // anti ping-pong
                    if (!shell.Topmost) { shell.Topmost = true; WLog("PROMOTED"); }
                    return;
                }

                // 2) uncovered: demote ONLY when the user came back to a real app
                //    (shellBottom removed: permanently true on Win11 = oscillation).
                if (coveredLogged) { WLog("UNCOVERED"); coveredLogged = false; }
                if (shell.Topmost && cameBack)
                {
                    shell.Topmost = false;
                    promoteCooldownUntil = Environment.TickCount + 1500;
                    WLog("TOPMOST_CLEARED cameBack=True");
                }
                // glue: rest directly above the TOPMOST desktop layer below us (walk
                // down) = visible on the desktop, below every app. Fallbacks: icon
                // worker, then the shell window.
                IntPtr anchor = IntPtr.Zero;
                IntPtr d = GetWindow(hwnd, GW_HWNDNEXT);
                int g2 = 0;
                while (d != IntPtr.Zero && g2++ < 250)
                {
                    clsSb.Clear();
                    GetClassName(d, clsSb, 64);
                    string c = clsSb.ToString();
                    if (c == "WorkerW" || c == "Progman") { anchor = d; break; }
                    d = GetWindow(d, GW_HWNDNEXT);
                }
                if (anchor == IntPtr.Zero) anchor = EnsureIconWorker();
                if (anchor == IntPtr.Zero) anchor = shellW;
                if (anchor != IntPtr.Zero)
                {
                    IntPtr aboveA = GetWindow(anchor, GW_HWNDPREV);
                    if (aboveA != IntPtr.Zero && aboveA != hwnd)
                        SetWindowPos(hwnd, aboveA, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
                }
            };
            repairTimer.Start();

            var st = Store.Read<Settings>("settings.json", new Settings());
            if (st.mode == "wallpaper")
                shell.Loaded += (s, e) => SetMode("wallpaper");
        }

        System.Windows.Threading.DispatcherTimer ctTimer;
        System.Windows.Threading.DispatcherTimer repairTimer;   // Win+D desktop-anchor heartbeat (wallpaper mode only)
        long lastAnchorTick;        // 200ms heartbeat throttle (Environment.TickCount)
        long promoteCooldownUntil;  // round 8: suppress promotion 1.5s after a demote (anti ping-pong)
        bool coveredLogged;         // transition flag for the flight recorder
        IntPtr iconWorkerHwnd;      // cached icon-hosting WorkerW = the desktop-level anchor target

        // flight recorder for the Win+D investigation: data/windlog.txt next to the exe.
        // Events only (transitions + fix attempts), never per-tick; rotates at 64KB.
        static void WLog(string msg)
        {
            try
            {
                string p = System.IO.Path.Combine(Shell.DataLogDir(), "windlog.txt");
                try
                {
                    if (System.IO.File.Exists(p) && new System.IO.FileInfo(p).Length > 65536)
                        System.IO.File.Delete(p);
                }
                catch { }
                System.IO.File.AppendAllText(p, DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + "\r\n");
            }
            catch { }
        }

        static readonly System.Text.StringBuilder clsSb2 = new System.Text.StringBuilder(64);
        static string ClassOf(IntPtr h)
        {
            clsSb2.Clear();
            GetClassName(h, clsSb2, 64);
            return clsSb2.ToString();
        }

        // The icon-hosting WorkerW (the fullscreen one that owns SHELLDLL_DefView):
        // gluing the wall directly above it = above SysListView32 (clicks reach the
        // wall) and below every app window = the desktop-level resting place.
        // Cached; re-found when the handle dies (shell restarts are rare but cheap to guard).
        IntPtr EnsureIconWorker()
        {
            if (iconWorkerHwnd != IntPtr.Zero && IsWindow(iconWorkerHwnd)) return iconWorkerHwnd;
            iconWorkerHwnd = IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr l)
            {
                if (ClassOf(h) == "WorkerW" && IsWindowVisible(h)
                    && FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                {
                    RECT r;
                    GetWindowRect(h, out r);
                    if (r.Right - r.Left > 2000) { iconWorkerHwnd = h; return false; }
                }
                return true;
            }, IntPtr.Zero);
            return iconWorkerHwnd;
        }

        int lastGoodX, lastGoodY;
        bool lastGoodSet;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);
        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr hWnd);
        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
        [DllImport("user32.dll")]
        static extern IntPtr GetWindow(IntPtr hWnd, int uCmd);
        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder buf, int max);
        const int SW_SHOWNOACTIVATE = 4;
        const int GW_HWNDPREV = 3;               // z-order: toward the TOP
        const int GW_HWNDNEXT = 2;               // z-order: toward the BOTTOM
        [DllImport("user32.dll")]
        static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")]
        static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        static extern bool IsWindowVisible(IntPtr hWnd);
        [DllImport("user32.dll")]
        static extern bool IsWindow(IntPtr hWnd);
        [DllImport("user32.dll")]
        static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
        [DllImport("user32.dll")]
        static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
        [DllImport("kernel32.dll")]
        static extern uint GetCurrentProcessId();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr hWndParent, IntPtr hWndChildAfter, string lpszClass, string lpszWindow);
        delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
        static readonly System.Text.StringBuilder clsSb = new System.Text.StringBuilder(64);
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_HOTKEY = 0x0312;
            if (msg == WM_HOTKEY && wParam.ToInt32() == 1)
            {
                RestoreNormal();   // 2026-12-16 user: Alt+N restores the normal window
                handled = true;
            }
            return IntPtr.Zero;
        }

        public string Mode { get { return mode; } }

        public void Toggle() { SetMode(mode == "wallpaper" ? "normal" : "wallpaper"); }

        public void SetMode(string m)
        {
            mode = m;
            var st = Store.Read<Settings>("settings.json", new Settings());
            st.mode = m;
            Store.Write("settings.json", st);

            bool wp = m == "wallpaper";
            // (shell.Opacity reset removed 2026-12-16: the window Opacity is never used
            // anymore — per-element fades live in Skin.UserOpacity / Shell.ApplyOpacity)
            shell.ShowInTaskbar = !wp;   // P10: 贴壁纸模式任务栏不留应用按钮，只留托盘图标
            if (wp)
            {
                shell.Topmost = false;
                WLog("MODE_SET wallpaper");
                // full-blend skin (pet.html/README "贴桌面完全融合"): no frame, no shadow,
                // no panel tint - controls float on the wallpaper with faint fills.
                // 2026-12-16 user: skin picked by the luminance UNDER THE WINDOW, not the
                // whole-wallpaper average — a light patch behind the memo must get the
                // light skin even on an overall dark wallpaper.
                Skin.Current = IsWindowRegionBright(shell) ? "wp-light" : "wp-dark";
                shell.Toast("已贴上壁纸：只显示待办（Alt+N 恢复普通窗口）");
            }
            else
            {
                // round 9: never carry an episode topmost into window mode — the user
                // switches out of wallpaper mode possibly mid-episode; a stuck Topmost
                // would float the normal window over every app.
                shell.Topmost = false;
                WLog("MODE_SET normal");
                Skin.Current = "normal";
                SetClickThrough(false);
                shell.Toast("已切回普通窗口");
            }
            shell.RebuildUi();       // rebuild the tree with the new skin
            shell.BtnMode.Content = Icons.Make(wp ? "gear" : "pin",
                wp ? (Skin.Current == "wp-light" ? Color.FromRgb(30, 27, 24) : Color.FromRgb(255, 255, 255))
                   : Theme.FgDim);
        }

        // Alt+N (2026-12-16 user): bring the window back to its NORMAL state — not just
        // summon it. In wallpaper mode that means leaving wallpaper mode entirely
        // (full chrome, taskbar button, all controls); in normal mode it surfaces a
        // tray-hidden window.
        void RestoreNormal()
        {
            if (mode == "wallpaper")
            {
                SetMode("normal");
                try { shell.Activate(); } catch { }
            }
            else
            {
                try
                {
                    if (!shell.IsVisible) { shell.Show(); shell.WindowState = WindowState.Normal; }
                    shell.Activate();
                }
                catch { }
            }
        }

        // dynamic click-through: poll the GLOBAL cursor (works even while transparent),
        // hit-test the window content, and open transparency only over non-interactive areas
        void UpdateClickThrough()
        {
            try
            {
                POINT p;
                if (!GetCursorPos(out p)) return;
                // physical screen px -> window-local DIP
                var pt = shell.PointFromScreen(new Point(p.X, p.Y));
                bool inside = pt.X >= 0 && pt.Y >= 0 && pt.X <= shell.ActualWidth && pt.Y <= shell.ActualHeight;
                bool interactive = false;
                if (inside)
                {
                    var hit = shell.InputHitTest(pt) as FrameworkElement;
                    var d = hit as DependencyObject;
                    while (d != null)
                    {
                        if (d is Control) { interactive = true; break; }
                        var fe = d as FrameworkElement;
                        if (fe != null && fe.Tag as string == "interactive") { interactive = true; break; }
                        d = LogicalTreeHelper.GetParent(d) as DependencyObject;
                    }
                }
                SetClickThrough(inside && !interactive);
            }
            catch { }
        }

        void SetClickThrough(bool on)
        {
            try
            {
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                if (on) ex |= WS_EX_TRANSPARENT | WS_EX_LAYERED;
                else ex &= ~(WS_EX_TRANSPARENT | WS_EX_LAYERED);
                SetWindowLong(hwnd, GWL_EXSTYLE, ex);
            }
            catch { }
        }

        // ---- wallpaper palette adaptation (port of kmeansMainColor + hsl blend) ----

        // 2026-12-16: skin decision by the wallpaper region BEHIND the memo window
        public static bool IsWindowRegionBright(Window w)
        {
            try
            {
                if (w == null || double.IsNaN(w.Left) || double.IsNaN(w.Top)) return IsWallpaperBright();
                double ww = w.ActualWidth > 0 ? w.ActualWidth : w.Width;
                double wh = w.ActualHeight > 0 ? w.ActualHeight : w.Height;
                return IsWallpaperBright(new Rect(w.Left, w.Top, ww, wh));
            }
            catch { return IsWallpaperBright(); }
        }

        // true when the GIVEN wallpaper region (window DIP rect, mapped onto the wallpaper
        // image proportionally to the virtual screen) reads as bright
        public static bool IsWallpaperBright(Rect regionDip)
        {
            try
            {
                var path = ReadWallpaperPath();
                if (path == null || !System.IO.File.Exists(path)) return false;
                double vw = SystemParameters.VirtualScreenWidth, vh = SystemParameters.VirtualScreenHeight;
                if (vw <= 0 || vh <= 0) return IsWallpaperBright();
                using (var fs = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read))
                {
                    var src = System.Windows.Media.Imaging.BitmapFrame.Create(fs);
                    double vx = SystemParameters.VirtualScreenLeft, vy = SystemParameters.VirtualScreenTop;
                    double u0 = Math.Max(0, Math.Min(1, (regionDip.X - vx) / vw));
                    double v0 = Math.Max(0, Math.Min(1, (regionDip.Y - vy) / vh));
                    double u1 = Math.Max(0, Math.Min(1, (regionDip.X + regionDip.Width - vx) / vw));
                    double v1 = Math.Max(0, Math.Min(1, (regionDip.Y + regionDip.Height - vy) / vh));
                    int px0 = (int)(u0 * src.PixelWidth), py0 = (int)(v0 * src.PixelHeight);
                    int pw = Math.Max(1, (int)((u1 - u0) * src.PixelWidth));
                    int ph = Math.Max(1, (int)((v1 - v0) * src.PixelHeight));
                    pw = Math.Min(pw, src.PixelWidth - px0);
                    ph = Math.Min(ph, src.PixelHeight - py0);
                    if (pw < 1 || ph < 1) return IsWallpaperBright();
                    var crop = new System.Windows.Media.Imaging.CroppedBitmap(src,
                        new Int32Rect(px0, py0, pw, ph));
                    var small = new System.Windows.Media.Imaging.TransformedBitmap(crop,
                        new System.Windows.Media.ScaleTransform(16.0 / pw, 10.0 / ph));
                    var pf = System.Windows.Media.PixelFormats.Bgr32;
                    var conv = new System.Windows.Media.Imaging.FormatConvertedBitmap(small, pf, null, 0);
                    int stride = 16 * 4;
                    var px = new byte[stride * 10];
                    conv.CopyPixels(px, stride, 0);
                    double lum = 0; int n = 0;
                    for (int i = 0; i < px.Length; i += 4)
                    {
                        lum += 0.299 * px[i + 2] + 0.587 * px[i + 1] + 0.114 * px[i];
                        n++;
                    }
                    return n > 0 && lum / n > 140;
                }
            }
            catch { return IsWallpaperBright(); }
        }

        // whole-image average (kept for the paw animation line color + fallback)
        public static bool IsWallpaperBright()
        {
            try
            {
                var path = ReadWallpaperPath();
                if (path == null || !System.IO.File.Exists(path)) return false;
                using (var fs = new System.IO.FileStream(path, System.IO.FileMode.Open, System.IO.FileAccess.Read))
                {
                    var src = System.Windows.Media.Imaging.BitmapFrame.Create(fs);
                    int W = 16, H = 10;
                    var bmp = new System.Windows.Media.Imaging.TransformedBitmap(src,
                        new System.Windows.Media.ScaleTransform(W / (double)src.PixelWidth, H / (double)src.PixelHeight));
                    var pf = System.Windows.Media.PixelFormats.Bgr32;
                    var conv = new System.Windows.Media.Imaging.FormatConvertedBitmap(bmp, pf, null, 0);
                    int stride = W * 4;
                    var px = new byte[stride * H];
                    conv.CopyPixels(px, stride, 0);
                    double lum = 0; int n = 0;
                    for (int i = 0; i < px.Length; i += 4)
                    {
                        lum += 0.299 * px[i + 2] + 0.587 * px[i + 1] + 0.114 * px[i];
                        n++;
                    }
                    return n > 0 && lum / n > 140;
                }
            }
            catch { return false; }
        }

        static string ReadWallpaperPath()
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                "Control Panel\\Desktop", false))
            {
                return k != null ? k.GetValue("WallPaper") as string : null;
            }
        }

        // (k-means wallpaper palette blend removed 2026-12-12 as dead code — superseded by
        // IsWallpaperBright; the Electron original lives in renderer.js kmeansMainColor if
        // P6 paw-palette work ever needs it back, see git history)
    }
}
