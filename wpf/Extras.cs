// Extras: trash (30-day soft-delete recovery) + weekly stats (port of trash:list & computeWeekStats)
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WallpaperMemo
{
    public static class Trash
    {
        const long ThirtyDays = 30L * 24 * 3600 * 1000;

        // open the trash window; also purges entries older than 30 days (port of trash:list)
        public static void Open(Shell shell, TodoPane pane)
        {
            long cutoff = Store.Now() - ThirtyDays;
            var todos = Store.Read<List<Todo>>("todos.json", new List<Todo>());
            int before = todos.Count;
            todos.RemoveAll(t => t.deletedAt != null && t.deletedAt < cutoff);
            if (todos.Count != before) { Store.Write("todos.json", todos); pane.Reload(); }

            var win = new Window
            {
                Title = "回收站（30 天内可找回）",
                SizeToContent = SizeToContent.Height,
                Width = 380,
                MaxHeight = 480,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Background = Theme.Bg2Brush,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow,
            };

            win.Loaded += (s2, e2) =>
            {
                try
                {
                    var wa = SystemParameters.WorkArea;
                    double x = shell.Left + shell.ActualWidth + 8;
                    if (x + win.ActualWidth > wa.Right) x = shell.Left - win.ActualWidth - 8;
                    if (x < wa.Left) x = wa.Left + 8;
                    double y = shell.Top;
                    if (y + win.ActualHeight > wa.Bottom) y = wa.Bottom - win.ActualHeight - 8;
                    win.Left = x; win.Top = y;
                }
                catch { }
            };

            WinGate.Register("trash", win);            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(12) };
            var list = new StackPanel();
            scroll.Content = list;
            win.Content = scroll;

            var trashed = todos.FindAll(t => t.deletedAt != null);
            trashed.Sort((a, b) => (b.deletedAt ?? 0).CompareTo(a.deletedAt ?? 0));
            if (trashed.Count == 0)
            {
                list.Children.Add(new TextBlock
                {
                    Text = "回收站是空的",
                    Foreground = Theme.FgDimBrush,
                    FontSize = 12,
                    Margin = new Thickness(4, 8, 0, 8),
                });
            }
            foreach (var t in trashed)
            {
                var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3), LastChildFill = true };
                var days = (int)((Store.Now() - (t.deletedAt ?? 0)) / 86400000);
                var name = new TextBlock
                {
                    Text = "✅ " + t.title + "（" + days + " 天前删）",
                    Foreground = Theme.FgBrush,
                    FontSize = 12,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                };
                var btns = new StackPanel { Orientation = Orientation.Horizontal };
                var restore = MiniBtn("恢复");
                var del = MiniBtn("彻底删除");
                restore.Click += (s, e) =>
                {
                    t.deletedAt = null;
                    Store.Write("todos.json", todos);
                    pane.Reload();
                    win.Close(); Trash.Open(shell, pane); // refresh
                };
                del.Click += (s, e) =>
                {
                    todos.Remove(t);
                    Store.Write("todos.json", todos);
                    pane.Reload();
                    win.Close(); Trash.Open(shell, pane);
                };
                btns.Children.Add(restore);
                btns.Children.Add(del);
                DockPanel.SetDock(btns, Dock.Right);
                row.Children.Add(btns);
                row.Children.Add(name);
                list.Children.Add(row);
            }
            win.Show();
        }

        static Button MiniBtn(string label)
        {
            return new Button
            {
                Content = label,
                FontSize = 11,
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(4, 0, 0, 0),
                Background = Theme.CardBrush,
                Foreground = Theme.FgBrush,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
            };
        }
    }

    public static class WeekStats
    {
        static DateTime WeekStart()
        {
            var d = DateTime.Now;
            int offset = ((int)d.DayOfWeek + 6) % 7; // Monday = 0
            var ws = d.Date.AddDays(-offset);
            return ws;
        }

        public class Stats
        {
            public int added, doneCount, undoneCount, overdueCount;
            public List<Todo> doneThisWeek = new List<Todo>();
        }

        public static Stats Compute(List<Todo> todos)
        {
            var ws = WeekStart();
            long wsMs = NaturalTime.Epoch(ws);
            long nowMs = Store.Now();
            var s = new Stats();
            foreach (var t in todos)
            {
                if (t.deletedAt != null) continue;
                if (t.createdAt >= wsMs) s.added++;
                if (t.status == "done" && t.doneAt != null && t.doneAt >= wsMs) { s.doneCount++; s.doneThisWeek.Add(t); }
                if (t.status == "pending")
                {
                    s.undoneCount++;
                    if (t.remindAt != null && t.remindAt < nowMs) s.overdueCount++;
                }
            }
            return s;
        }

        public static string BarText(Stats s)
        {
            var txt = "📊 本周：新增 " + s.added + " · 完成 " + s.doneCount + " · 未完成 " + s.undoneCount;
            if (s.overdueCount > 0) txt += "（" + s.overdueCount + " 条过期）";
            return txt;
        }

        public static void Open(Shell shell, List<Todo> todos)
        {
            var s = Compute(todos);
            var win = new Window
            {
                Title = "本周小结",
                SizeToContent = SizeToContent.Height,
                Width = 400,
                MaxHeight = 480,
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Background = Theme.Bg2Brush,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow,
            };

            win.Loaded += (s2, e2) =>
            {
                try
                {
                    var wa = SystemParameters.WorkArea;
                    double x = shell.Left + shell.ActualWidth + 8;
                    if (x + win.ActualWidth > wa.Right) x = shell.Left - win.ActualWidth - 8;
                    if (x < wa.Left) x = wa.Left + 8;
                    double y = shell.Top;
                    if (y + win.ActualHeight > wa.Bottom) y = wa.Bottom - win.ActualHeight - 8;
                    win.Left = x; win.Top = y;
                }
                catch { }
            };

            WinGate.Register("weekstats", win);            var body = new StackPanel { Margin = new Thickness(16) };
            int total = s.undoneCount + s.doneCount;
            int rate = total > 0 ? s.doneCount * 100 / total : 0;
            body.Children.Add(new TextBlock
            {
                Text = "这周你添加了 " + s.added + " 件事，完成了 " + s.doneCount + " 件，还有 " + s.undoneCount + " 件没做完"
                    + (s.overdueCount > 0 ? "（其中 " + s.overdueCount + " 件提醒时间已过）" : "")
                    + "，完成率 " + rate + "%。",
                Foreground = Theme.FgBrush,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 10),
            });

            // per-day completion (this week, up to today)
            body.Children.Add(new TextBlock { Text = "每天完成", Foreground = Theme.FgDimBrush, FontSize = 11, Margin = new Thickness(0, 4, 0, 4) });
            string[] dayNames = { "一", "二", "三", "四", "五", "六", "日" };
            var today = DateTime.Now.Date;
            var ws = WeekStart();
            for (int i = 0; i < 7; i++)
            {
                var day = ws.AddDays(i);
                if (day > today) break;
                long from = NaturalTime.Epoch(day);
                long to = from + 86400000L;
                int n = s.doneThisWeek.FindAll(t => t.doneAt != null && t.doneAt >= from && t.doneAt < to).Count;
                bool isToday = day == today;
                string label = isToday ? "今天" : "周" + dayNames[((int)day.DayOfWeek + 6) % 7];
                body.Children.Add(new TextBlock
                {
                    Text = label + "（" + (day.Month) + "/" + day.Day + "）  " + (n > 0 ? "✅ " + n + " 件" : "—"),
                    Foreground = isToday ? Theme.AccentBrush : Theme.FgBrush,
                    FontSize = 12,
                    Margin = new Thickness(4, 2, 0, 2),
                });
            }

            // recent done (max 5)
            s.doneThisWeek.Sort((a, b) => (b.doneAt ?? 0).CompareTo(a.doneAt ?? 0));
            if (s.doneThisWeek.Count > 0)
            {
                body.Children.Add(new TextBlock { Text = "最近完成", Foreground = Theme.FgDimBrush, FontSize = 11, Margin = new Thickness(0, 10, 0, 4) });
                int shown = 0;
                foreach (var t in s.doneThisWeek)
                {
                    if (shown++ >= 5) break;
                    body.Children.Add(new TextBlock
                    {
                        Text = "✅ " + t.title,
                        Foreground = Theme.FgBrush,
                        FontSize = 12,
                        Opacity = 0.85,
                        Margin = new Thickness(4, 2, 0, 2),
                        TextTrimming = TextTrimming.CharacterEllipsis,
                    });
                }
            }
            win.Content = body;
            win.Show();
        }
    }
}
