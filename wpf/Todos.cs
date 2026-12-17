// Todos: list rendering + add/toggle/delete/pin, mirrors renderer.js buildTodoItem
using System;
using System.Collections.Generic;
using System.Linq;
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
        bool hiddenOpen;   // 2026-12-17: collapsed state of the hidden section
        string query = "";

        public TodoPane(Shell shell)
        {
            this.shell = shell;
            RebindInputs();
        }

        // RebuildUi recreates TodoInput/SearchBox/DoneHead; the KeyDown/TextChanged handlers
        // must be re-attached to the NEW controls, otherwise Enter-to-add silently dies.
        public void RebindInputs()
        {
            shell.TodoInput.KeyDown -= OnInputKey;   // avoid double-bind
            shell.TodoInput.KeyDown += OnInputKey;
            shell.SearchBox.TextChanged -= OnSearch;
            shell.SearchBox.TextChanged += OnSearch;
            shell.DoneHead.MouseLeftButtonDown -= OnDoneHead;
            shell.DoneHead.MouseLeftButtonDown += OnDoneHead;
            shell.HiddenHead.MouseLeftButtonDown -= OnHiddenHead;
            shell.HiddenHead.MouseLeftButtonDown += OnHiddenHead;
        }

        void OnSearch(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            query = shell.SearchBox.Text.Trim().ToLower();
            Render();
        }

        void OnDoneHead(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            e.Handled = true;   // stop bubbling to Shell's window DragMove (same family as the card-drag fix)
            doneOpen = !doneOpen;
            shell.DoneListPane.Visibility = doneOpen ? Visibility.Visible : Visibility.Collapsed;
            Render();
        }

        void OnHiddenHead(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            e.Handled = true;
            hiddenOpen = !hiddenOpen;
            shell.HiddenListPane.Visibility = hiddenOpen ? Visibility.Visible : Visibility.Collapsed;
            Render();
        }

        public void Reload() { Reload(false); }
        public void Reload(bool force)
        {
            var loaded = Store.Read<List<Todo>>("todos.json", new List<Todo>());
            // silent reconcile: skip re-render when nothing changed (avoids scroll jump / flicker).
            // P8: after RebuildUi the panes are brand-new EMPTY controls while this Pane instance
            // (and lastSerialized) survive — data unchanged would skip render and leave the list
            // blank (user saw "调字体大小→全部待办消失"). force=true bypasses the compare.
            // 2026-12-16 E2E-caught: the skip path used to ALSO swap instances
            // (todos.Clear/AddRange(loaded)) WITHOUT re-rendering — every on-screen card kept
            // closures over the previous generation, so chip edits (set reminder / toggle /
            // pin) wrote to DETACHED objects and SaveAll silently discarded them. Data
            // unchanged ⇒ the live instances already match the disk ⇒ just return.
            var fresh = Store.Serialize(loaded);
            if (!force && fresh == lastSerialized) return;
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

        // 2026-12-17 user feature (hide without losing): status stays "pending" and the
        // reminder scanner reads todos.json fresh each pass filtering only status/deletedAt,
        // so hidden todos keep firing — including repeat roll-forward ("到点吃饭那些").
        void ToggleHidden(Todo t)
        {
            t.hidden = !t.hidden;
            SaveAll();
            Render();
            shell.Toast(t.hidden ? "已隐藏——到点照样提醒" : "已恢复显示");
        }

        public void Render()
        {
            // 2026-12-17: Render must NOT touch ToastHost — Toast() owns visibility
            // (Tag=1 and the text persist, so the old line resurrected a dismissed
            // toast on every re-render and it stayed forever: the hide timer was
            // already stopped). Repro was: add todo (toast) -> auto-hide -> toggle
            // another done -> stale toast back and stuck.
            shell.TodoListPane.Children.Clear();
            shell.DoneListPane.Children.Clear();
            shell.HiddenListPane.Children.Clear();

            var alive = todos.FindAll(t => t.deletedAt == null);
            // pinned first, then insertion order; search filter on title
            // 2026-12-17: hidden = pending-and-collapsed. status stays "pending" so the
            // reminder scanner (Remind.cs, fresh disk read, filters status/deletedAt only)
            // keeps firing hidden todos — user requirement: "提醒不变，比如到点吃饭那些".
            var pending = alive.FindAll(t => t.status == "pending" && !t.hidden && InScope(t));
            var hiddenList = alive.FindAll(t => t.status == "pending" && t.hidden && InScope(t));
            var done = alive.FindAll(t => t.status == "done" && InScope(t));
            // 2026-12-17: OrderBy is a STABLE sort; List.Sort turns unstable (quicksort)
            // at >=16 items and could shuffle same-pin rows, undoing a drag reorder on
            // the next render.
            pending = pending.OrderBy(t => t.pin ? 0 : 1).ToList();

            foreach (var t in pending) shell.TodoListPane.Children.Add(BuildItem(t, false));
            foreach (var t in done) shell.DoneListPane.Children.Add(BuildItem(t, true));
            foreach (var t in hiddenList) shell.HiddenListPane.Children.Add(BuildItem(t, false));
            shell.DoneHead.Text = "已完成 (" + done.Count + ") " + (doneOpen ? "▾" : "▸");
            // hidden section: header only when non-empty, never in wallpaper mode (the
            // wall is todo-only; hidden todos still remind via toast from there)
            bool wall = Skin.IsWallpaper;
            shell.HiddenHead.Text = "🙈 已隐藏 (" + hiddenList.Count + ") " + (hiddenOpen ? "▾" : "▸");
            shell.HiddenHead.Visibility = (!wall && hiddenList.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
            shell.HiddenListPane.Visibility = (!wall && hiddenOpen && hiddenList.Count > 0) ? Visibility.Visible : Visibility.Collapsed;
            // week summary bar
            var s = WeekStats.Compute(alive);
            var txt = WeekStats.BarText(s);
            if (txt != lastWeekBar)
            {
                lastWeekBar = txt;
                var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                row.Children.Add(Icons.Make("chart", Theme.Accent));
                row.Children.Add(new TextBlock
                {
                    Text = txt, Foreground = Skin.Fg, FontSize = Ui.S(11.5),
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0),
                });
                // todoBadge port: golden chip with the open count (right of the stats)
                int open = 0;
                foreach (var t in alive) if (t.status != "done") open++;
                if (open > 0)
                {
                    var badge = new Border
                    {
                        Background = new SolidColorBrush(Color.FromArgb(36, 255, 193, 94)),
                        CornerRadius = new CornerRadius(7),
                        Padding = new Thickness(6, 0, 6, 1),
                        Margin = new Thickness(8, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = new TextBlock
                        {
                            Text = open + " 待办",
                            Foreground = Theme.GoldBrush,
                            FontSize = Ui.S(10.5),
                            FontWeight = FontWeights.SemiBold,
                        },
                    };
                    row.Children.Add(badge);
                }
                shell.WeekBar.Content = row;
            }
        }
        string lastWeekBar = "";

        bool InScope(Todo t)
        {
            if (query.Length == 0) return true;
            return t.title != null && t.title.ToLower().Contains(query);
        }

        FrameworkElement BuildItem(Todo t, bool done)
        {
            bool hid = t.hidden && !done;   // 2026-12-17: collapsed-pending render mode
            var cardBg = t.pin && !done
                ? Color.FromArgb(30, 255, 200, 80)    // pinned warm tint
                : Color.FromArgb(28, 255, 255, 255);  // raised card (white 11%)
            var card = new Border
            {
                // parity: Electron treats the whole .todo-item as interactive for click-through
                // parity: Electron treats the whole .todo-item as interactive for click-through
                Tag = "interactive",   // wallpaper-mode click-through guard
                CornerRadius = new CornerRadius(10),
                Background = Skin.IsWallpaper
                    ? (t.pin && !done ? (Brush)new SolidColorBrush(Color.FromArgb(40, 255, 200, 80)) : Skin.CardFill)
                    : new SolidColorBrush(cardBg),
                BorderBrush = Skin.IsWallpaper ? Skin.CardLine : null,
                BorderThickness = new Thickness(Skin.IsWallpaper ? 1 : 0),
                Padding = new Thickness(11, 9, 11, 9),
                Margin = new Thickness(0, 2, 0, 5),
                Cursor = Cursors.Hand,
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
                FontSize = Ui.S(10.5),
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = done ? Visibility.Visible : Visibility.Hidden,
            };
            check.Child = checkText;
            System.Windows.Automation.AutomationProperties.SetName(check, "勾选:" + t.title);
            check.MouseLeftButtonDown += (s, e) => { e.Handled = true; ToggleDone(t); };
            Grid.SetColumn(check, 0);
            row.Children.Add(check);

            var title = new TextBlock
            {
                Text = t.title + ((t.subitems != null && t.subitems.Length > 0)
                    ? "（" + t.subitems.Length + "项）" : ""),
                Foreground = (done || hid) ? Skin.FgDim : Skin.Fg,
                FontSize = Ui.S(13.5),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(7, 0, 0, 0),
                // 2026-12-17 click-reliability hardening: Transparent background =
                // deterministic whole-box click target for the double-click edit
                // below. Single clicks still bubble to the card (handler returns
                // without Handled for ClickCount<2), so drag stays intact.
                Background = Brushes.Transparent,
            };
            if (done) title.TextDecorations = TextDecorations.Strikethrough;
            if (t.subitems != null && t.subitems.Length > 0)
                title.ToolTip = "清单：" + string.Join("、", t.subitems) + "\n（双击标题可编辑）";
            else
                title.ToolTip = "双击可编辑";
            Grid.SetColumn(title, 1);
            row.Children.Add(title);
            // double-click to edit in place: swap the TextBlock for a TextBox,
            // Enter saves (natural-time parsing still applies on the saved text), Esc cancels
            title.Cursor = Cursors.Hand;
            title.MouseLeftButtonDown += (s2, e2) =>
            {
                if (e2.ClickCount < 2) return;
                e2.Handled = true;
                var box = new TextBox
                {
                    Text = t.title,
                    FontSize = Ui.S(13),
                    Foreground = Skin.Fg,
                    Background = Skin.InputFill,
                    BorderBrush = Theme.AccentBrush,
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(4, 2, 4, 2),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                int col = Grid.GetColumn(title);
                int idx = row.Children.IndexOf(title);
                row.Children.Remove(title);
                box.SetValue(Grid.ColumnProperty, col);
                row.Children.Insert(idx, box);
                box.Focus();
                box.SelectAll();
                System.Windows.RoutedEventHandler onLost = null;
                Action Restore = () =>
                {
                    if (onLost != null) box.LostFocus -= onLost;
                    int i2 = row.Children.IndexOf(box);
                    if (i2 >= 0) row.Children.Remove(box);
                    title.SetValue(Grid.ColumnProperty, col);
                    row.Children.Insert(i2 >= 0 ? i2 : idx, title);
                    Render();
                };
                onLost = (s3, e3) => { if (row.Children.Contains(box)) Restore(); };
                box.LostFocus += onLost;
                Action save = () =>
                {
                    var nt = box.Text == null ? "" : box.Text.Trim();
                    if (nt.Length == 0) { Restore(); return; }
                    // keep natural-time behaviour: re-parse "明天 15:00 交周报" style input
                    var parsed = NaturalTime.Parse(nt);
                    t.title = parsed != null ? parsed.title : nt;
                    if (parsed != null && parsed.remindAt != null && parsed.remindAt > 0)
                        t.remindAt = parsed.remindAt;
                    Store.Write("todos.json", todos);
                    Restore();
                    shell.Toast("已保存");
                };
                box.KeyDown += (s3, e3) =>
                {
                    if (e3.Key == Key.Enter) { e3.Handled = true; save(); }
                    else if (e3.Key == Key.Escape) { e3.Handled = true; Restore(); }
                };
                            };

            // actions (visible while hovering the row)
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
            };
            if (hid)
            {
                var unhide = MiniAct("↩", "恢复显示（隐藏期间提醒照常响）");
                System.Windows.Automation.AutomationProperties.SetName(unhide, "恢复:" + t.title);
                unhide.MouseLeftButtonDown += (s, e) => { e.Handled = true; ToggleHidden(t); };
                actions.Children.Add(unhide);
            }
            else if (!done)
            {
                var pin = MiniAct("📌", t.pin ? "取消置顶" : "置顶（排到最上面）");
                System.Windows.Automation.AutomationProperties.SetName(pin, "置顶:" + t.title);
                pin.MouseLeftButtonDown += (s, e) => { e.Handled = true; TogglePin(t); };
                if (t.pin) pin.Opacity = 1;
                actions.Children.Add(pin);
                var hide = MiniAct("🙈", "隐藏（不常看又删不得——提醒照常响）");
                System.Windows.Automation.AutomationProperties.SetName(hide, "隐藏:" + t.title);
                hide.MouseLeftButtonDown += (s, e) => { e.Handled = true; ToggleHidden(t); };
                actions.Children.Add(hide);
            }
            var del = MiniAct("✕", "删除（30 天内可在回收站找回）");
            System.Windows.Automation.AutomationProperties.SetName(del, "删除:" + t.title);
            del.MouseLeftButtonDown += (s, e) => { e.Handled = true; Delete(t); };
            actions.Children.Add(del);
            Grid.SetColumn(actions, 2);
            row.Children.Add(actions);

            // --- row 1: timestamps (CSS .t-time: padding-left 22, 10px, dim; remind accent;
            // fired #ffd98a gold; "+ 设提醒" as a visible capsule chip) ---
            var time = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(24, 6, 0, 0),
            };
            Grid.SetRow(time, 1);
            grid.Children.Add(time);

            time.Children.Add(TimeChip("建 " + Fmt(t.createdAt)));
            // 2026-12-17: persistent pin indicator. Electron had `.t-pin.pinned
            // {opacity:.9}` — a pinned todo showed its 📌 WITHOUT hover. The WPF port
            // dropped that (actions row is hover-only), so pinning produced almost no
            // visible change: 12%-alpha tint + the 📌 you just clicked vanished when
            // Render() rebuilt the card hidden again (user: "点击置顶，并没有什么变化").
            // This gold chip is the standing proof + a big click target to unpin.
            if (t.pin && !done && !hid)
            {
                var pinChip = new TextBlock
                {
                    Text = "📌 已置顶",
                    FontSize = Ui.S(10.5),
                    Foreground = Theme.GoldBrush,
                    Cursor = Cursors.Hand,
                    Padding = new Thickness(2, 0, 2, 1),
                    Margin = new Thickness(0, 0, 8, 0),
                    Background = Brushes.Transparent,
                    ToolTip = "点击取消置顶",
                };
                System.Windows.Automation.AutomationProperties.SetName(pinChip, "取消置顶:" + t.title);
                pinChip.MouseLeftButtonDown += (s, e) => { e.Handled = true; TogglePin(t); };
                time.Children.Add(pinChip);
            }
            if (!done)
            {
                bool fired = t.remindFiredAt != null && t.remindFiredAt > 0;
                var remind = new TextBlock
                {
                    // fired reminders fold into one gold text chip (no triple-timestamp noise)
                    Text = fired ? "已提醒" : (t.remindAt != null && t.remindAt > 0
                        ? "提 " + Fmt(t.remindAt.Value)
                        : "+ 设提醒"),
                    FontSize = Ui.S(10.5),
                    Foreground = fired ? Theme.GoldBrush : Theme.AccentBrush,
                    Cursor = Cursors.Hand,
                    Padding = new Thickness(2, 0, 2, 1),
                    Margin = new Thickness(0, 0, 8, 0),
                    // 2026-12-17 click-reliability hardening: Transparent background =
                    // deterministic click box for opening the reminder editor.
                    Background = Brushes.Transparent,
                    // CSS .remind: dashed accent underline -> clickable link feel
                    TextDecorations = fired ? null : new TextDecorationCollection
                    {
                        new TextDecoration
                        {
                            Location = TextDecorationLocation.Underline,
                            Pen = new Pen(new SolidColorBrush(Color.FromArgb(110, 127, 184, 255)), 1),
                        },
                    },
                };
                remind.MouseLeftButtonDown += (s, e) => { e.Handled = true; RemindEditor.OpenFor(t, this, remind); };
                System.Windows.Automation.AutomationProperties.SetName(remind, "提醒:" + t.title);
                time.Children.Add(remind);
            }
            else
            {
                if (t.doneAt != null && t.doneAt > 0)
                    time.Children.Add(TimeChip("完 " + Fmt(t.doneAt.Value)));
            }

            // 2026-12-16 user: readability on ANY wallpaper — soft glow behind the card
            // content (dark skin -> black glow behind white text; light skin -> white glow)
            if (Skin.IsWallpaper)
            {
                card.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 7, ShadowDepth = 0, Opacity = 0.55,
                    Color = Skin.Current == "wp-light" ? Colors.White : Colors.Black,
                };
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
                // 2026-12-17: Handled is REQUIRED — without it the press bubbles to the
                // window-level DragMove handler in Shell, which steals the gesture: in
                // normal mode dragging a card moved the whole window and the reorder
                // DoDragDrop below never fired. Electron parity: the whole .todo-item is
                // an interactive (no-drag) region.
                card.MouseLeftButtonDown += (s, e) => { e.Handled = true; down = true; downPos = e.GetPosition(card); };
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
                FontSize = Ui.S(12),
                Margin = new Thickness(4, 0, 2, 0),
                Cursor = Cursors.Hand,
                ToolTip = tip,
                // 2026-12-17 click-reliability hardening (probe-verified): a null-
                // Background TextBlock hit-tests through its TEXT GLYPHS; an explicit
                // Transparent background makes the whole layout box (padding and gaps
                // included) a deterministic click target — matters for 12px glyphs
                // like 📌/✕. (The "pin does nothing" report itself turned out to be
                // invisible feedback, not dead clicks — HitTestProbe proved the glyph
                // box was hittable; the real fix is the persistent pin chip in Render.)
                Background = Brushes.Transparent,
            };
        }

        static TextBlock TimeChip(string text)
        {
            return new TextBlock
            {
                Text = text,
                Foreground = Skin.IsWallpaper ? Skin.FgDim : (Brush)new SolidColorBrush(Color.FromArgb(130, 232, 238, 247)),
                FontSize = Ui.S(10.5),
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
