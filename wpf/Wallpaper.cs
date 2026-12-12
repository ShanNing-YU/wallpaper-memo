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
            ctTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            ctTimer.Tick += (s, e) => { if (mode == "wallpaper") UpdateClickThrough(); };
            ctTimer.Start();

            var st = Store.Read<Settings>("settings.json", new Settings());
            if (st.mode == "wallpaper")
                shell.Loaded += (s, e) => SetMode("wallpaper");
        }

        System.Windows.Threading.DispatcherTimer ctTimer;

        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out POINT p);
        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X, Y; }

        IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_HOTKEY = 0x0312;
            if (msg == WM_HOTKEY && wParam.ToInt32() == 1)
            {
                ToggleMini();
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
            shell.Opacity = 1;
            shell.ShowInTaskbar = !wp;   // P10: 贴壁纸模式任务栏不留应用按钮，只留托盘图标
            if (wp)
            {
                shell.Topmost = false;
                // full-blend skin (pet.html/README "贴桌面完全融合"): no frame, no shadow,
                // no panel tint - controls float on the wallpaper with faint fills
                Skin.Current = WallpaperMode.IsWallpaperBright() ? "wp-light" : "wp-dark";
                shell.Toast("已贴上壁纸：完全融入（Alt+N 切换极简）");
            }
            else
            {
                Skin.Current = "normal";
                SetClickThrough(false);
                shell.Toast("已切回普通窗口");
            }
            shell.RebuildUi();       // rebuild the tree with the new skin
            shell.BtnMode.Content = Icons.Make(wp ? "gear" : "pin",
                wp ? (Skin.Current == "wp-light" ? Color.FromRgb(30, 27, 24) : Color.FromRgb(255, 255, 255))
                   : Theme.FgDim);
        }

        // Alt+N: toggle mini mode (hide search/week/trash, keep input + list)
        void ToggleMini()
        {
            if (mode != "wallpaper") { shell.Toast("快捷键在贴壁纸模式下生效"); return; }
            shell.ToggleMini();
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
        // true when the current desktop wallpaper reads as bright (drives paw line color:
        // light wallpaper -> dark warm lines, dark wallpaper -> warm white lines)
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

        public void ApplyWallpaperTheme()
        {
            try
            {
                var path = GetWallpaperPath();
                if (path == null || !System.IO.File.Exists(path)) return;
                var img = new BitmapImage();
                img.BeginInit();
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.UriSource = new Uri(path);
                img.DecodePixelWidth = 32;
                img.EndInit();

                int w = img.PixelWidth, h = img.PixelHeight;
                var pixels = new byte[w * h * 4];
                img.CopyPixels(pixels, w * 4, 0);
                var px = new List<int[]>();
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    if (pixels[i + 3] < 125) continue;
                    px.Add(new int[] { pixels[i + 2], pixels[i + 1], pixels[i] }); // BGR -> RGB
                }
                if (px.Count == 0) return;
                var main = Kmeans(px, 5, 8);
                var hsl = RgbToHsl(main[0], main[1], main[2]);

                double l = hsl[2];
                double newL = l < 0.5 ? Math.Min(0.22, l + 0.12) : 0.16;
                double newS = Math.Max(0.12, Math.Min(0.45, hsl[1] * 0.75));
                bool isWpMode = mode == "wallpaper";
                // wallpaper mode: CSS --bg rgba(30,34,44,.92)-style tint over the wallpaper
                // (tint 92% opaque, controls 100%); normal mode: darker blended panel
                double alpha = isWpMode ? 0.90 : 0.52 + (1 - newL) * 0.18;
                var rgb = Hsl2Rgb(hsl[0], newS, newL);

                // (no longer paints the panel: full-blend skin has no tint layer; k-means
                //  result kept for future palette needs - see Skin.cs / pet.html parity)
                var ignored1 = alpha; var ignored2 = rgb;
            }
            catch (Exception err) { Console.Error.WriteLine("[wallpaper-theme] " + err.Message); }
        }

        static string GetWallpaperPath()
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Control Panel\\Desktop"))
                {
                    var v = key == null ? null : key.GetValue("WallPaper") as string;
                    if (!string.IsNullOrEmpty(v) && System.IO.File.Exists(v)) return v;
                }
                var transcoded = System.IO.Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Microsoft", "Windows", "Themes", "TranscodedWallpaper");
                return System.IO.File.Exists(transcoded) ? transcoded : null;
            }
            catch { return null; }
        }

        // k-means on a small pixel list (port of kmeansMainColor)
        static int[] Kmeans(List<int[]> px, int k, int iters)
        {
            var centers = new List<int[]>();
            for (int i = 0; i < k; i++)
            {
                var p = px[(int)((i + 0.5) * px.Count / k)];
                centers.Add(new[] { p[0], p[1], p[2] });
            }
            var assign = new int[px.Count];
            for (int it = 0; it < iters; it++)
            {
                for (int i = 0; i < px.Count; i++)
                {
                    int best = 0; double bd = double.MaxValue;
                    for (int c = 0; c < k; c++)
                    {
                        double d0 = px[i][0] - centers[c][0], d1 = px[i][1] - centers[c][1], d2 = px[i][2] - centers[c][2];
                        double d = d0 * d0 + d1 * d1 + d2 * d2;
                        if (d < bd) { bd = d; best = c; }
                    }
                    assign[i] = best;
                }
                var sums = new double[k][];
                for (int c = 0; c < k; c++) sums[c] = new double[4];
                for (int i = 0; i < px.Count; i++)
                {
                    int a = assign[i];
                    sums[a][0] += px[i][0]; sums[a][1] += px[i][1]; sums[a][2] += px[i][2]; sums[a][3]++;
                }
                for (int c = 0; c < k; c++)
                    if (sums[c][3] > 0)
                        for (int j = 0; j < 3; j++) centers[c][j] = (int)(sums[c][j] / sums[c][3]);
            }
            var counts = new int[k];
            foreach (var a in assign) counts[a]++;
            int bestC = 0;
            for (int c = 1; c < k; c++) if (counts[c] > counts[bestC]) bestC = c;
            return centers[bestC];
        }

        static double[] RgbToHsl(int r0, int g0, int b0)
        {
            double r = r0 / 255.0, g = g0 / 255.0, b = b0 / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            double l = (max + min) / 2, h = 0, s = 0;
            if (max != min)
            {
                double dd = max - min;
                s = l > 0.5 ? dd / (2 - max - min) : dd / (max + min);
                if (max == r) h = (g - b) / dd + (g < b ? 6 : 0);
                else if (max == g) h = (b - r) / dd + 2;
                else h = (r - g) / dd + 4;
                h /= 6;
            }
            return new[] { h * 360, s, l };
        }

        static int[] Hsl2Rgb(double hh, double ss, double ll)
        {
            double c = (1 - Math.Abs(2 * ll - 1)) * ss;
            double x = c * (1 - Math.Abs((hh / 60) % 2 - 1));
            double m = ll - c / 2;
            double[] rgb;
            if (hh < 60) rgb = new[] { c, x, 0.0 };
            else if (hh < 120) rgb = new[] { x, c, 0.0 };
            else if (hh < 180) rgb = new[] { 0.0, c, x };
            else if (hh < 240) rgb = new[] { 0.0, x, c };
            else if (hh < 300) rgb = new[] { x, 0.0, c };
            else rgb = new[] { c, 0.0, x };
            return new[] { (int)Math.Round((rgb[0] + m) * 255), (int)Math.Round((rgb[1] + m) * 255), (int)Math.Round((rgb[2] + m) * 255) };
        }
    }
}
