// Shell: frameless dark rounded main window - layout mirrors the Electron edition
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace WallpaperMemo
{
    public class Shell : Window
    {
        public TextBox SearchBox;
        public TextBox TodoInput;
        public StackPanel TodoListPane;    // pending items
        public StackPanel DoneListPane;    // done items
        public TextBlock DoneHead;
        public Button WeekBar;
        public Button BtnTrash;
        public Button BtnMode, BtnRules, BtnSettings;
        public Border Root;
        public Border ToastHost;
        public TextBlock ToastText;
        public TodoPane Pane;
        public WallpaperMode Wall;
        System.Windows.Threading.DispatcherTimer toastTimer;

        public Shell()
        {
            Title = "桌面备忘录";
            Width = 400; Height = 580;   // panel 380x560 + 10px shadow margin on each side
            MinWidth = 320; MinHeight = 400;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Left = SystemParameters.WorkArea.Width - 430;
            Top = SystemParameters.WorkArea.Height - 640;
            BuildUi();
            // drag by any non-interactive area of the title bar
            MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { } };
            Deactivated += (s, e) => { };

            Pane = new TodoPane(this);
            RemindEditor.Init(this, Pane);
            new RulesPane(this, Pane);
            new ReminderScanner(this, Pane);   // starts its own 15s DispatcherTimer
            Wall = new WallpaperMode(this);
            var tray = new TrayService(this);
            Store.DailyBackup();
            Pane.Reload();
            Loaded += (s, e) => { TodoInput.Focus(); };
            BtnSettings.Click += (s, e) => SettingsWindow.Open(this);
            if (Store.Recovery.Count > 0)
                Toast("检测到数据文件异常，已自动从备份恢复", 6000);
            toastTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
            toastTimer.Tick += (s, e) => { toastTimer.Stop(); ToastHost.Visibility = Visibility.Collapsed; };
            // silent reconcile every 10s (port of renderer.js: catch all missed-refresh paths)
            var reconcile = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            reconcile.Tick += (s, e) => { try { Pane.Reload(); } catch { } };
            reconcile.Start();
        }

        // Alt+N in wallpaper mode: mini = search/week/trash/done hidden, keep input + pending list
        bool miniMode;
        public void ToggleMini()
        {
            miniMode = !miniMode;
            var vis = miniMode ? Visibility.Collapsed : Visibility.Visible;
            SearchBox.Visibility = vis;
            WeekBar.Visibility = vis;
            BtnTrash.Visibility = vis;
            DoneHead.Visibility = vis;
            if (DoneListPane.Visibility == Visibility.Collapsed) DoneListPane.Visibility = vis;
            Toast(miniMode ? "已收起，只显示待办（Alt+N 展开）" : "完整功能已展开（Alt+N 收起）");
        }

        public static string DataLogDir()
        {
            var d = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
            if (!System.IO.Directory.Exists(d)) System.IO.Directory.CreateDirectory(d);
            return d;
        }

        public void Toast(string msg, int ms = 2600)
        {
            ToastText.Text = msg;
            ToastHost.Visibility = Visibility.Visible;
            ToastHost.Tag = 1;
            toastTimer.Stop();
            toastTimer.Interval = TimeSpan.FromMilliseconds(ms);
            toastTimer.Start();
        }

        void BuildUi()
        {
            Root = new Border
            {
                CornerRadius = new CornerRadius(14),
                Background = Theme.BgBrush,
                BorderBrush = Theme.LineMedBrush,
                BorderThickness = new Thickness(1),
            };
            // window drop shadow (CSS: box-shadow 0 8px 40px rgba(0,0,0,.45)):
            // outer transparent shell reserves room around the panel for the shadow to render
            Root.Effect = new DropShadowEffect
            {
                BlurRadius = 26, ShadowDepth = 5, Direction = 270,
                Opacity = 0.5, Color = Colors.Black,
            };
            var outer = new Grid { Margin = new Thickness(10) };
            outer.Children.Add(Root);
            Content = outer;
            BuildToast();

            var grid = new Grid();
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(44) });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            // layered: main grid + toast overlay
            var layered = new Grid();
            layered.Children.Add(grid);
            layered.Children.Add(ToastHost);
            Root.Child = layered;

            // ---- title bar (CSS: bg2 + 1px bottom divider) ----
            var tbWrap = new Border
            {
                Background = Theme.Bg2Brush,
                BorderThickness = new Thickness(0, 0, 0, 1),
                BorderBrush = Theme.LineSoftBrush,
                CornerRadius = new CornerRadius(14, 14, 0, 0),
            };
            var tb = new Grid { Margin = new Thickness(14, 0, 8, 0) };
            tb.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tb.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetRow(tb, 0);

            var tbLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            tbLeft.Children.Add(new TextBlock
            {
                Text = "📋 桌面备忘录",
                Foreground = Theme.FgBrush,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
            });
            BtnMode = PillBtn("📌", "贴壁纸模式（点切换）");
            BtnRules = PillBtn("⚡", "提醒规则");
            BtnSettings = PillBtn("⚙", "设置");
            tbLeft.Children.Add(BtnMode);
            tbLeft.Children.Add(BtnRules);
            tbLeft.Children.Add(BtnSettings);
            Grid.SetColumn(tbLeft, 0);
            tb.Children.Add(tbLeft);

            var tbRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var btnMin = TbBtn("—", "最小化");
            var btnClose = TbBtn("✕", "退出");
            btnMin.Click += (s, e) => WindowState = WindowState.Minimized;
            btnClose.Click += (s, e) => Close();
            tbRight.Children.Add(btnMin);
            tbRight.Children.Add(btnClose);
            Grid.SetColumn(tbRight, 1);
            tb.Children.Add(tbRight);
            tbWrap.Child = tb;
            Grid.SetRow(tbWrap, 0);
            grid.Children.Add(tbWrap);

            // ---- main area ----
            var main = new Grid { Margin = new Thickness(10, 2, 10, 10) };
            Grid.SetRow(main, 1);
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.Children.Add(main);

            var side = new StackPanel();
            Grid.SetColumn(side, 0);
            main.Children.Add(side);

            SearchBox = new TextBox
            {
                Style = null,
                FontSize = 12,
                Foreground = Theme.FgBrush,
                CaretBrush = Theme.FgBrush,
                Background = new SolidColorBrush(Color.FromArgb(38, 0, 0, 0)),   // rgba(0,0,0,.15)
                BorderBrush = Theme.LineMedBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(0, 8, 0, 6),
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            StyleInput(SearchBox, "搜索待办…");
            side.Children.Add(SearchBox);

            TodoInput = new TextBox
            {
                FontSize = 13,
                Foreground = Theme.FgBrush,
                CaretBrush = Theme.FgBrush,
                Background = new SolidColorBrush(Color.FromArgb(38, 0, 0, 0)),
                BorderBrush = Theme.LineMedBrush,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 8, 9, 8),
                Margin = new Thickness(0, 0, 0, 6),
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            StyleInput(TodoInput, "输入待办，回车添加（试：明天 15:00 交周报）");
            side.Children.Add(TodoInput);

            WeekBar = PillBtn("📊", "点开看本周小结");
            WeekBar.HorizontalAlignment = HorizontalAlignment.Stretch;
            WeekBar.HorizontalContentAlignment = HorizontalAlignment.Left;
            WeekBar.Margin = new Thickness(0, 0, 0, 6);
            WeekBar.Click += (s, e) => WeekStats.Open(this, Store.Read<List<Todo>>("todos.json", new List<Todo>()));
            side.Children.Add(WeekBar);

            BtnTrash = PillBtn("🗑 回收站", "30 天内可找回");
            BtnTrash.HorizontalAlignment = HorizontalAlignment.Stretch;
            BtnTrash.HorizontalContentAlignment = HorizontalAlignment.Left;
            BtnTrash.Margin = new Thickness(0, 0, 0, 6);
            BtnTrash.Click += (s, e) => Trash.Open(this, Pane);
            side.Children.Add(BtnTrash);

            var scroll = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            };
            var listHost = new StackPanel();
            TodoListPane = new StackPanel();
            DoneListPane = new StackPanel { Visibility = Visibility.Collapsed };
            DoneHead = new TextBlock
            {
                Text = "已完成 (0) ▸",
                Foreground = Theme.FgDimBrush,
                FontSize = 11,
                Margin = new Thickness(4, 8, 0, 4),
            };
            listHost.Children.Add(TodoListPane);
            listHost.Children.Add(DoneHead);
            listHost.Children.Add(DoneListPane);
            scroll.Content = listHost;
            side.Children.Add(scroll);
        }

        // bottom overlay toast (created before the main grid so it can overlay it)
        void BuildToast()
        {
            ToastText = new TextBlock
            {
                Foreground = Theme.FgBrush,
                FontSize = 11.5,
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 320,
            };
            ToastHost = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromArgb(235, 20, 26, 36)),   // CSS #toast
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 127, 184, 255)),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 9, 14, 9),
                Margin = new Thickness(12),
                VerticalAlignment = VerticalAlignment.Bottom,
                HorizontalAlignment = HorizontalAlignment.Center,
                Visibility = Visibility.Collapsed,
                Child = ToastText,
            };
            ToastHost.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 2, Opacity = 0.4 };
        }

        // rounded dark input (CSS: border rgba(255,255,255,.14), bg rgba(0,0,0,.15), radius 8,
        // focus -> accent border), shared by search + todo input
        void StyleInput(TextBox box, string placeholder)
        {
            var tpl = new ControlTemplate(typeof(TextBox));
            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(TextBox.BackgroundProperty));
            border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(TextBox.BorderBrushProperty));
            border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(TextBox.BorderThicknessProperty));
            var host = new FrameworkElementFactory(typeof(ScrollViewer));
            host.Name = "PART_ContentHost";
            host.SetValue(ScrollViewer.MarginProperty, new Thickness(0));
            // placeholder (CSS ::placeholder): dim text shown while the box is empty;
            // Border takes one child, so host + placeholder live in a Grid
            var ph = new FrameworkElementFactory(typeof(TextBlock));
            ph.Name = "ph";
            ph.SetValue(TextBlock.TextProperty, placeholder);
            ph.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromArgb(110, 232, 238, 247)));
            ph.SetValue(TextBlock.FontSizeProperty, 12.0);
            ph.SetValue(FrameworkElement.MarginProperty, new Thickness(11, 0, 4, 0));
            ph.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            ph.SetValue(FrameworkElement.IsHitTestVisibleProperty, false);
            var phTrig = new Trigger { Property = TextBox.TextProperty, Value = "" };
            phTrig.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "ph"));
            var phTrig2 = new Trigger { Property = TextBox.TextProperty, Value = null };
            phTrig2.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, "ph"));
            tpl.Triggers.Add(phTrig);
            tpl.Triggers.Add(phTrig2);
            var inner = new FrameworkElementFactory(typeof(Grid));
            inner.AppendChild(host);
            inner.AppendChild(ph);
            border.AppendChild(inner);
            tpl.VisualTree = border;
            var trig = new Trigger { Property = UIElement.IsKeyboardFocusWithinProperty, Value = true };
            trig.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(140, 127, 184, 255)), "bd"));
            tpl.Triggers.Add(trig);
            box.Template = tpl;
        }

        // small pill button used in the title bar / side actions
        Button PillBtn(string text, string tip)
        {
            var b = new Button
            {
                Content = new TextBlock { Text = text, Foreground = Theme.FgBrush, FontSize = 11.5 },
                Background = Theme.CardBrush,
                Foreground = Theme.FgBrush,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(8, 4, 8, 4),
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                ToolTip = tip,
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            var tpl = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            tpl.VisualTree = border;
            var trig = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trig.Setters.Add(new Setter(Border.BackgroundProperty, Theme.CardHotBrush, "bd"));
            tpl.Triggers.Add(trig);
            b.Template = tpl;
            return b;
        }

        // icon-ish title bar button
        Button TbBtn(string text, string tip)
        {
            var b = new Button
            {
                Content = new TextBlock { Text = text, Foreground = Theme.FgBrush, FontSize = 12 },
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Width = 28, Height = 26,
                Cursor = Cursors.Hand,
                ToolTip = tip,
            };
            var tpl = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            tpl.VisualTree = border;
            var trig = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trig.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromArgb(60, 220, 90, 90)), "bd"));
            tpl.Triggers.Add(trig);
            b.Template = tpl;
            return b;
        }
    }

    // interop helpers (single-instance signaling placeholder - Phase 7)
    public static class Native
    {
        public static void ShowExisting() { /* TODO Phase 7: broadcast to existing window */ }
    }
}
