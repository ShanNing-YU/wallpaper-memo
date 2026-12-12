// Reminder toast card (P12 redesign: 整齐/工整/简洁 — flat Win11-notification structure,
// no accent bar / badge circle / countdown bar). Frameless transparent topmost window in
// the remind region; a rounded dark card rises in with a small fade; click anywhere to
// dismiss, 45s auto-close.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Input;
using System.Windows.Threading;
using Drawing = System.Drawing;

namespace WallpaperMemo
{
    public class PetStage
    {
        static StageWindow current;   // singleton: clicking the bell repeatedly must not stack cards

        public static void Show(Shell shell, string title, string note)
        {
            // one card at a time: close the previous card instantly, then show the new one
            if (current != null)
            {
                try { current.ForceClose(); } catch { }
                current = null;
            }
            var region = RegionOrDefault(shell);
            var w = new StageWindow(shell, region, title, note);
            current = w;
            w.Closed += (s, e) => { if (current == w) current = null; };
            w.Show();
        }

        public static Rect RegionOrDefault(Shell shell)
        {
            var st = Store.Read<Settings>("settings.json", new Settings());
            if (st != null && st.remindRegion != null && st.remindRegion.Length == 4)
            {
                return new Rect(st.remindRegion[0], st.remindRegion[1],
                    Math.Max(300, st.remindRegion[2]), Math.Max(240, st.remindRegion[3]));
            }
            var wa = SystemParameters.WorkArea;
            // default: right under the memo window (user asked for it near the memo, not screen corner)
            try
            {
                double x = shell.Left + shell.ActualWidth - 340 - 16;
                double y = shell.Top + shell.ActualHeight + 24;
                if (x + 340 > wa.Right) x = wa.Right - 340 - 16;
                if (x < wa.Left) x = wa.Left + 16;
                if (y + 260 <= wa.Bottom) return new Rect(x, y, 340, 260);
            }
            catch { }
            // fallback: screen bottom-right corner
            return new Rect(wa.Right - 340 - 16, wa.Bottom - 260 - 16, 340, 260);
        }

        // average luminance of the actual screen pixels in the region (0..1)
        public static double SampleLuminance(Rect r)
        {
            try
            {
                using (var bmp = new Drawing.Bitmap((int)r.Width, (int)r.Height))
                using (var g = Drawing.Graphics.FromImage(bmp))
                {
                    g.CopyFromScreen((int)r.X, (int)r.Y, 0, 0, bmp.Size);
                    long lum = 0; int n = 0;
                    int step = Math.Max(1, bmp.Width * bmp.Height / 4000);
                    var data = bmp.LockBits(new Drawing.Rectangle(0, 0, bmp.Width, bmp.Height),
                        Drawing.Imaging.ImageLockMode.ReadOnly,
                        Drawing.Imaging.PixelFormat.Format32bppArgb);
                    unsafe
                    {
                        byte* basePtr = (byte*)data.Scan0;
                        for (int i = 0; i < bmp.Width * bmp.Height; i += step)
                        {
                            byte* p = basePtr + i * 4;   // BGRA
                            lum += (p[0] * 299 + p[1] * 587 + p[2] * 114) / 1000;
                            n++;
                        }
                    }
                    bmp.UnlockBits(data);
                    return n > 0 ? lum / (double)n / 255.0 : 0.3;
                }
            }
            catch { return 0.3; }
        }
    }

    public class StageWindow : Window
    {
        static TranslateTransform SlideOf(System.Windows.FrameworkElement el)
        {
            var tg = el.RenderTransform as TransformGroup;
            if (tg != null)
                foreach (Transform tr in tg.Children)
                {
                    var tt = tr as TranslateTransform;
                    if (tt != null) return tt;
                }
            return el.RenderTransform as TranslateTransform;
        }


        Border card;
        DispatcherTimer timeout;
        Shell shell;
        bool closing;

        public StageWindow(Shell shell, Rect region, string title, string note)
        {
            this.shell = shell;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = true;
            ShowInTaskbar = false;
            ShowActivated = false;
            Left = region.X; Top = region.Y;
            Width = region.Width; Height = region.Height;

            // ---- the card (P12: 整齐/工整/简洁 — flat Win11-notification structure, one
            // identity line + title + note, strict left alignment; the old badge circle /
            // accent bar / countdown bar decorations are gone) ----
            card = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(246, 30, 33, 40)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(16, 13, 16, 14),
                Width = Math.Min(340, region.Width - 20),
                // system-notification anchoring: bottom-right corner of the region,
                // 16px from screen edges (pet.js default region sits 80/60 in from the corner)
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Right,
                Effect = new DropShadowEffect
                {
                    BlurRadius = 22, ShadowDepth = 5, Direction = 270,
                    Opacity = 0.35, Color = Colors.Black,
                },
            };

            var col = new StackPanel();

