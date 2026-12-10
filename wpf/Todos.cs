// Todos: list rendering + add/toggle/delete/pin, mirrors renderer.js buildTodoItem
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WallpaperMemo
{
    public class TodoPane
    {
        readonly Shell shell;
        readonly List<Todo> todos = new List<Todo>();
        bool doneOpen;
        string query = "";

        public TodoPane(Shell shell)
        {
            this.shell = shell;
            shell.TodoInput.KeyDown += OnInputKey;
            shell.SearchBox.TextChanged += (s, e) => { query = shell.SearchBox.Text.Trim().ToLower(); Render(); };
            shell.DoneHead.MouseLeftButtonDown += (s, e) =>
            {
                doneOpen = !doneOpen;
                shell.DoneListPane.Visibility = doneOpen ? Visibility.Visible : Visibility.Collapsed;
                Render();
            };
        }

        public void Reload()
        {
            var loaded = Store.Read<List<Todo>>("todos.json", new List<Todo>());
            // silent reconcile: skip re-render when nothing changed (avoids scroll jump / flicker)
            var fresh = Store.Serialize(loaded);
            if (fresh == lastSerialized) { todos.Clear(); todos.AddRange(loaded); return; }
            lastSerialized = fresh;
            todos.Clear();
            todos.AddRange(loaded);
            Render();
        }
        string lastSerialized = "";

        void SaveAll()
        {
            Store.Write("todos.json", todos);
            lastSerialized = Store.Serialize(todos);
        }

        void OnInputKey(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            var raw = shell.TodoInput.Text.Trim();
            if (raw.Length == 0) return;
            var parsed = NaturalTime.Parse(raw);
            var title = parsed != null ? parsed.title : raw;
            var t = new Todo
            {
                id = "td" + Store.Now().ToString("x"),
                title = title,
                createdAt = Store.Now(),
                status = "pending",
                remindAt = parsed != null ? parsed.remindAt : null,
            };
            todos.Insert(0, t);
            SaveAll();
            shell.TodoInput.Clear();
            Render();
            if (parsed != null)
            {
                var d = NaturalTime.FromEpoch(parsed.remindAt.Value);
                shell.Toast("已添加「" + title + "」，提醒已设：" + d.Month + "/" + d.Day + " "
                    + d.Hour.ToString("00") + ":" + d.Minute.ToString("00"));
            }
            else
            {
                shell.Toast("已添加「" + title + "」");
            }
        }

        void ToggleDone(Todo t)
        {
            if (t.status == "done") { t.status = "pending"; t.doneAt = null; }
            else { t.status = "done"; t.doneAt = Store.Now(); }
            SaveAll();
            Render();
        }

        void Delete(Todo t)
        {
            t.deletedAt = Store.Now();
            SaveAll();
            Render();
            shell.Toast("已删除，30 天内可在回收站找回");
        }

        void TogglePin(Todo t)
        {
            t.pin = !t.pin;
            SaveAll();
            Render();
            shell.Toast(t.pin ? "已置顶" : "已取消置顶");
        }

        public void Render()
        {
            shell.ToastHost.Visibility = shell.ToastText.Text.Length > 0 && shell.ToastHost.Tag != null
                ? Visibility.Visible : Visibility.Collapsed; // toast managed by Shell timer; no-op here
            shell.TodoListPane.Children.Clear();
            shell.DoneListPane.Children.Clear();

            var alive = todos.FindAll(t => t.deletedAt == null);
            // pinned first, then insertion order; search filter on title
            var pending = alive.FindAll(t => t.status == "pending" && InScope(t));
            var done = alive.FindAll(t => t.status == "done" && InScope(t));
            pending.Sort((a, b) => (b.pin ? 1 : 0) - (a.pin ? 1 : 0));

            foreach (var t in pending) shell.TodoListPane.Children.Add(BuildItem(t, false));
            foreach (var t in done) shell.DoneListPane.Children.Add(BuildItem(t, true));
            shell.DoneHead.Text = "已完成 (" + done.Count + ") " + (doneOpen ? "▾" : "▸");
            // week summary bar
            var s = WeekStats.Compute(alive);
            var txt = WeekStats.BarText(s);
            if (txt != lastWeekBar) { lastWeekBar = txt; shell.WeekBar.Content = new TextBlock { Text = txt, Foreground = Theme.FgBrush, FontSize = 12 }; }
        }
        string lastWeekBar = "";

        bool InScope(Todo t)
        {
            if (query.Length == 0) return true;
            return t.title != null && t.title.ToLower().Contains(query);
        }

        FrameworkElement BuildItem(Todo t, bool done)
        {
            var card = new Border
            {
                CornerRadius = new CornerRadius(8),
                Background = t.pin && !done
                    ? new SolidColorBrush(Color.FromArgb(20, 255, 200, 80))   // CSS :has(.pinned) 金底
                    : (Brush)Theme.CardBrush,
                Padding = new Thickness(10, 8, 10, 8),
                Margin = new Thickness(0, 2, 0, 2),
                Cursor = Cursors.Hand,
                Tag = "interactive",   // wallpaper-mode click-through guard
            };

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            card.Child = grid;

            // --- row 0: check | title | actions ---
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetRow(row, 0);
            grid.Children.Add(row);

            var check = new Border
            {
                Width = 17, Height = 17,
                CornerRadius = new CornerRadius(5),
                BorderThickness = new Thickness(1.5),
                BorderBrush = done ? Theme.AccentBrush : Theme.FgDimBrush,      // CSS .t-check
                Background = done ? Theme.AccentBrush : Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
            };
            var checkText = new TextBlock
            {
                Text = "✓",
                Foreground = new SolidColorBrush(Color.FromRgb(16, 35, 60)),    // CSS color #10233c
                FontSize = 10.5,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = done ? Visibility.Visible : Visibility.Hidden,
            };
            check.Child = checkText;
            check.MouseLeftButtonDown += (s, e) => { e.Handled = true; ToggleDone(t); };
            Grid.SetColumn(check, 0);
            row.Children.Add(check);

            var title = new TextBlock
            {
                Text = t.title + ((t.subitems != null && t.subitems.Length > 0)
                    ? "（" + t.subitems.Length + "项）" : ""),
                Foreground = done ? Theme.FgDimBrush : Theme.FgBrush,
                FontSize = 13.5,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(7, 0, 0, 0),
            };
            if (done) title.TextDecorations = TextDecorations.Strikethrough;
            if (t.subitems != null && t.subitems.Length > 0)
                title.ToolTip = "清单：" + string.Join("、", t.subitems);
            Grid.SetColumn(title, 1);
            row.Children.Add(title);

            // actions (visible while hovering the row)
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
            };
            if (!done)
            {
                var pin = MiniAct("📌", t.pin ? "取消置顶" : "置顶（排到最上面）");
                pin.MouseLeftButtonDown += (s, e) => { e.Handled = true; TogglePin(t); };
                if (t.pin) pin.Opacity = 1;
                actions.Children.Add(pin);
                var del = MiniAct("✕", "删除（30 天内可在回收站找回）");
                del.MouseLeftButtonDown += (s, e) => { e.Handled = true; Delete(t); };
                actions.Children.Add(del);
            }
            Grid.SetColumn(actions, 2);
            row.Children.Add(actions);

            // --- row 1: timestamps (CSS .t-time: padding-left 22, 10px, dim; remind accent;
            // fired #ffd98a gold; "+ 设提醒" as a visible capsule chip) ---
            var time = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(24, 3, 0, 0),
            };
            Grid.SetRow(time, 1);
            grid.Children.Add(time);

            time.Children.Add(TimeChip("建 " + Fmt(t.createdAt)));
            if (!done)
            {
                bool fired = t.remindFiredAt != null && t.remindFiredAt > 0;
                var remind = new TextBlock
                {
                    // fired reminders fold into one gold chip (no triple-timestamp noise)
                    Text = fired ? "✓ 已提醒" : (t.remindAt != null && t.remindAt > 0
                        ? "提 " + Fmt(t.remindAt.Value)
                        : "+ 设提醒"),
                    FontSize = 10.5,
                    Foreground = fired ? Theme.GoldBrush : Theme.AccentBrush,
                    Cursor = Cursors.Hand,
                    Padding = new Thickness(6, 1, 6, 2),
                    Margin = new Thickness(0, 0, 8, 0),
                };
                var remindBd = new Border
                {
                    CornerRadius = new CornerRadius(7),
                    Background = fired
                        ? new SolidColorBrush(Color.FromArgb(26, 255, 217, 138))
                        : (Brush)new SolidColorBrush(Color.FromArgb(26, 127, 184, 255)),
                    BorderBrush = fired
                        ? new SolidColorBrush(Color.FromArgb(90, 255, 217, 138))
                        : (Brush)new SolidColorBrush(Color.FromArgb(90, 127, 184, 255)),
                    BorderThickness = new Thickness(1),
                    Child = remind,
                    VerticalAlignment = VerticalAlignment.Center,
                    Tag = "interactive",
                };
                remindBd.MouseLeftButtonDown += (s, e) => { e.Handled = true; RemindEditor.OpenFor(t, this, remind); };
                time.Children.Add(remindBd);
            }
            else
            {
                if (t.doneAt != null && t.doneAt > 0)
                    time.Children.Add(TimeChip("完 " + Fmt(t.doneAt.Value)));
            }

            // hover: lift card bg + reveal actions (property triggers can't live on element.Triggers; events used)
            card.MouseEnter += (s, e) => { card.Background = Theme.CardHotBrush; actions.Visibility = Visibility.Visible; };
            card.MouseLeave += (s, e) => { card.Background = Theme.CardBrush; actions.Visibility = Visibility.Collapsed; };

            // drag to reorder (pending rows only) - port of renderer.js drag logic
            if (!done)
            {
                card.AllowDrop = true;
                Point downPos = new Point(0, 0);
                bool down = false;
                card.MouseLeftButtonDown += (s, e) => { down = true; downPos = e.GetPosition(card); };
                card.MouseLeftButtonUp += (s, e) => { down = false; };
                card.MouseMove += (s, e) =>
                {
                    if (!down || e.LeftButton != MouseButtonState.Pressed) return;
                    var pos = e.GetPosition(card);
                    if (Math.Abs(pos.X - downPos.X) < 4 && Math.Abs(pos.Y - downPos.Y) < 4) return;
                    down = false;
                    try { DragDrop.DoDragDrop(card, t.id, DragDropEffects.Move); } catch { }
                };
                card.DragOver += (s, e) => { e.Effects = DragDropEffects.Move; e.Handled = true; };
                card.Drop += (s, e) =>
                {
                    e.Handled = true;
                    var dragId = e.Data.GetData(DataFormats.StringFormat) as string;
                    if (string.IsNullOrEmpty(dragId) || dragId == t.id) return;
                    Reorder(dragId, t);
                };
            }
            return card;
        }

        static TextBlock MiniAct(string glyph, string tip)
        {
            return new TextBlock
            {
                Text = glyph,
                Foreground = Theme.FgDimBrush,
                FontSize = 12,
                Margin = new Thickness(4, 0, 2, 0),
                Cursor = Cursors.Hand,
                ToolTip = tip,
            };
        }

        static TextBlock TimeChip(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = Theme.FgDimBrush,
                FontSize = 10.5,
                Margin = new Thickness(0, 0, 8, 0),
            };
        }

        static string Fmt(long ms)
        {
            var d = new DateTime(1970, 1, 1).AddMilliseconds(ms).ToLocalTime();
            return (d.Month) + "/" + d.Day + " " + d.Hour.ToString("00") + ":" + d.Minute.ToString("00");
        }

        // used by RemindEditor (Phase 3) after editing
        public void SaveAndRender() { SaveAll(); Render(); }

        // used by suggestion bar (RulesPane): insert a prepared todo
        public void AddRaw(Todo t)
        {
            todos.Insert(0, t);
            SaveAll();
            Render();
        }

        // drag reorder: move dragId before/after target (port of renderer.js ondrop incl. pin fix)
        void Reorder(string dragId, Todo target)
        {
            int from = todos.FindIndex(x => x.id == dragId);
            if (from < 0) return;
            var moved = todos[from];
            todos.RemoveAt(from);
            int to = todos.FindIndex(x => x.id == target.id);
            if (to < 0) { SaveAll(); Render(); return; }
            if (target.pin && !moved.pin) to += 1; // 拖到置顶项后面
            todos.Insert(to, moved);
            SaveAll();
            Render();
        }
    }
}
