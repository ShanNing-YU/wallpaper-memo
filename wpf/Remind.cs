// Reminder system: natural-language time parsing, 15s scan with repeat rollover,
// quick time panel, and the cat-paw delivery animation (WPF port of renderer.js/main.js logic)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace WallpaperMemo
{
    // ---- natural-language time: "明天 15:00 交周报" -> title + remindAt (port of parseNaturalTime) ----
    public static class NaturalTime
    {
        // returns null when no time words found; otherwise sets Title (cleaned) and RemindAt
        public static Todo Parse(string raw)
        {
            var text = raw == null ? "" : raw;
            int day = -1; int hour = -1; int minute = 0;
            if (System.Text.RegularExpressions.Regex.IsMatch(text, "今天|今晚")) day = 0;
            else if (System.Text.RegularExpressions.Regex.IsMatch(text, "明天|明早")) day = 1;
            else if (System.Text.RegularExpressions.Regex.IsMatch(text, "后天")) day = 2;
            else
            {
                var map = new Dictionary<string, int> { { "日", 0 }, { "天", 0 }, { "一", 1 }, { "二", 2 }, { "三", 3 }, { "四", 4 }, { "五", 5 }, { "六", 6 } };
                int cur = (int)DateTime.Now.DayOfWeek;
                var mNext = System.Text.RegularExpressions.Regex.Match(text, "下(?:周|星期)([一二三四五六日天])");
                if (mNext.Success)
                {
                    day = ((map[mNext.Groups[1].Value] - cur + 7) % 7) + 7; // 下周X = next week's same weekday
                }
                else
                {
                    var mWd = System.Text.RegularExpressions.Regex.Match(text, "(?:周|星期)([一二三四五六日天])");
                    if (mWd.Success)
                    {
                        int delta = (map[mWd.Groups[1].Value] - cur + 7) % 7;
                        day = delta == 0 ? 7 : delta; // 今天是周X → 推到下周X
                    }
                }
            }
            var hm = System.Text.RegularExpressions.Regex.Match(text, @"(\d{1,2})[:：]\s*(\d{1,2})");
            if (hm.Success) { hour = int.Parse(hm.Groups[1].Value); minute = int.Parse(hm.Groups[2].Value); }
            else
            {
                var hd = System.Text.RegularExpressions.Regex.Match(text, @"(\d{1,2})点半");
                if (hd.Success) { hour = int.Parse(hd.Groups[1].Value); minute = 30; }
                else
                {
                    var h = System.Text.RegularExpressions.Regex.Match(text, @"(\d{1,2})点");
                    if (h.Success) hour = int.Parse(h.Groups[1].Value);
                }
            }
            if (hour >= 0 && hour < 12 && (text.Contains("下午") || text.Contains("晚上"))) hour += 12;
            if (day < 0 && hour < 0) return null;

            var d = DateTime.Now;
            if (day >= 0) d = d.AddDays(day);
            if (hour >= 0)
            {
                d = new DateTime(d.Year, d.Month, d.Day, hour, minute, 0);
                if (d <= DateTime.Now) d = d.AddDays(1); // 已过 → 顺延明天
            }
            else
            {
                d = new DateTime(d.Year, d.Month, d.Day, 9, 0, 0);
                if (d <= DateTime.Now) d = d.AddDays(1);
            }
            var cleaned = System.Text.RegularExpressions.Regex.Replace(text, "(今天|今晚|明天|明早|后天|下?(?:周|星期)[一二三四五六日天]|早上|上午|下午|晚上|凌晨)", "");
            cleaned = System.Text.RegularExpressions.Regex.Replace(cleaned, @"\d{1,2}[:：]\d{1,2}", "");
            cleaned = System.Text.RegularExpressions.Regex.Replace(cleaned, @"\d{1,2}点半", "");
            cleaned = System.Text.RegularExpressions.Regex.Replace(cleaned, @"\d{1,2}点", "");
            cleaned = System.Text.RegularExpressions.Regex.Replace(cleaned, "^[，,。\\s]+|[，,。\\s]+$", "").Trim();
            if (cleaned.Length == 0) cleaned = text.Trim();
            return new Todo
            {
                title = cleaned,
                remindAt = Epoch(d),
            };
        }

        public static long Epoch(DateTime local)
        {
            return (long)(local.ToUniversalTime() - new DateTime(1970, 1, 1)).TotalMilliseconds;
        }

        public static DateTime FromEpoch(long ms) { return new DateTime(1970, 1, 1).AddMilliseconds(ms).ToLocalTime(); }
    }

    // ---- 15s scanner + repeat rollover (port of main.js reminder scan) ----
    public class ReminderScanner
    {
        readonly Shell shell;
        readonly TodoPane pane;
        readonly DispatcherTimer timer;

        public ReminderScanner(Shell shell, TodoPane pane)
        {
            this.shell = shell;
            this.pane = pane;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            timer.Tick += (s, e) => Scan();
            timer.Start();
        }

        public void Scan()
        {
            try
            {
                var todos = Store.Read<List<Todo>>("todos.json", new List<Todo>());
                bool changed = false;
                long now = Store.Now();
                foreach (var t in todos)
                {
                    if (t.deletedAt != null) continue;
                    if (t.status == "pending" && t.remindAt != null && t.remindAt > 0
                        && t.remindAt <= now && (t.remindFiredAt == null || t.remindFiredAt == 0))
                    {
                        t.remindFiredAt = now;
                        changed = true;
                        Fire(t);
                        // repeat: roll forward to the next FUTURE cycle (avoid re-firing bursts
                        // when remindAt is long past), keep reminding
                        if (!string.IsNullOrEmpty(t.repeat))
                        {
                            long next = NextRepeat(t.remindAt.Value, t.repeat);
                            long nowMs = Store.Now();
                            while (next > 0 && next <= nowMs) next = NextRepeat(next, t.repeat);
                            if (next > 0) { t.remindAt = next; t.remindFiredAt = null; }
                        }
                    }
                }
                if (changed)
                {
                    Store.Write("todos.json", todos);
                    pane.Reload();
                }
            }
            catch (Exception err) { Console.Error.WriteLine("[scan] " + err.Message); }
        }

        void Fire(Todo t)
        {
            var note = (t.subitems != null && t.subitems.Length > 0) ? string.Join("、", t.subitems) : "到点啦，做完记得勾掉";
            try { DeliveryAnimation.Show(shell, t.title, note); }
            catch (Exception err)
            {
                try
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(Shell.DataLogDir(), "anim-error.log"),
                        DateTime.Now + "\r\n" + err);
                }
                catch { }
                shell.Toast("⏰ " + t.title, 5000); // fallback: still notify via toast
            }
        }

        // port of nextRepeatTime: keep hh:mm:ss, roll days
        static long NextRepeat(long fromMs, string repeat)
        {
            var d = NaturalTime.FromEpoch(fromMs);
            if (repeat == "daily") return NaturalTime.Epoch(d.AddDays(1));
            if (repeat == "weekly") return NaturalTime.Epoch(d.AddDays(7));
            if (repeat == "weekdays")
            {
                do { d = d.AddDays(1); } while (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday);
                return NaturalTime.Epoch(d);
            }
            return 0;
        }
    }

    // ---- quick time panel (click "+ 设提醒" / "提 x/x") ----
    public static class RemindEditor
    {
        static Shell shell;
        static TodoPane pane;

        public static void Init(Shell sh, TodoPane pn) { shell = sh; pane = pn; }

        public static void OpenFor(Todo t, TodoPane pn, TextBlock anchor)
        {
            var win = new Window
            {
                Title = "设置提醒：" + t.title,
                SizeToContent = SizeToContent.WidthAndHeight,
                MaxWidth = 340,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Background = Theme.Bg2Brush,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow,
            };
            var root = new StackPanel { Margin = new Thickness(14) };

            var quick = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) };
            long nowMs = Store.Now();
            var now = DateTime.Now;
            var tm9 = new DateTime(now.Year, now.Month, now.Day, 9, 0, 0).AddDays(1);
            var tm14 = new DateTime(now.Year, now.Month, now.Day, 14, 0, 0).AddDays(1);
            quick.Children.Add(QuickBtn("5分钟后", nowMs + 5 * 60000L, t, win));
            quick.Children.Add(QuickBtn("30分钟后", nowMs + 30 * 60000L, t, win));
            quick.Children.Add(QuickBtn("1小时后", nowMs + 60 * 60000L, t, win));
            quick.Children.Add(QuickBtn("明天 09:00", NaturalTime.Epoch(tm9), t, win));
            quick.Children.Add(QuickBtn("明天 14:00", NaturalTime.Epoch(tm14), t, win));
            root.Children.Add(quick);

            // repeat toggle
            var repBtn = new Button
            {
                Content = RepeatLabel(t.repeat),
                FontSize = 11,
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 0, 10),
                HorizontalAlignment = HorizontalAlignment.Left,
                Background = new SolidColorBrush(Color.FromArgb(30, 160, 200, 160)),
                Foreground = Theme.FgBrush,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            repBtn.Click += (s, e) =>
            {
                var order = new[] { "", "daily", "weekly", "weekdays" };
                int idx = 0;
                for (int i = 0; i < order.Length; i++) if (order[i] == (t.repeat ?? "")) idx = i;
                t.repeat = order[(idx + 1) % order.Length];
                if (t.repeat.Length == 0) t.repeat = null;
                repBtn.Content = RepeatLabel(t.repeat);
                pane.SaveAndRender();
            };
            root.Children.Add(repBtn);

            // custom datetime
            var customRow = new StackPanel { Orientation = Orientation.Horizontal };
            var input = new TextBox
            {
                Width = 170,
                FontSize = 12,
                Padding = new Thickness(6, 5, 6, 5),
                Text = (t.remindAt != null && t.remindAt > 0)
                    ? NaturalTime.FromEpoch(t.remindAt.Value).ToString("yyyy-MM-dd HH:mm")
                    : "2026-12-11 15:00",
            };
            var ok = new Button
            {
                Content = "自定义保存",
                FontSize = 11.5,
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(8, 0, 0, 0),
                Background = Theme.AccentBrush,
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            ok.Click += (s, e) =>
            {
                DateTime dt;
                if (!DateTime.TryParse(input.Text.Trim(), CultureInfo.CurrentCulture, DateTimeStyles.None, out dt))
                { input.Background = new SolidColorBrush(Color.FromRgb(90, 40, 40)); return; }
                SetRemind(t, NaturalTime.Epoch(dt));
                win.Close();
            };
            customRow.Children.Add(input);
            customRow.Children.Add(ok);
            root.Children.Add(customRow);

            var clearRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            if (t.remindAt != null && t.remindAt > 0)
            {
                var clear = new Button
                {
                    Content = "清除提醒",
                    FontSize = 11.5,
                    Padding = new Thickness(12, 5, 12, 5),
                    Background = Theme.CardBrush,
                    Foreground = Theme.FgBrush,
                    BorderThickness = new Thickness(0),
                    Cursor = System.Windows.Input.Cursors.Hand,
                };
                clear.Click += (s, e) => { SetRemind(t, 0); win.Close(); };
                clearRow.Children.Add(clear);
            }
            var skip = new Button
            {
                Content = "暂不设置",
                FontSize = 11.5,
                Padding = new Thickness(12, 5, 12, 5),
                Margin = new Thickness(8, 0, 0, 0),
                Background = Brushes.Transparent,
                Foreground = Theme.FgDimBrush,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            skip.Click += (s, e) => win.Close();
            clearRow.Children.Add(skip);
            root.Children.Add(clearRow);

            win.Content = root;
            win.Show();
        }

        static string RepeatLabel(string repeat)
        {
            if (repeat == "daily") return "🔁 每天（提醒后自动顺延）";
            if (repeat == "weekly") return "🔁 每周（提醒后自动顺延）";
            if (repeat == "weekdays") return "🔁 工作日（提醒后自动顺延）";
            return "🔁 不重复";
        }

        static Button QuickBtn(string label, long ms, Todo t, Window win)
        {
            var b = new Button
            {
                Content = label,
                FontSize = 11,
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 6, 6),
                Background = new SolidColorBrush(Color.FromArgb(30, 127, 184, 255)),
                Foreground = Theme.FgBrush,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            b.Click += (s, e) => { SetRemind(t, ms); win.Close(); };
            return b;
        }

        static void SetRemind(Todo t, long ms)
        {
            t.remindAt = ms > 0 ? (long?)ms : null;
            t.remindFiredAt = null;
            pane.SaveAndRender();
            if (ms > 0)
                shell.Toast("提醒已设：" + Fmt(ms));
            else
                shell.Toast("提醒已清除");
        }

        static string Fmt(long ms)
        {
            var d = NaturalTime.FromEpoch(ms);
            return d.Month + "/" + d.Day + " " + d.Hour.ToString("00") + ":" + d.Minute.ToString("00");
        }
    }

    // ---- cat-paw delivery animation: paw + folded paper rises, unfolds, shows the note ----
    public class DeliveryAnimation
    {
        public static void Show(Shell shell, string title, string note)
        {
            var w = shell;
            // a small overlay window near the top-center of the shell: paw presses a folded paper,
            // paper unfolds to reveal the todo; click anywhere to dismiss (does not steal main focus)
            var overlay = new Window
            {
                Width = 260, Height = 150,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowActivated = false,
                ShowInTaskbar = false,
                Topmost = true,
            };
            overlay.Left = w.Left + w.Width / 2 - 130;
            overlay.Top = w.Top + 30;

            var host = new Grid();
            // paper card
            var paper = new Border
            {
                CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(242, 252, 248, 240)),
                Padding = new Thickness(14, 26, 14, 12),
                VerticalAlignment = VerticalAlignment.Bottom,
                Opacity = 0,
                RenderTransform = new TranslateTransform(0, 60),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
            paper.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 22, ShadowDepth = 3, Opacity = 0.5 };
            var paperStack = new StackPanel();
            paperStack.Children.Add(new TextBlock
            {
                Text = "🐾 " + title,
                Foreground = new SolidColorBrush(Color.FromRgb(60, 55, 48)),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
            });
            paperStack.Children.Add(new TextBlock
            {
                Text = note,
                Foreground = new SolidColorBrush(Color.FromRgb(110, 104, 95)),
                FontSize = 11.5,
                Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap,
            });
            paperStack.Children.Add(new TextBlock
            {
                Text = "点击收起",
                Foreground = new SolidColorBrush(Color.FromRgb(160, 152, 140)),
                FontSize = 10,
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Right,
            });
            paper.Child = paperStack;
            host.Children.Add(paper);

            // paw (emoji paw pressing above the paper)
            var paw = new TextBlock
            {
                Text = "🐾",
                FontSize = 34,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, 0, 0),
                RenderTransform = new TranslateTransform(0, -50),
            };
            host.Children.Add(paw);
            overlay.Content = host;

            var close = (System.Action)(() =>
            {
                try { overlay.Close(); } catch { }
            });
            paper.MouseLeftButtonDown += (s, e) => close();

            overlay.Loaded += (s, e) =>
            {
                var rise = new TranslateTransform(0, 60);
                paper.RenderTransform = rise;
                var anim = new DoubleAnimation { From = 60, To = 0, Duration = TimeSpan.FromMilliseconds(450), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                rise.BeginAnimation(TranslateTransform.YProperty, anim);
                var fade = new DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(380) };
                paper.BeginAnimation(UIElement.OpacityProperty, fade);
                // paw bounces down then back up
                var pawT = (TranslateTransform)paw.RenderTransform;
                var pawDown = new DoubleAnimation { From = -50, To = 6, Duration = TimeSpan.FromMilliseconds(260), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
                pawDown.Completed += (s2, e2) =>
                {
                    var pawUp = new DoubleAnimation { From = 6, To = -50, Duration = TimeSpan.FromMilliseconds(420), EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut } };
                    pawT.BeginAnimation(TranslateTransform.YProperty, pawUp);
                };
                pawT.BeginAnimation(TranslateTransform.YProperty, pawDown);
                // auto close after 8s
                var t2 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
                t2.Tick += (s2, e2) => { t2.Stop(); close(); };
                t2.Start();
            };
            overlay.Show();
        }
    }
}