            // identity line: small bell + dim label, one quiet row (Win11 app-name row parity)
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 7) };
            var bell = Icons.Make("bell", Color.FromRgb(150, 196, 255), 13);
            bell.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(bell);
            head.Children.Add(new TextBlock
            {
                Text = "提醒",
                Foreground = new SolidColorBrush(Color.FromArgb(150, 214, 222, 234)),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(7, 0, 0, 0),
            });
            col.Children.Add(head);

            // title
            col.Children.Add(new TextBlock
            {
                Text = title,
                Foreground = new SolidColorBrush(Color.FromRgb(242, 245, 250)),
                FontSize = 14.5,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
            });

            // note (subitems) — only when present, keeps the card tight
            if (!string.IsNullOrEmpty(note))
            {
                col.Children.Add(new TextBlock
                {
                    Text = note,
                    Foreground = new SolidColorBrush(Color.FromArgb(185, 198, 206, 218)),
                    FontSize = 12.5,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 5, 0, 0),
                });
            }
            card.Child = col;

            var root = new Grid();
            root.Children.Add(card);
            Content = root;

            // slide in from the right happens in Play()
            card.RenderTransform = new TranslateTransform(70, 0);

            MouseUp += (s, e) => Dismiss();
        }

        protected override void OnContentRendered(EventArgs e)
        {
            base.OnContentRendered(e);
            Play();
        }

        // off-screen render helper
        public static Border PeekCard(StageWindow w) { return w.card; }

        public void ForceClose()
        {
            try { closing = true; Close(); } catch { }
        }

        void Play()
        {
            // Win11-notification entrance: slight rise + fade + gentle scale-up
            // (large-distance slide reads as "stiff"; small motion reads as polished)
            // fresh transforms each time: safe for repeat fires (2nd Play never reuses old group)
            var slide = new TranslateTransform();
            var scale = new ScaleTransform(0.94, 0.94);
            var slideGroup = new TransformGroup();
            slideGroup.Children.Add(scale);
            slideGroup.Children.Add(slide);
            card.RenderTransform = slideGroup;
            var inY = new DoubleAnimation
            {
                From = 26, To = 0,
                Duration = TimeSpan.FromMilliseconds(320),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            slide.BeginAnimation(TranslateTransform.YProperty, inY);
            card.RenderTransformOrigin = new Point(0.5, 1.0);
            var sc = new DoubleAnimation
            {
                From = 0.94, To = 1,
                Duration = TimeSpan.FromMilliseconds(320),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, sc);
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, sc);
            var fade = new DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(220) };
            card.BeginAnimation(OpacityProperty, fade);

            // 45s auto-close (P12: the visual countdown bar was dropped with the redesign)
            timeout = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
            timeout.Tick += (s, e) => Dismiss();
            timeout.Start();
        }

        void Dismiss()
        {
            if (closing) return;
            closing = true;
            if (timeout != null) timeout.Stop();
            var slide = SlideOf(card);
            var outY = new DoubleAnimation
            {
                From = 0, To = 18,
                Duration = TimeSpan.FromMilliseconds(180),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
            };
            outY.Completed += (s, e) => { try { Close(); } catch { } };
            slide.BeginAnimation(TranslateTransform.YProperty, outY);
            var fade = new DoubleAnimation { From = 1, To = 0, Duration = TimeSpan.FromMilliseconds(160) };
            card.BeginAnimation(OpacityProperty, fade);
        }
    }

    // full-screen transparent drag rectangle (pet:pick-region / selector.html parity);
    // saved into settings.remindRegion, then a demo stage plays once
    public class RegionPicker : Window
    {
        System.Windows.Shapes.Rectangle sel;
        System.Windows.Point start;
        bool dragging;
        Shell shell;

        public static void Open(Shell shell)
        {
            var w = new RegionPicker(shell);
            w.Show();
        }

        RegionPicker(Shell shell)
        {
            this.shell = shell;
            var wa = SystemParameters.WorkArea;
            Left = wa.Left; Top = wa.Top; Width = wa.Width; Height = wa.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));   // nearly invisible, catches mouse
            Topmost = true;
            ShowInTaskbar = false;
            Cursor = Cursors.Cross;

            var tip = new TextBlock
            {
                Text = "拖一个框：提醒演出将出现在这个区域（Esc 取消）",
                Foreground = new SolidColorBrush(Color.FromRgb(238, 242, 248)),
                FontSize = 14,
                Background = new SolidColorBrush(Color.FromArgb(190, 28, 32, 42)),
                Padding = new Thickness(14, 8, 14, 9),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 24, 0, 0),
            };
            sel = new System.Windows.Shapes.Rectangle
            {
                Stroke = new SolidColorBrush(Color.FromRgb(127, 184, 255)),
                StrokeThickness = 2,
                StrokeDashArray = new DoubleCollection { 4, 3 },
                Fill = Brushes.Transparent,
                Visibility = Visibility.Hidden,
            };
            var canvas = new Grid();
            canvas.Children.Add(sel);
            canvas.Children.Add(tip);
            Content = canvas;

            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { Close(); } };
            MouseLeftButtonDown += (s, e) =>
            {
                dragging = true;
                start = e.GetPosition(this);
                Canvas.SetLeft(sel, start.X); Canvas.SetTop(sel, start.Y);
                sel.Width = 0; sel.Height = 0;
                sel.Visibility = Visibility.Visible;
                CaptureMouse();
            };
            MouseMove += (s, e) =>
            {
                if (!dragging) return;
                var p = e.GetPosition(this);
                sel.Width = Math.Abs(p.X - start.X);
                sel.Height = Math.Abs(p.Y - start.Y);
                Canvas.SetLeft(sel, Math.Min(p.X, start.X));
                Canvas.SetTop(sel, Math.Min(p.Y, start.Y));
            };
            MouseLeftButtonUp += (s, e) =>
            {
                if (!dragging) return;
                dragging = false;
                ReleaseMouseCapture();
                double x = Canvas.GetLeft(sel), y = Canvas.GetTop(sel);
                double wpx = sel.Width, hpx = sel.Height;
                Close();
                if (wpx >= 120 && hpx >= 120)
                {
                    var st = Store.Read<Settings>("settings.json", new Settings());
                    st.remindRegion = new int[] { (int)x, (int)y, (int)wpx, (int)hpx };
                    Store.Write("settings.json", st);
                    shell.Toast("提醒位置已保存，试演一次：");
                    PetStage.Show(shell, "提醒位置试演", "以后提醒会出现在这个框里");
                }
                else
                {
                    shell.Toast("框太小了（至少 120×120），未保存");
                }
            };
        }
    }
}
