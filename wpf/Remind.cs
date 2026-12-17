// Reminder system: natural-language time parsing, 15s scan with repeat rollover,
// quick time panel, and the cat-paw delivery animation (WPF port of renderer.js/main.js logic)
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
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
            // explicit date, three forms:
            //   Chinese:  12月25日 / 12月25日 15:00
            //   ISO:      2026-12-25 / 2026/12/25
            //   bare:     12/25 (month/day, current year)
            var md = System.Text.RegularExpressions.Regex.Match(text, @"(?:(\d{4})[-/年])?(\d{1,2})月(\d{1,2})[日号]");
            var mdIso = System.Text.RegularExpressions.Regex.Match(text, @"(\d{4})[-/](\d{1,2})[-/](\d{1,2})");
            var mdBare = System.Text.RegularExpressions.Regex.Match(text, @"(?:^|\s)(\d{1,2})/(\d{1,2})(?:\s|$)");
            int? month = null, dom = null, year = null;
            if (mdBare.Success)          // bare 12/25: month/day, current year
            {
                month = int.Parse(mdBare.Groups[1].Value);
                dom = int.Parse(mdBare.Groups[2].Value);
            }
            else if (mdIso.Success)      // 2026-12-25 / 2026/12/25
            {
                year = int.Parse(mdIso.Groups[1].Value);
                month = int.Parse(mdIso.Groups[2].Value);
                dom = int.Parse(mdIso.Groups[3].Value);
            }
            else if (md.Success)         // Chinese form 12月25日 / 2026年12月25日
            {
                if (md.Groups[1].Success) year = int.Parse(md.Groups[1].Value);
                month = int.Parse(md.Groups[2].Value);
                dom = int.Parse(md.Groups[3].Value);
            }
            if (month != null && (month < 1 || month > 12 || dom < 1 || dom > 31))
            {
                month = null; dom = null; year = null;   // not a date (e.g. "3/5 人") -> ignore
            }
            if (month != null) day = 0;  // exact date wins over weekday inference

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
            if (month != null && dom != null)
            {
                int y = year != null ? year.Value : d.Year;
                try { d = new DateTime(y, month.Value, dom.Value, 9, 0, 0); }
                catch { return null; }
                if (d <= DateTime.Now) d = d.AddYears(1);   // past date -> next year
            }
            else if (day >= 0) d = d.AddDays(day);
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
                            long next = NextRepeat(t.remindAt.Value, t.repeat, t.repeatEveryMin);
                            long nowMs = Store.Now();
                            // 2026-12-17: guard the rollover (the editor loop has one too) —
                            // a stale remindAt + "every" at 1-minute steps would otherwise
                            // spin hundreds of thousands of iterations on the UI thread.
                            int guard = 0;
                            while (next > 0 && next <= nowMs && guard++ < 100000) next = NextRepeat(next, t.repeat, t.repeatEveryMin);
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
            // pet.js handDelivery parity: stage window in the remind region
            try { PetStage.Show(shell, t.title, note); }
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

        // port of nextRepeatTime: keep hh:mm:ss, roll days (public: RemindEditor anchors a
        // future time the moment a repeat mode is picked, so the scanner actually fires)
        public static long NextRepeat(long fromMs, string repeat, long everyMin)
        {
            var d = NaturalTime.FromEpoch(fromMs);
            if (repeat == "every" && everyMin > 0) return NaturalTime.Epoch(d.AddMinutes(everyMin));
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
        static long RepeatEveryMin = 30;

        public static void Init(Shell sh, TodoPane pn) { shell = sh; pane = pn; }

        static Window openWin;   // singleton: clicking "+ 设提醒" repeatedly must not stack dialogs

        public static void OpenFor(Todo t, TodoPane pn, TextBlock anchor)
        {
            if (openWin != null)
            {
                try { openWin.Close(); } catch { }
                openWin = null;
            }
            // 2026-12-17: RepeatEveryMin is static and survived from the previous editor
            // open — the repeat button label showed the OTHER todo's interval until the
            // user touched something. Seed it from this todo.
            RepeatEveryMin = t.repeatEveryMin > 0 ? t.repeatEveryMin : 30;
            var win = new Window
            {
                Title = "设置提醒：" + t.title,
                SizeToContent = SizeToContent.WidthAndHeight,
                MaxWidth = 340,
                // pop up next to the anchor link (inside the memo area), not screen-center
                WindowStartupLocation = WindowStartupLocation.Manual,
                Background = Theme.Bg2Brush,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow,
            };
                        openWin = win;
            win.Closed += (s2, e2) => { if (openWin == win) openWin = null; };
            win.Loaded += (s2, e2) =>
            {
                try
                {
                    var p = anchor.PointToScreen(new Point(0, 0));   // physical px
                    var src = System.Windows.PresentationSource.FromVisual(win);
                    double dpi = src != null ? src.CompositionTarget.TransformToDevice.M11 : 1.0;
                    double ax = p.X / dpi, ay = p.Y / dpi;           // DIP
                    var wa = SystemParameters.WorkArea;
                    double left = ax - win.ActualWidth - 6;          // left of the anchor
                    if (left < wa.Left) left = ax + 6;               // flip right if clipped
                    double top = ay - 8;
                    if (top + win.ActualHeight > wa.Bottom) top = wa.Bottom - win.ActualHeight;
                    if (top < wa.Top) top = wa.Top;
                    win.Left = left; win.Top = top;
                }
                catch { }
            };
var root = new StackPanel { Margin = new Thickness(14) };

            TextBox input = null;   // custom datetime field, created below (repeat handler updates it)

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
                // menu instead of blind cycling: all five options visible at once
                var menu = new ContextMenu();
                var items = new[] {
                    new[] { "不重复", "" },
                    new[] { "🔁 每天", "daily" },
                    new[] { "🔁 每周", "weekly" },
                    new[] { "🔁 工作日", "weekdays" },
                    new[] { "🔁 每隔一段时间…", "every" },
                };
                foreach (var it in items)
                {
                    var mi = new MenuItem { Header = it[0], IsChecked = (t.repeat ?? "") == it[1] };
                    var pick = it[1];
                    mi.Click += (s2, e2) =>
                    {
                        t.repeat = pick.Length == 0 ? null : pick;
                        if (t.repeat == "every" && t.repeatEveryMin <= 0) t.repeatEveryMin = 30;
                        RepeatEveryMin = t.repeatEveryMin;
                        // 2026-12-16 user bug: picking a repeat without a TIME left remindAt
                        // null -> the scanner never fired and the chip stayed "+ 设提醒".
                        // A repeat needs a future anchor: default to tomorrow 09:00, roll an
                        // already-past anchor forward to the next cycle.
                        if (t.repeat != null && (t.remindAt == null || t.remindAt <= 0))
                        {
                            var d0 = DateTime.Now.Date.AddDays(1).AddHours(9);
                            t.remindAt = NaturalTime.Epoch(d0);
                            shell.Toast("每天提醒已设：" + d0.Month + "/" + d0.Day + " " + d0.ToString("HH:mm") + " 起（下方可改时间）", 4000);
                        }
                        else if (t.repeat != null && t.remindAt <= Store.Now())
                        {
                            long next = t.remindAt.Value, nwm = Store.Now(); int guard = 0;
                            while (next <= nwm && guard++ < 100000)
                                next = ReminderScanner.NextRepeat(next, t.repeat, t.repeatEveryMin > 0 ? t.repeatEveryMin : 30);
                            if (next > 0) t.remindAt = next;
                        }
                        repBtn.Content = RepeatLabel(t.repeat);
                        if (input != null && t.remindAt != null && t.remindAt > 0)
                            input.Text = NaturalTime.FromEpoch(t.remindAt.Value).ToString("yyyy-MM-dd HH:mm");
                        pane.SaveAndRender();
                    };
                    menu.Items.Add(mi);
                }
                menu.PlacementTarget = repBtn;
                menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                menu.IsOpen = true;
            };
            root.Children.Add(repBtn);

            // custom interval row, visible only when repeat == "every"
            if (t.repeat == "every")
            {
                var everyRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
                var lb1 = new TextBlock { Text = "每隔 ", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Foreground = Theme.FgBrush };
                var numBox = new TextBox
                {
                    Width = 56, FontSize = 12,
                    Text = t.repeatEveryMin > 0 ? t.repeatEveryMin.ToString() : "30",
                    VerticalContentAlignment = VerticalAlignment.Center,
                };
                var lb2 = new TextBlock { Text = " 分钟再次提醒", FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Foreground = Theme.FgBrush };
                numBox.LostFocus += (s2, e2) =>
                {
                    long v = 0;
                    long.TryParse((numBox.Text ?? "").Trim(), out v);
                    if (v < 1) v = 1;
                    if (v > 525600) v = 525600; // clamp: 1 year
                    t.repeatEveryMin = v;
                    RepeatEveryMin = v;
                    repBtn.Content = RepeatLabel(t.repeat);
                    pane.SaveAndRender();
                };
                everyRow.Children.Add(lb1);
                everyRow.Children.Add(numBox);
                everyRow.Children.Add(lb2);
                root.Children.Add(everyRow);
            }

            // custom datetime
            var customRow = new StackPanel { Orientation = Orientation.Horizontal };
            input = new TextBox
            {
                Width = 170,
                FontSize = 12,
                Padding = new Thickness(6, 5, 6, 5),
                Text = (t.remindAt != null && t.remindAt > 0)
                    ? NaturalTime.FromEpoch(t.remindAt.Value).ToString("yyyy-MM-dd HH:mm")
                    : DateTime.Now.Date.AddDays(1).AddHours(9).ToString("yyyy-MM-dd HH:mm"),   // was a hardcoded stale date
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
if (repeat == "every")
{
    long m = RepeatEveryMin;
    return m >= 60 ? "🔁 每 " + (m / 60) + " 小时（提醒后自动顺延）"
                   : "🔁 每 " + m + " 分钟（提醒后自动顺延）";
}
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

    // ---- cat-paw delivery animation: port of pet.html - Twemoji paw print (Apache 2.0)
    // pressed onto a line-drawn unfolded paper; text fades in on the paper ----
    public class DeliveryAnimation
    {
        // Twemoji U+1F43E paw print path (Apache 2.0), 200x240 viewBox with translate(78,10) scale(1.55)
        public const string PawPathData =
            "M16.706 16.113c0 4.483-2.554 2.038-5.706 2.038-3.151 0-5.706 2.446-5.706-2.038C5.294 13.187" +
            "7.849 10 11 10c3.151 0 5.706 3.187 5.706 6.113zM5.074 8.037c0.393 1.335.007 2.625-0.862" +
            "2.881-0.87.256-1.893-0.619-2.286-1.955-0.393-1.335-0.008-2.625.862-2.881.87-0.256 1.893.619" +
            "2.286 1.955zm15 0.944c-0.407 1.332-1.442 2.196-2.312" +
            "1.93-0.87-0.266-1.244-1.561-0.837-2.893.407-1.332 1.442-2.196 2.312-1.93.869.266 1.244 1.561.837" +
            "2.893zM9.964 4.122c0.366 1.898-0.217 3.606-1.302" +
            "3.815-1.084.208-2.26-1.161-2.625-3.059-0.367-1.898.216-3.606 1.301-3.815C8.423.854 9.599 2.224" +
            "9.964 4.122zm5.996.778c-0.387 1.894-1.578 3.25-2.66" +
            "3.029-1.082-0.221-1.646-1.936-1.259-3.83.387-1.894 1.578-3.25 2.66-3.029 1.082.222 1.645 1.936" +
            "1.259 3.83zm14.746 27.213c0 4.483-2.555 2.038-5.706 2.038s-5.706 2.445-5.706-2.038C19.294 29.188" +
            "21.849 26 25 26s5.706 3.188 5.706 6.113zm-11.632-8.077c0.394 1.336.007 2.626-0.862" +
            "2.882-0.87.256-1.893-0.619-2.286-1.954-0.393-1.336-0.007-2.626.862-2.882.87-0.256 1.893.619" +
            "2.286 1.954zm15 0.945c-0.407 1.332-1.442 2.196-2.312" +
            "1.93-0.869-0.266-1.244-1.561-0.837-2.892.407-1.332 1.442-2.196 2.312-1.93.869.265 1.244 1.56.837" +
            "2.892zm-10.11-4.859c0.365 1.897-0.218 3.606-1.302" +
            "3.814-1.085.209-2.261-1.16-2.626-3.059-0.365-1.898.218-3.606 1.302-3.815 1.085-0.208 2.261 1.162" +
            "2.626 3.06zm5.996.778c-0.388 1.893-1.578 3.25-2.66" +
            "3.029-1.082-0.222-1.647-1.937-1.26-3.83.388-1.894 1.578-3.25 2.66-3.029 1.082.222 1.647 1.937" +
            "1.26 3.83z";

        public static void Show(Shell shell, string title, string note)
        {
            var w = shell;
            var overlay = new Window
            {
                Width = 250, Height = 280,
                WindowStyle = WindowStyle.None,
                AllowsTransparency = true,
                Background = Brushes.Transparent,
                ShowActivated = false,
                ShowInTaskbar = false,
                Topmost = true,
            };
            if (w.Left < -5000)   // animtest: main window parked off-screen -> center on primary work area
            {
                overlay.Left = SystemParameters.WorkArea.Width / 2 - 125;
                overlay.Top = SystemParameters.WorkArea.Height / 2 - 150;
            }
            else
            {
                overlay.Left = w.Left + w.Width / 2 - 125;
                overlay.Top = w.Top + 10;
            }

            bool darkLine = !WallpaperMode.IsWallpaperBright();
            var lineColor = darkLine ? Color.FromRgb(242, 239, 230) : Color.FromRgb(53, 49, 43);
            var lineBrush = new SolidColorBrush(lineColor);

            var canvas = new Canvas { Width = 200, Height = 240, HorizontalAlignment = HorizontalAlignment.Center, Opacity = 0.96 };
            canvas.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.3 };

            // paper group (line-drawn unfolded sheet + fold lines), starts lower and transparent
            var paperG = new Canvas { Width = 200, Height = 240 };
            var paperPath = new System.Windows.Shapes.Path
            {
                Data = System.Windows.Media.Geometry.Parse("M 14 34 L 186 28 L 190 206 Q 100 220 10 210 Z"),
                Stroke = lineBrush, StrokeThickness = 5,
                StrokeLineJoin = PenLineJoin.Round,
            };
            paperG.Children.Add(paperPath);
            foreach (var fl in new[] { new Tuple<double, double, double, double>(100, 31, 100, 213),
                                       new Tuple<double, double, double, double>(55, 36, 52, 210),
                                       new Tuple<double, double, double, double>(147, 33, 149, 212) })
            {
                var ln = new System.Windows.Shapes.Line
                {
                    X1 = fl.Item1, Y1 = fl.Item2, X2 = fl.Item3, Y2 = fl.Item4,
                    Stroke = lineBrush, StrokeThickness = 3, Opacity = 0.3,
                };
                paperG.Children.Add(ln);
            }
            // on-paper text (pet.html #paperText: left 24 top 46 width 152);
            // paper is line-drawn (transparent), so text color must adapt to wallpaper too
            var titleColor = darkLine
                ? Color.FromRgb(242, 239, 230)   // dark wallpaper -> warm white text
                : Color.FromRgb(74, 68, 54);     // light wallpaper -> warm brown (CSS #4A4436)
            var noteColor = darkLine
                ? Color.FromRgb(210, 205, 196)
                : Color.FromRgb(107, 100, 85);   // CSS #6B6455
            var titleTb = new TextBlock
            {
                Text = title,
                Foreground = new SolidColorBrush(titleColor),
                FontSize = 13, FontWeight = FontWeights.Bold,
                TextWrapping = TextWrapping.Wrap, Width = 148,
                Opacity = 0,
            };
            Canvas.SetLeft(titleTb, 24); Canvas.SetTop(titleTb, 52);
            var noteTb = new TextBlock
            {
                Text = note,
                Foreground = new SolidColorBrush(noteColor),
                FontSize = 10.5, TextWrapping = TextWrapping.Wrap, Width = 148,
                Margin = new Thickness(0, 4, 0, 0),
                Opacity = 0,
            };
            Canvas.SetLeft(noteTb, 24); Canvas.SetTop(noteTb, 74);
            var dismiss = new TextBlock
            {
                Text = "点击收起",
                Foreground = new SolidColorBrush(Color.FromRgb(150, 143, 130)),
                FontSize = 9,
                Opacity = 0,
            };
            Canvas.SetRight(dismiss, 16); Canvas.SetBottom(dismiss, 24);
            paperG.Children.Add(titleTb);
            paperG.Children.Add(noteTb);
            paperG.Children.Add(dismiss);
            paperG.Opacity = 0;
            // folded -> unfolded: scaleX 0.18 -> 1 around the left fold edge (pet.html paperG
            // transform-origin: left center), fold lines fade out after settling
            var paperScale = new ScaleTransform(0.18, 1);
            var paperT = new TranslateTransform(0, 50);
            var paperTG = new TransformGroup();
            paperTG.Children.Add(paperScale);
            paperTG.Children.Add(paperT);
            paperG.RenderTransform = paperTG;
            paperG.RenderTransformOrigin = new Point(0.07, 0.5);
            paperG.MouseLeftButtonDown += (s, e) => { try { overlay.Close(); } catch { } };
            Canvas.SetLeft(paperG, 0); Canvas.SetTop(paperG, 0);
            canvas.Children.Add(paperG);

            // paw (Twemoji fill), starts above the canvas
            var pawPath = new System.Windows.Shapes.Path
            {
                Data = System.Windows.Media.Geometry.Parse(PawPathData),
                Fill = lineBrush,
                Stretch = Stretch.None,
                RenderTransform = new TranslateTransform(78, 10),
            };
            var pawG = new Canvas { Width = 200, Height = 240 };
            // pet.html: translate(78,10) scale(1.55) fill currentColor
            var pawScale = new ScaleTransform(1.55, 1.55);
            var pawT = new TransformGroup();
            pawT.Children.Add(pawScale);
            pawT.Children.Add(new TranslateTransform(78, 10));
            pawPath.RenderTransform = pawT;
            pawG.Children.Add(pawPath);
            // press animation drives the whole paw group
            var pawGroupT = new TranslateTransform(0, -190);
            pawG.RenderTransform = pawGroupT;
            Canvas.SetLeft(pawG, 0); Canvas.SetTop(pawG, 0);
            canvas.Children.Add(pawG);

            var host = new Grid { Children = { canvas } };
            overlay.Content = host;

            var close = (System.Action)(() =>
            {
                try { overlay.Close(); } catch { }
            });

            overlay.Loaded += (s, e) =>
            {
                // 1) paw presses down
                var pawDown = new DoubleAnimation
                {
                    From = -190, To = 6, Duration = TimeSpan.FromMilliseconds(300),
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                };
                pawDown.Completed += (s2, e2) =>
                {
                    // 2) paper unfolds: rises with overshoot AND expands horizontally from
                    //    the folded state (scaleX 0.18 -> 1); fold lines soften after
                    var tg2 = (TransformGroup)paperG.RenderTransform;
                    var riseT = (TranslateTransform)tg2.Children[1];
                    var unfoldX = (ScaleTransform)tg2.Children[0];
                    var kf = new DoubleAnimationUsingKeyFrames();
                    kf.KeyFrames.Add(new System.Windows.Media.Animation.LinearDoubleKeyFrame(50, TimeSpan.Zero));
                    var f1 = new System.Windows.Media.Animation.EasingDoubleKeyFrame(-9, TimeSpan.FromMilliseconds(300));
                    f1.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut };
                    var f2 = new System.Windows.Media.Animation.EasingDoubleKeyFrame(0, TimeSpan.FromMilliseconds(520));
                    f2.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut };
                    kf.KeyFrames.Add(f1); kf.KeyFrames.Add(f2);
                    riseT.BeginAnimation(TranslateTransform.YProperty, kf);
                    var unfold = new DoubleAnimation
                    {
                        From = 0.18, To = 1, Duration = TimeSpan.FromMilliseconds(480),
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    };
                    unfoldX.BeginAnimation(ScaleTransform.ScaleXProperty, unfold);
                    var fade = new DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(300) };
                    paperG.BeginAnimation(UIElement.OpacityProperty, fade);
                    foreach (System.Windows.Shapes.Line ln in paperG.Children.OfType<System.Windows.Shapes.Line>())
                    {
                        var lf = new DoubleAnimation { From = 0.5, To = 0.25, Duration = TimeSpan.FromMilliseconds(500), BeginTime = TimeSpan.FromMilliseconds(320) };
                        ln.BeginAnimation(UIElement.OpacityProperty, lf);
                    }
                    // 3) text appears after the paper settles
                    var tfade = new DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(240) };
                    tfade.BeginTime = TimeSpan.FromMilliseconds(300);
                    titleTb.BeginAnimation(UIElement.OpacityProperty, tfade);
                    var nfade = new DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(240) };
                    nfade.BeginTime = TimeSpan.FromMilliseconds(430);
                    noteTb.BeginAnimation(UIElement.OpacityProperty, nfade);
                    var dfade = new DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(240) };
                    dfade.BeginTime = TimeSpan.FromMilliseconds(430);
                    dismiss.BeginAnimation(UIElement.OpacityProperty, dfade);
                    // 4) paw lifts away, resting just above the paper edge
                    var pawUp = new DoubleAnimation
                    {
                        From = 6, To = -44, Duration = TimeSpan.FromMilliseconds(430),
                        BeginTime = TimeSpan.FromMilliseconds(360),
                        EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut },
                    };
                    pawGroupT.BeginAnimation(TranslateTransform.YProperty, pawUp);
                };
                pawGroupT.BeginAnimation(TranslateTransform.YProperty, pawDown);
                var t2 = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) };
                t2.Tick += (s2, e2) => { t2.Stop(); close(); };
                t2.Start();
            };
            overlay.Show();
        }
    }
}
