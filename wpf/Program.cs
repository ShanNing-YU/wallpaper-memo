// Wallpaper Memo (WPF edition) - entry point
// Functionally mirrors the Electron edition; single exe, no external deps.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;

namespace WallpaperMemo
{
    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            // --nl "<text>" / --nlfile "<utf8-path>": real-input hook — run the product's
            // NaturalTime.Parse and log title/remindAt (winexe has no stdout; --nlfile avoids
            // console codepage mangling of Chinese args when launched from WSL)
            if (args != null && args.Length > 1 && (args[0] == "--nl" || args[0] == "--nlfile"))
            {
                string text = args[0] == "--nl" ? args[1] : System.IO.File.ReadAllText(args[1]).Trim();
                var t = NaturalTime.Parse(text);
                string line = (t == null || t.remindAt == null)
                    ? "NO-TIME title=" + (t != null ? t.title : text)
                    : "PARSED title=" + t.title + " remindAt=" + t.remindAt.Value + " local=" + new DateTime(1970, 1, 1, 8, 0, 0).AddMilliseconds(t.remindAt.Value).ToString("yyyy-MM-dd HH:mm");
                System.IO.File.WriteAllText(
                    System.IO.Path.Combine(Shell.DataLogDir(), "nl-test.log"), line);
                return;
            }
            // --animrender: render the delivery-animation end state off-screen to a PNG
            // (no screen dependency - verification while a fullscreen app owns the display)
            if (args != null && args.Length > 0 && args[0] == "--animrender")
            {
                var app = new Application();
                app.Run(new AnimRenderWindow());
                return;
            }
            // --petrender: render the pet stage (hand+paper+bubble) end state off-screen
            if (args != null && args.Length > 0 && args[0] == "--petrender")
            {
                var app = new Application();
                app.Run(new PetRenderWindow());
                return;
            }
            // --uirender: render the main window visual tree off-screen (UI verification)
            // --uirender --rebuild: run shell.RebuildUi() first (P8: font-slider rebuild path)
            // --uirender --skin wp-dark|wp-light: force the wallpaper skin (real startup sets it
            //   in WallpaperMode.Apply; without this the harness always rendered "normal" skin)
            if (args != null && args.Length > 0 && args[0] == "--uirender")
            {
                UIRenderWindow.TriggerRebuild = Array.IndexOf(args, "--rebuild") >= 0;
                int si = Array.IndexOf(args, "--skin");
                if (si >= 0 && si + 1 < args.Length) Skin.Current = args[si + 1];
                int pi = Array.IndexOf(args, "--probe");
                if (pi >= 0 && pi + 1 < args.Length) UIRenderWindow.ProbePath = args[pi + 1];
                int oi = Array.IndexOf(args, "--opacity");
                if (oi >= 0 && oi + 1 < args.Length)
                {
                    double ov;
                    if (double.TryParse(args[oi + 1], out ov)) UIRenderWindow.ProbeOpacity = ov;
                }
                var app = new Application();
                app.Run(new UIRenderWindow());
                return;
            }
            // --iconrender <out.png> [count]: render the real tray badge icon to PNG (no UI)
            if (args != null && args.Length > 0 && args[0] == "--iconrender")
            {
                try
                {
                    int count2 = args.Length > 2 ? int.Parse(args[2]) : (args.Length > 1 ? int.Parse(args[1]) : 0);
                    using (var ic = TrayService.MakeBadgeIcon(count2))
                    using (var bmp2 = ic.ToBitmap())
                    {
                        bmp2.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                    Environment.Exit(0);
                }
                catch (Exception err2)
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(Shell.DataLogDir(), "iconrender-error.log"), err2.ToString());
                    Environment.Exit(1);
                }
            }
            // Single instance. A second launch has two distinct cases (2026-12-17):
            //  - "--import-restart" (settings > import): the old copy is shutting down
            //    ON PURPOSE, so wait for its mutex instead of bailing — the old code
            //    signalled-and-exited while the old copy was still alive, then the old
            //    copy died too: the app was simply gone until manually restarted.
            //  - plain double-click: signal the running copy to bring its window up.
            bool importRestart = args != null && args.Length > 0 && args[0] == "--import-restart";
            bool isNew;
            var created = new System.Threading.Mutex(true, "WallpaperMemo.SingleInstance", out isNew);
            if (!isNew && importRestart)
            {
                for (int i = 0; i < 30; i++)   // the old copy exits within ~a second; allow 6s
                {
                    try { if (created.WaitOne(200)) { isNew = true; break; } }
                    catch (System.Threading.AbandonedMutexException) { isNew = true; break; }
                }
            }
            if (!isNew)
            {
                try
                {
                    using (var show = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "WallpaperMemo.ShowMain"))
                        show.Set();
                }
                catch { }
                return;
            }
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                try
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(Shell.DataLogDir(), "crash.log"),
                        DateTime.Now + "\r\n" + e.ExceptionObject);
                }
                catch { }
            };
            var app2 = new Application();
            try
            {
                var win = new Shell();
                win.Show();
                // bring-to-front on second launch: a background thread waits on the named
                // event and pumps the show onto the UI thread. (Replaces the old
                // Native.ShowExisting TODO that did nothing — double-clicking the exe
                // while the app hid to tray used to produce zero response.)
                var showEvt = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "WallpaperMemo.ShowMain");
                var disp = win.Dispatcher;
                // lambda (not `delegate {}`): an parameter-less anonymous method is
                // ambiguous between ThreadStart and ParameterizedThreadStart (CS0121)
                var waiter = new System.Threading.Thread(() =>
                {
                    while (true)
                    {
                        showEvt.WaitOne();
                        try { disp.BeginInvoke(new Action(() => { win.Show(); win.WindowState = WindowState.Normal; win.Activate(); })); }
                        catch { }
                    }
                });
                waiter.IsBackground = true;
                waiter.Start();
                app2.Run();
            }
            catch (Exception ex)
            {
                try
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(Shell.DataLogDir(), "startup-error.log"),
                        DateTime.Now + "\r\n" + ex);
                }
                catch { }
                throw;
            }
            GC.KeepAlive(created);
        }
    }

    // off-screen render of the delivery-animation end state (Twemoji paw hovering above
    // the line-drawn unfolded paper with text) -> PNG; verification without a display
    public class AnimRenderWindow : Window
    {
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                var lineColor = Color.FromRgb(242, 239, 230);
                var lineBrush = new SolidColorBrush(lineColor);
                var canvas = new Canvas { Width = 200, Height = 240 };
                var paperPath = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse("M 14 34 L 186 28 L 190 206 Q 100 220 10 210 Z"),
                    Stroke = lineBrush, StrokeThickness = 5, StrokeLineJoin = PenLineJoin.Round,
                };
                canvas.Children.Add(paperPath);
                var folds = new List<Tuple<double, double, double, double>>();
                folds.Add(Tuple.Create(100.0, 31.0, 100.0, 213.0));
                folds.Add(Tuple.Create(55.0, 36.0, 52.0, 210.0));
                folds.Add(Tuple.Create(147.0, 33.0, 149.0, 212.0));
                foreach (var fl in folds)
                {
                    var ln = new System.Windows.Shapes.Line
                    {
                        X1 = fl.Item1, Y1 = fl.Item2, X2 = fl.Item3, Y2 = fl.Item4,
                        Stroke = lineBrush, StrokeThickness = 3, Opacity = 0.5,
                    };
                    canvas.Children.Add(ln);
                }
                var titleTb = new TextBlock
                {
                    Text = "视觉验收：猫爪送信",
                    Foreground = new SolidColorBrush(Color.FromRgb(242, 239, 230)),
                    FontSize = 13, FontWeight = FontWeights.Bold,
                    TextWrapping = TextWrapping.Wrap, Width = 148,
                };
                Canvas.SetLeft(titleTb, 24); Canvas.SetTop(titleTb, 52);
                var noteTb = new TextBlock
                {
                    Text = "带钥匙、锁门、关窗、取快递",
                    Foreground = new SolidColorBrush(Color.FromRgb(210, 205, 196)),
                    FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Width = 148,
                    Margin = new Thickness(0, 4, 0, 0),
                };
                Canvas.SetLeft(noteTb, 24); Canvas.SetTop(noteTb, 74);
                canvas.Children.Add(titleTb);
                canvas.Children.Add(noteTb);
                // paw at end state (translate Y=-52)
                var pawPath = new System.Windows.Shapes.Path
                {
                    Data = Geometry.Parse(DeliveryAnimation.PawPathData),
                    Fill = lineBrush, Stretch = Stretch.None,
                };
                var pawT = new TransformGroup();
                pawT.Children.Add(new ScaleTransform(1.55, 1.55));
                pawT.Children.Add(new TranslateTransform(78, 10 - 52));
                pawPath.RenderTransform = pawT;
                canvas.Children.Add(pawPath);

                ImageBrush wallBrush = null;
                try
                {
                    var wp = Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Control Panel\\Desktop") != null
                        ? (string)Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Control Panel\\Desktop").GetValue("WallPaper")
                        : null;
                    if (!string.IsNullOrEmpty(wp) && System.IO.File.Exists(wp))
                    {
                        var bi = new BitmapImage();
                        bi.BeginInit();
                        bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.UriSource = new Uri(wp);
                        bi.DecodePixelWidth = 440;
                        bi.EndInit();
                        wallBrush = new ImageBrush(bi) { Stretch = Stretch.UniformToFill };
                    }
                }
                catch { }
                var backdrop = new Border
                {
                    Background = wallBrush ?? (Brush)new SolidColorBrush(Color.FromRgb(38, 42, 52)),
                    Child = canvas,
                    Width = 440, Height = 400,
                };
                backdrop.Measure(new Size(440, 400));
                backdrop.Arrange(new Rect(0, 0, 440, 400));
                var rtb = new RenderTargetBitmap(880, 800, 192, 192, PixelFormats.Pbgra32);
                rtb.Render(backdrop);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using (var fs = System.IO.File.Create(
                    @"C:\Users\YUZQ\AppData\Local\Temp\wpf-anim-render.png"))
                    enc.Save(fs);
                Environment.Exit(0);
            }
            catch (Exception err)
            {
                try
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(Shell.DataLogDir(), "animrender-error.log"), err.ToString());
                }
                catch { }
                Close();
            }
        }
    }

    // off-screen render of the pet stage end state (wallpaper backdrop for context)
    public class PetRenderWindow : Window
    {
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                var sw = new StageWindow(null, new Rect(0, 0, 340, 260), "明天 15:00 交周报", "带钥匙、锁门、关窗");
                var card = StageWindow.PeekCard(sw);
                // end state: slid in, fully opaque
                var slide = (TranslateTransform)card.RenderTransform;
                slide.X = 0;
                card.Opacity = 1;
                // detach: card lives inside the window's root grid
                var rootGrid = sw.Content as Grid;
                if (rootGrid != null) { rootGrid.Children.Remove(card); sw.Content = null; }
                ImageBrush wallBrush = null;
                try
                {
                    var wp = (string)Microsoft.Win32.Registry.CurrentUser.OpenSubKey("Control Panel\\Desktop").GetValue("WallPaper");
                    if (!string.IsNullOrEmpty(wp) && System.IO.File.Exists(wp))
                    {
                        var bi = new BitmapImage();
                        bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad;
                        bi.UriSource = new Uri(wp); bi.DecodePixelWidth = 420; bi.EndInit();
                        wallBrush = new ImageBrush(bi) { Stretch = Stretch.UniformToFill };
                    }
                }
                catch { }
                var backdrop = new Border
                {
                    Background = wallBrush ?? (Brush)new SolidColorBrush(Color.FromRgb(38, 42, 52)),
                    Child = card,
                    Width = 340, Height = 260,
                };
                backdrop.Measure(new Size(340, 260));
                backdrop.Arrange(new Rect(0, 0, 340, 260));
                backdrop.UpdateLayout();
                var rtb = new RenderTargetBitmap(680, 520, 192, 192, PixelFormats.Pbgra32);
                rtb.Render(backdrop);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using (var fs = System.IO.File.Create(@"C:\Users\YUZQ\AppData\Local\Temp\pet-render.png"))
                    enc.Save(fs);
                Environment.Exit(0);
            }
            catch (Exception err)
            {
                try { System.IO.File.WriteAllText(
                    System.IO.Path.Combine(Shell.DataLogDir(), "petrender-error.log"), err.ToString()); } catch { }
                Environment.Exit(1);
            }
        }
    }

    public class UIRenderWindow : Window
    {
        public static bool TriggerRebuild;   // --rebuild: exercise RebuildUi before rendering (P8 check)
        public static string ProbePath;      // --probe <file>: dump element opacity/visibility state
        public static double ProbeOpacity;   // --opacity <v>: apply like the settings slider, then probe
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            try
            {
                var shell = new Shell();
                shell.Pane.Reload();
                if (TriggerRebuild) shell.RebuildUi();   // same path the font slider debounce takes
                if (ProbeOpacity > 0) { Skin.UserOpacity = ProbeOpacity; shell.ApplyOpacity(); }
                if (ProbePath != null)
                {
                    var sb2 = new System.Text.StringBuilder();
                    sb2.AppendLine("skin=" + Skin.Current);
                    sb2.AppendLine("userOpacity=" + Skin.UserOpacity.ToString("0.##"));
                    sb2.AppendLine("keyOpacity=" + Skin.KeyOpacity.ToString("0.##"));
                    sb2.AppendLine("search.vis=" + shell.SearchBox.Visibility + " op=" + shell.SearchBox.Opacity.ToString("0.##"));
                    sb2.AppendLine("input.vis=" + shell.TodoInput.Visibility + " op=" + shell.TodoInput.Opacity.ToString("0.##"));
                    sb2.AppendLine("pendingList.op=" + shell.TodoListPane.Opacity.ToString("0.##"));
                    sb2.AppendLine("doneHead.vis=" + shell.DoneHead.Visibility);
                    sb2.AppendLine("week.vis=" + shell.WeekBar.Visibility);
                    sb2.AppendLine("grip.vis=" + shell.GripGrid.Visibility);
                    sb2.AppendLine("titlebar.vis=" + (shell.TitleBarWrap != null ? shell.TitleBarWrap.Visibility.ToString() : "null"));
                    System.IO.File.WriteAllText(ProbePath, sb2.ToString());
                }
                var root = shell.Root;
                var shadow = root.Effect;
                root.Effect = null;   // software renderer chokes on the big blur
                root.Width = 380; root.Height = 560;
                root.Measure(new Size(380, 560));
                root.Arrange(new Rect(0, 0, 380, 560));
                root.UpdateLayout();
                // composite over a dark backdrop: the wallpaper skin panel is transparent BY
                // DESIGN (real run blends over the wallpaper) — a bare render saves white
                // text on a white synthetic canvas and reads as "unreadable"
                var rootParent = root.Parent as System.Windows.Controls.Grid;
                if (rootParent != null) rootParent.Children.Remove(root);   // detach before re-parenting
                var backdrop = new Border
                {
                    Background = new SolidColorBrush(Color.FromRgb(38, 42, 52)),
                    Width = 380, Height = 560,
                    Child = root,
                };
                backdrop.Measure(new Size(380, 560));
                backdrop.Arrange(new Rect(0, 0, 380, 560));
                backdrop.UpdateLayout();
                var rtb = new RenderTargetBitmap(380, 560, 96, 96, PixelFormats.Pbgra32);
                rtb.Render(backdrop);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(rtb));
                using (var fs = System.IO.File.Create(
                    @"C:\Users\YUZQ\AppData\Local\Temp\wpf-ui-render.png"))
                    enc.Save(fs);
                root.Effect = shadow;
                Environment.Exit(0);
            }
            catch (Exception err)
            {
                try
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(Shell.DataLogDir(), "uirender-error.log"), err.ToString());
                }
                catch { }
                Environment.Exit(1);   // Close() on a never-shown window leaves app.Run hanging
            }
        }
    }
}
