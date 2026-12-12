// Rules: trigger-word matching -> suggestion bar -> one-click todo w/ checklist;
// rule manager window (add/edit/delete) - port of renderer.js Phase 3
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace WallpaperMemo
{
    public static class RuleMatcher
    {
        // returns list of (rule, hitKeywords) for enabled rules whose keywords appear in text
        public static List<KeyValuePair<Rule, List<string>>> Match(string text, List<Rule> rules)
        {
            var hits = new List<KeyValuePair<Rule, List<string>>>();
            if (text == null || text.Trim().Length == 0) return hits;
            var lower = text.ToLower();
            foreach (var r in rules ?? new List<Rule>())
            {
                if (!r.enabled) continue;
                var hit = new List<string>();
                foreach (var kw in r.keywords ?? new string[0])
                {
                    var k = (kw ?? "").ToLower().Trim();
                    if (k.Length > 0 && lower.Contains(k)) hit.Add(kw);
                }
                if (hit.Count > 0) hits.Add(new KeyValuePair<Rule, List<string>>(r, hit));
            }
            return hits;
        }
    }

    public class RulesPane
    {
        readonly Shell shell;
        readonly TodoPane pane;
        List<Rule> rules = new List<Rule>();
        readonly HashSet<string> matchedShown = new HashSet<string>();
        Border suggestBar;
        System.Windows.Threading.DispatcherTimer inputTimer;
        TextBox boundInput;
        Button boundRulesBtn;

        public RulesPane(Shell shell, TodoPane pane)
        {
            this.shell = shell;
            this.pane = pane;

            suggestBar = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(200, 70, 80, 100)),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 6),
                Visibility = Visibility.Collapsed,
            };
            Rebind();
        }

        // RebuildUi swaps TodoInput/BtnRules for fresh controls — constructor-time bindings
        // would die silently (same family as the TodoPane KeyDown bug). Re-hook + re-insert.
        public void Rebind()
        {
            if (boundInput == shell.TodoInput && boundRulesBtn == shell.BtnRules) return;
            boundInput = shell.TodoInput;
            boundRulesBtn = shell.BtnRules;
            // insert suggestion bar right below the todo input; an element can have only
            // ONE logical parent in WPF — detach from the previous input's panel first
            // (RebuildUi crashed here with InvalidOperationException before this fix)
            var oldParent = LogicalTreeHelper.GetParent(suggestBar) as StackPanel;
            if (oldParent != null) oldParent.Children.Remove(suggestBar);
            var parent = LogicalTreeHelper.GetParent(shell.TodoInput) as StackPanel;
            if (parent != null)
            {
                int idx = parent.Children.IndexOf(shell.TodoInput);
                parent.Children.Insert(idx + 1, suggestBar);
            }
            shell.TodoInput.TextChanged += (s, e) =>
            {
                if (inputTimer != null) inputTimer.Stop();
                inputTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                inputTimer.Tick += (s2, e2) => { inputTimer.Stop(); ScanSuggestions(); };
                inputTimer.Start();
            };
            shell.BtnRules.Click += (s, e) => OpenManager();
        }

        List<Rule> LoadRules() { return Store.Read<List<Rule>>("rules.json", new List<Rule>()); }

        void ScanSuggestions()
        {
            var text = shell.TodoInput.Text;
            rules = LoadRules();
            var hits = RuleMatcher.Match(text, rules);
            var fresh = new List<KeyValuePair<Rule, List<string>>>();
            foreach (var h in hits)
                if (!matchedShown.Contains("todo:" + h.Key.id)) fresh.Add(h);
            if (fresh.Count == 0)
            {
                if (suggestBar.Tag == null || (string)suggestBar.Tag != "pinned")
                    suggestBar.Visibility = Visibility.Collapsed;
                return;
            }
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new TextBlock
            {
                Text = "生成待办：",
                Foreground = Theme.FgDimBrush,
                FontSize = 11,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
            });
            foreach (var h in fresh)
            {
                var rule = h.Key;
                int nItems = rule.items != null ? rule.items.Length : 0;
                var item = new TextBlock
                {
                    Text = "☐ " + rule.title + "（" + string.Join("/", h.Value) + "）" + (nItems > 0 ? " 带出" + nItems + "项" : ""),
                    Foreground = Theme.AccentBrush,
                    FontSize = 11.5,
                    Margin = new Thickness(0, 0, 8, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = "点击确认 → 加入待办清单",
                };
                var captured = rule;
                item.MouseLeftButtonDown += (s, e) =>
                {
                    var todo = new Todo
                    {
                        id = "td" + Store.Now().ToString("x"),
                        title = captured.title,
                        subitems = captured.items,
                        createdAt = Store.Now(),
                        status = "pending",
                    };
                    pane.AddRaw(todo);
                    matchedShown.Add("todo:" + captured.id);
                    item.Text = "☑ " + captured.title + " → 已加入待办" + (nItems > 0 ? "（含" + nItems + "项清单）" : "");
                    item.Opacity = 0.6;
                    shell.Toast("「" + captured.title + "」已加入待办，去设提醒时间");
                    shell.TodoInput.Clear();
                    var tm = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2500) };
                    tm.Tick += (s2, e2) => { tm.Stop(); item.Visibility = Visibility.Collapsed; };
                    tm.Start();
                };
                sp.Children.Add(item);
            }
            suggestBar.Child = sp;
            suggestBar.Visibility = Visibility.Visible;
        }

        // ---- rule manager window ----
        TextBox ruleTitle, ruleKeywords, ruleItems;
        Button btnRuleAdd;
        string editingRuleId;

        public void OpenManager()
        {
            rules = LoadRules();
            editingRuleId = null;
            var win = new Window
            {
                Title = "提醒规则",
                SizeToContent = SizeToContent.Height,
                Width = 400,
                MaxHeight = 520,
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

            WinGate.Register("rules", win);            var root = new StackPanel { Margin = new Thickness(14) };

            root.Children.Add(new TextBlock
            {
                Text = "① 输入待办时出现触发词 → 浮出建议 → 点击变成待办；② 提醒时间在待办里点「+ 设提醒」；③ 点已有规则可修改。",
                Foreground = Theme.FgDimBrush,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
            });

            var ruleList = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            Action renderRules = null;
            renderRules = () =>
            {
                ruleList.Children.Clear();
                rules = LoadRules();
                if (rules.Count == 0)
                {
                    ruleList.Children.Add(new TextBlock
                    {
                        Text = "还没有规则，在下面添加一条试试",
                        Foreground = Theme.FgDimBrush,
                        FontSize = 12,
                        Margin = new Thickness(2, 4, 0, 4),
                    });
                }
                foreach (var r in rules)
                {
                    var li = new Border
                    {
                        CornerRadius = new CornerRadius(8),
                        Background = Theme.CardBrush,
                        Padding = new Thickness(8, 5, 8, 5),
                        Margin = new Thickness(0, 2, 0, 2),
                        Cursor = Cursors.Hand,
                    };
                    var row = new DockPanel { LastChildFill = true };
                    var rk = new TextBlock
                    {
                        Text = r.title + "   " + string.Join(" / ", r.keywords ?? new string[0])
                            + ((r.items != null && r.items.Length > 0) ? "（连带 " + r.items.Length + " 项）" : ""),
                        Foreground = Theme.FgBrush,
                        FontSize = 12,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                    };
                    var del = new TextBlock
                    {
                        Text = "✕",
                        Foreground = Theme.FgDimBrush,
                        FontSize = 12,
                        Margin = new Thickness(8, 0, 0, 0),
                        Cursor = Cursors.Hand,
                        ToolTip = "删除这条规则",
                    };
                    var cap = r;
                    del.MouseLeftButtonDown += (s, e) =>
                    {
                        rules.Remove(cap);
                        Store.Write("rules.json", rules);
                        renderRules();
                    };
                    DockPanel.SetDock(del, Dock.Right);
                    row.Children.Add(del);
                    row.Children.Add(rk);
                    li.Child = row;
                    li.MouseLeftButtonDown += (s, e) =>
                    {
                        editingRuleId = cap.id;
                        ruleTitle.Text = cap.title;
                        ruleKeywords.Text = string.Join(",", cap.keywords ?? new string[0]);
                        ruleItems.Text = string.Join(Environment.NewLine, cap.items ?? new string[0]);
                        btnRuleAdd.Content = "💾 保存修改";
                        shell.Toast("已载入「" + cap.title + "」，改完点保存");
                    };
                    ruleList.Children.Add(li);
                }
            };
            renderRules();
            root.Children.Add(ruleList);

            ruleTitle = new TextBox
            {
                FontSize = 12.5,
                Foreground = Theme.FgBrush,
                CaretBrush = Theme.FgBrush,
                Background = Theme.CardBrush,
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 127, 184, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 6),
            };
            root.Children.Add(ruleTitle);

            ruleKeywords = new TextBox
            {
                FontSize = 12.5,
                Foreground = Theme.FgBrush,
                CaretBrush = Theme.FgBrush,
                Background = Theme.CardBrush,
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 127, 184, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 6),
            };
            root.Children.Add(ruleKeywords);

            ruleItems = new TextBox
            {
                FontSize = 12,
                Foreground = Theme.FgBrush,
                CaretBrush = Theme.FgBrush,
                Background = Theme.CardBrush,
                BorderBrush = new SolidColorBrush(Color.FromArgb(70, 127, 184, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 0, 0, 8),
                Height = 90,
                AcceptsReturn = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                TextWrapping = TextWrapping.Wrap,
            };
            root.Children.Add(ruleItems);

            btnRuleAdd = new Button
            {
                Content = "＋ 添加规则",
                FontSize = 12.5,
                Padding = new Thickness(14, 7, 14, 7),
                Background = Theme.AccentBrush,
                Foreground = Brushes.White,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                HorizontalAlignment = HorizontalAlignment.Left,
            };
            btnRuleAdd.Click += (s, e) =>
            {
                var title = ruleTitle.Text.Trim();
                var kws = ruleKeywords.Text.Split(new[] { ',', '，' }, StringSplitOptions.RemoveEmptyEntries);
                if (title.Length == 0 || kws.Length == 0) { shell.Toast("事项名和至少一个触发词都要填"); return; }
                var items = ruleItems.Text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var cleaned = new List<string>();
                foreach (var it in items) cleaned.Add(it.Trim());
                Rule rule;
                if (editingRuleId != null)
                {
                    rule = rules.Find(r => r.id == editingRuleId);
                    if (rule == null) rule = new Rule { id = editingRuleId, enabled = true };
                    rule.title = title; rule.keywords = kws; rule.items = cleaned.ToArray();
                }
                else
                {
                    rule = new Rule { id = "r" + Store.Now().ToString("x"), title = title, keywords = kws, items = cleaned.ToArray(), enabled = true };
                    rules.Add(rule);
                }
                Store.Write("rules.json", rules);
                ruleTitle.Text = ""; ruleKeywords.Text = ""; ruleItems.Text = "";
                editingRuleId = null;
                btnRuleAdd.Content = "＋ 添加规则";
                renderRules();
                shell.Toast("规则「" + title + "」已保存");
            };
            root.Children.Add(btnRuleAdd);

            var hint = new TextBlock
            {
                Text = "点上方已有规则可修改；清单每行一项，想写多长写多长",
                Foreground = Theme.FgDimBrush,
                FontSize = 11,
                Margin = new Thickness(0, 8, 0, 0),
            };
            root.Children.Add(hint);

            var scroll = new ScrollViewer { MaxHeight = 420, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
            win.Content = scroll;
            win.Show();
        }
    }

    // minimal attached-property placeholder so ruleTitle keeps a hint API without extra deps
    public static class TextBoxHelper
    {
        public static readonly DependencyProperty PlaceholderProperty =
            DependencyProperty.RegisterAttached("Placeholder", typeof(string), typeof(TextBoxHelper), new PropertyMetadata(""));
        public static void SetPlaceholder(DependencyObject o, string v) { o.SetValue(PlaceholderProperty, v); }
        public static string GetPlaceholder(DependencyObject o) { return (string)o.GetValue(PlaceholderProperty); }
    }
}
