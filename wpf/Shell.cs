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
        public StackPanel HiddenListPane;  // 2026-12-17: hidden (collapsed) pending items
        public TextBlock DoneHead;
        public TextBlock HiddenHead;       // 2026-12-17: "🙈 已隐藏 (N)" collapse header
        public Button WeekBar;
        public Button BtnTrash;
        public Button BtnMode, BtnRules, BtnSettings;
        public Border TitleBarWrap;    // title bar host (opacity target)
        public Button GearBtn;         // wallpaper gear (collapsed since 2026-12-16: deskmode=todos+input only)
        public Grid GripGrid;          // resize grip (opacity target)
        public Border Root;
        public Border ToastHost;
        public TextBlock ToastText;
        public TodoPane Pane;
        public WallpaperMode Wall;
        public RulesPane Rules;
        System.Windows.Threading.DispatcherTimer toastTimer;

        // open a dialog right beside the memo window (user 2026-12-12: not screen center).
        // Uses PointFromScreen so it never depends on shell.Left (NaN-safe, DPI-safe).
        public void PlaceBeside(Window w)
        {
            try
            {
                var p = PointFromScreen(new Point(0, 0));   // screen origin in this window's DIP space
                double sx = -p.X, sy = -p.Y;                // memo top-left in screen DIP coords
                var wa = SystemParameters.WorkArea;
                double x = sx + ActualWidth + 8;            // prefer the right side
                if (x + w.Width > wa.Right) x = sx - w.Width - 8;   // flip to the left
                if (x < wa.Left) x = wa.Left + 8;
                double y = sy;
                if (y + w.ActualHeight > wa.Bottom) y = wa.Bottom - w.ActualHeight - 8;
                if (y < wa.Top) y = wa.Top + 8;
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = x; w.Top = y;
            }
            catch { }
        }


        System.Windows.Threading.DispatcherTimer scaleT;   // font-slider debounce (ApplyUiScale)

        public void ApplyUiScale(double v)
        {
            Ui.V = Math.Max(0.85, Math.Min(1.3, v));
            // debounce: the slider fires dozens of ValueChanged during a drag; rebuild once it settles
            if (scaleT == null)
            {
                scaleT = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
                scaleT.Tick += (s3, e3) =>
                {
                    scaleT.Stop();
                    try
                    {
                        var st = Store.Read<Settings>("settings.json", new Settings());
                        st.uiScale = Ui.V;
                        Store.Write("settings.json", st);
                    }
                    catch { }
                    RebuildUi();
                    Toast("字体大小 " + Math.Round(Ui.V * 100) + "%");
                };
            }
            scaleT.Stop();
            scaleT.Start();
        }

        // rebuild the whole visual tree with the current skin (wallpaper <-> normal)
        public void RebuildUi()
        {
            // keep window position/size; drop all children and rebuild
            Content = null;
            Root = null;
            try
            {
                var st0 = Store.Read<Settings>("settings.json", new Settings());
                Ui.V = st0 != null && st0.uiScale > 0 ? st0.uiScale : 1;
            }
            catch { }
            BuildUi();
            if (Pane != null) Pane.RebindInputs();   // re-attach input handlers to the new controls
            if (Rules != null) Rules.Rebind();       // same family: re-hook TodoInput/BtnRules + suggest bar
            Pane.Reload(true);   // force: fresh empty panes must be refilled even if data unchanged (P8)
        }

        public Shell()
        {
            SetValue(System.Windows.Media.TextOptions.TextFormattingModeProperty, TextFormattingMode.Display);
            SetValue(System.Windows.Media.TextOptions.TextRenderingModeProperty, TextRenderingMode.ClearType);
            Title = "桌面备忘录";
            Width = 400; Height = 580;   // panel 380x560 + 10px shadow margin on each side
            MinWidth = 320; MinHeight = 400;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanResize;
            // borderless + resizable: 6px invisible resize band around the window
            var chrome = new System.Windows.Shell.WindowChrome
            {
                ResizeBorderThickness = new Thickness(10),
                CaptionHeight = 0,          // keep DragMove handling ours
                GlassFrameThickness = new Thickness(0),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false,
            };
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, chrome);
            // restore remembered normal-mode window rect (user resizable now, so remember it)
            var stR = Store.Read<Settings>("settings.json", new Settings());
            bool restored = false;
            if (stR != null && stR.winRect != null && stR.winRect.Length == 4)
            {
                double wx = stR.winRect[0], wy = stR.winRect[1], ww = stR.winRect[2], wh = stR.winRect[3];
                if (ww >= 320 && wh >= 400 && wx > -400 && wy > -400)
                {
                    Left = wx; Top = wy; Width = ww; Height = wh;
                    restored = true;
                }
            }
            if (!restored)
            {
                Left = SystemParameters.WorkArea.Width - 430;
                Top = SystemParameters.WorkArea.Height - 640;
            }
            // restore user opacity (2026-12-16: per-element fades, see ApplyOpacity)
            if (stR != null && stR.opacity > 0)
                Skin.UserOpacity = Math.Max(0.5, Math.Min(1.0, stR.opacity));
            BuildUi();
            // drag by any non-interactive area of the title bar
            MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed && Wall.Mode != "wallpaper") try { DragMove(); } catch { } };  // pinned = not draggable
            Deactivated += (s, e) => { };

            // remember window rect on move/resize (throttled), and on close
            System.Windows.Threading.DispatcherTimer saveT = null;
            Action scheduleSave = () =>
            {
                if (saveT == null)
                {
                    saveT = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
                    saveT.Tick += (s3, e3) =>
                    {
                        saveT.Stop();
                        try
                        {
                            var st = Store.Read<Settings>("settings.json", new Settings());
                            st.winRect = new double[] { Left, Top, ActualWidth, ActualHeight };
                            Store.Write("settings.json", st);
                        }
                        catch { }
                    };
                }
                saveT.Stop();
                saveT.Start();
            };
            LocationChanged += (s2, e2) => { if (Wall.Mode != "wallpaper" && WindowState == WindowState.Normal) scheduleSave(); };
            SizeChanged += (s2, e2) => { if (Wall.Mode != "wallpaper" && WindowState == WindowState.Normal) scheduleSave(); };
            Closing += (s2, e2) =>
            {
                if (Wall.Mode != "wallpaper" && WindowState == WindowState.Normal)
                {
                    try
                    {
                        var st = Store.Read<Settings>("settings.json", new Settings());
                        st.winRect = new double[] { Left, Top, ActualWidth, ActualHeight };
                        Store.Write("settings.json", st);
                    }
                    catch { }
                }
            };

            Pane = new TodoPane(this);
            RemindEditor.Init(this, Pane);
            Rules = new RulesPane(this, Pane);
            new ReminderScanner(this, Pane);   // starts its own 15s DispatcherTimer
            Wall = new WallpaperMode(this);
            var tray = new TrayService(this);
            Store.DailyBackup();
            Pane.Reload();
            Loaded += (s, e) => { TodoInput.Focus(); };
            if (Store.Recovery.Count > 0)
                Toast("检测到数据文件异常，已自动从备份恢复", 6000);
            toastTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2600) };
            toastTimer.Tick += (s, e) => { toastTimer.Stop(); ToastHost.Visibility = Visibility.Collapsed; };
            // silent reconcile every 10s (port of renderer.js: catch all missed-refresh paths)
            var reconcile = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            reconcile.Tick += (s, e) => { try { Pane.Reload(); } catch { } };
            reconcile.Start();
        }

        // 2026-12-16 user: per-element opacity. General areas follow the slider 1:1;
        // the todo list + input box are the KEY surfaces and sit at half the transparency
        // (Skin.KeyOpacity) so they never get too faint — text inside inherits the same.
        public void ApplyOpacity()
        {
            double v = Skin.UserOpacity, kv = Skin.KeyOpacity;
            if (Root != null) { Root.Background = Skin.PanelBg; Root.BorderBrush = Skin.PanelBorder; }
            if (TitleBarWrap != null) TitleBarWrap.Opacity = v;
            if (SearchBox != null) SearchBox.Opacity = v;
            if (WeekBar != null) WeekBar.Opacity = v;
            if (BtnTrash != null) BtnTrash.Opacity = v;
            if (DoneHead != null) DoneHead.Opacity = v;
            if (DoneListPane != null) DoneListPane.Opacity = v;
            if (GearBtn != null) GearBtn.Opacity = v;
            if (GripGrid != null) GripGrid.Opacity = v;
            if (TodoInput != null) TodoInput.Opacity = kv;
            if (TodoListPane != null) TodoListPane.Opacity = kv;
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
                Background = Skin.PanelBg,
                BorderBrush = Skin.PanelBorder,
                BorderThickness = Skin.ShowChrome ? new Thickness(1) : new Thickness(0),
            };
            // window drop shadow (CSS: box-shadow 0 8px 40px rgba(0,0,0,.45)):
            // outer transparent shell reserves room around the panel for the shadow to render
            if (Skin.PanelShadow)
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
                Background = Skin.TitleBg,
                BorderThickness = Skin.ShowChrome ? new Thickness(0, 0, 0, 1) : new Thickness(0),
                BorderBrush = Skin.TitleDivider,
                CornerRadius = new CornerRadius(14, 14, 0, 0),
            };
            var tb = new Grid { Margin = new Thickness(14, 0, 8, 0) };
            tb.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            tb.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetRow(tb, 0);

            var tbLeft = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            tbLeft.Children.Add(new TextBlock
            {
                Text = "桌面备忘录",
                Foreground = Theme.FgBrush,
                FontSize = Ui.S(12.5),
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0),
            });
            // 功能岛: three vector-icon buttons inside one rounded container (CSS pill cluster)
            var island = new Border
            {
                CornerRadius = new CornerRadius(9),
                Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                Padding = new Thickness(3, 2, 3, 2),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var islandRow = new StackPanel { Orientation = Orientation.Horizontal };
            BtnMode = IconBtn(Icons.Make("pin", Theme.FgDim), "贴壁纸模式（点切换）");
            System.Windows.Automation.AutomationProperties.SetName(BtnMode, "模式切换");
            BtnMode.Click += (s, e) => { if (Wall != null) Wall.Toggle(); };   // inside BuildUi: survives skin rebuilds
            BtnRules = IconBtn(Icons.Make("bolt", Theme.FgDim), "提醒规则");
            System.Windows.Automation.AutomationProperties.SetName(BtnRules, "提醒规则");
            BtnSettings = IconBtn(Icons.Make("gear", Theme.FgDim), "设置");
            System.Windows.Automation.AutomationProperties.SetName(BtnSettings, "设置");
            // bindings INSIDE BuildUi: RebuildUi recreates buttons, constructor-time
            // handlers would be lost after every skin switch (same bug as BtnMode)
            BtnSettings.Click += (s2, e2) => SettingsWindow.Open(this);
            islandRow.Children.Add(BtnMode);
            islandRow.Children.Add(BtnRules);
            islandRow.Children.Add(BtnSettings);
            island.Child = islandRow;
            tbLeft.Children.Add(island);
            Grid.SetColumn(tbLeft, 0);
            tb.Children.Add(tbLeft);

            var tbRight = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var btnMin = TbBtn("—", "最小化");
            var btnClose = TbBtn("✕", "收起（到托盘）");   // ✕ hides to tray; 退出 lives in the tray menu
            btnMin.Click += (s, e) => WindowState = WindowState.Minimized;
            btnClose.Click += (s, e) => Close();
            tbRight.Children.Add(btnMin);
            tbRight.Children.Add(btnClose);
            Grid.SetColumn(tbRight, 1);
            tb.Children.Add(tbRight);

            // P9 follow-up: wallpaper mode keeps ONE quiet control — a gear opening
            // 规则/切回普通/收起. Normal mode hides it — the island carries everything.
            // 2026-12-12 user: wallpaper mode needs no drag-resize and no settings entry;
            // test-reminder entry dropped everywhere (real reminders still come via Remind.cs).
            var gearBtn = IconBtn(Icons.Make("gear", Theme.FgDim, 15), "规则 / 切回普通窗口");
            gearBtn.Click += (s, e) =>
            {
                var cm = new ContextMenu();
                var miRules = new MenuItem { Header = "提醒规则" };
                miRules.Click += (s2, e2) => { try { Rules.OpenManager(); } catch { } };
                cm.Items.Add(miRules);
                var miMode = new MenuItem { Header = "切回普通窗口" };
                miMode.Click += (s2, e2) => { if (Wall != null) Wall.Toggle(); };
                cm.Items.Add(miMode);
                var miHide = new MenuItem { Header = "收起（托盘图标仍在）" };
                miHide.Click += (s2, e2) => Hide();
                cm.Items.Add(miHide);
                cm.PlacementTarget = gearBtn;
                cm.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                cm.IsOpen = true;
            };
            gearBtn.Visibility = Skin.IsWallpaper ? Visibility.Visible : Visibility.Collapsed;
            GearBtn = gearBtn;
            Grid.SetColumn(gearBtn, 1);
            tb.Children.Add(gearBtn);
            tbWrap.Child = tb;
            TitleBarWrap = tbWrap;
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
                FontSize = Ui.S(12),
                Foreground = Theme.FgBrush,
                CaretBrush = Theme.FgBrush,
                Background = Skin.InputFill,
                BorderBrush = Skin.InputLine,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(0, 8, 0, 6),
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            StyleInput(SearchBox, "搜索待办…");
            side.Children.Add(SearchBox);

            TodoInput = new TextBox
            {
                FontSize = Ui.S(13),
                Foreground = Theme.FgBrush,
                CaretBrush = Theme.FgBrush,
                Background = Skin.InputFill,
                BorderBrush = Skin.InputLine,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(9, 8, 9, 8),
                Margin = new Thickness(0, 0, 0, 6),
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            StyleInput(TodoInput, "输入待办，回车添加（试：明天 15:00 交周报）");
            side.Children.Add(TodoInput);
            // wallpaper mode = todo-only: stat/recycle bars hide (menu/tip in Skin block below)

            WeekBar = InfoBar(Icons.Make("chart", Theme.Accent), "本周统计", "点开看本周小结");
            WeekBar.HorizontalAlignment = HorizontalAlignment.Stretch;
            System.Windows.Automation.AutomationProperties.SetName(WeekBar, "本周统计");
            WeekBar.Click += (s, e) => WeekStats.Open(this, Store.Read<List<Todo>>("todos.json", new List<Todo>()));
            side.Children.Add(WeekBar);

            BtnTrash = InfoBar(Icons.Make("trash", Theme.FgDim), "回收站", "30 天内可找回");
            BtnTrash.HorizontalAlignment = HorizontalAlignment.Stretch;
            System.Windows.Automation.AutomationProperties.SetName(BtnTrash, "回收站");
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
                FontSize = Ui.S(11),
                Margin = new Thickness(4, 8, 0, 4),
                // 2026-12-17 click-reliability hardening: Transparent background =
                // deterministic click box for the collapse toggle (OnDoneHead).
                Background = Brushes.Transparent,
            };
            HiddenHead = new TextBlock
            {
                Text = "🙈 已隐藏 (0) ▸",
                Foreground = Theme.FgDimBrush,
                FontSize = Ui.S(11),
                Margin = new Thickness(4, 8, 0, 4),
                Background = Brushes.Transparent,
                Visibility = Visibility.Collapsed,   // Render shows it when count > 0
            };
            HiddenListPane = new StackPanel { Visibility = Visibility.Collapsed };
            listHost.Children.Add(TodoListPane);
            listHost.Children.Add(HiddenHead);
            listHost.Children.Add(HiddenListPane);
            listHost.Children.Add(DoneHead);
            listHost.Children.Add(DoneListPane);
            scroll.Content = listHost;
            side.Children.Add(scroll);

            // ---- wallpaper mode = todo-only (2026-12-12 + tightened 2026-12-16) ----
            // everything except the input box and the pending list is hidden — search,
            // done section, title strip and the P9 gear escape included. Escape routes:
            // Alt+N (restore normal window) and the tray menu.
            if (Skin.IsWallpaper)
            {
                tbLeft.Visibility = Visibility.Collapsed;
                island.Visibility = Visibility.Collapsed;
                WeekBar.Visibility = Visibility.Collapsed;
                BtnTrash.Visibility = Visibility.Collapsed;
                tbRight.Visibility = Visibility.Collapsed;
                SearchBox.Visibility = Visibility.Collapsed;
                DoneHead.Visibility = Visibility.Collapsed;
                HiddenHead.Visibility = Visibility.Collapsed;      // wall = todo-only;
                HiddenListPane.Visibility = Visibility.Collapsed;  // hidden todos still remind
                tbWrap.Visibility = Visibility.Collapsed;   // title strip + gear escape included
                grid.RowDefinitions[0].Height = new GridLength(0);
                // same readability glow as the todo cards (2026-12-16)
                TodoInput.Effect = new System.Windows.Media.Effects.DropShadowEffect
                {
                    BlurRadius = 7, ShadowDepth = 0, Opacity = 0.55,
                    Color = Skin.Current == "wp-light" ? Colors.White : Colors.Black,
                };
            }

            // ---- visible resize grip at the bottom-right corner (P11: enlarged 16->24 so
            // remote-desktop users can actually grab it; drag band alone wasn't reachable) ----
            var gripGrid = new Grid
            {
                Width = 24, Height = 24,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Bottom,
                Cursor = Cursors.SizeNWSE,
                IsHitTestVisible = true,
                Background = Brushes.Transparent,
            };
            for (int gi = 0; gi < 3; gi++)
            {
                var dotRow = new Border
                {
                    Height = 2,
                    Margin = new Thickness(4, 0, 4, 4 + gi * 6),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    CornerRadius = new CornerRadius(1),
                    Background = new SolidColorBrush(Color.FromArgb(150, 235, 240, 248)),
                    IsHitTestVisible = false,
                };
                gripGrid.Children.Add(dotRow);
            }
            // P11 round 2: manual drag-resize from the grip — the WindowChrome 10px invisible
            // band never worked for the WorkerW-embedded wallpaper window (and is fiddly
            // under remote desktop); direct mouse tracking on the 24px grip works everywhere
            gripGrid.Tag = "interactive";   // wallpaper click-through must not swallow the grip
            // 2026-12-12 user: wallpaper mode is fixed-size — no drag-resize grip there
            gripGrid.Visibility = Skin.IsWallpaper ? Visibility.Collapsed : Visibility.Visible;
            bool gripDrag = false;
            double gw0 = 0, gh0 = 0;
            Point gp0 = new Point(0, 0);
            gripGrid.MouseLeftButtonDown += (s, e) =>
            {
                gripDrag = true;
                gw0 = ActualWidth; gh0 = ActualHeight;
                gp0 = PointToScreen(e.GetPosition(this));
                gripGrid.CaptureMouse();
                e.Handled = true;
            };
            gripGrid.MouseMove += (s, e) =>
            {
                if (!gripDrag) return;
                var p = PointToScreen(e.GetPosition(this));
                double dpi = 1.0;
                var src = PresentationSource.FromVisual(this);
                if (src != null && src.CompositionTarget != null) dpi = src.CompositionTarget.TransformToDevice.M11;
                if (dpi <= 0) dpi = 1.0;
                double nw = Math.Max(MinWidth, gw0 + (p.X - gp0.X) / dpi);
                double nh = Math.Max(MinHeight, gh0 + (p.Y - gp0.Y) / dpi);
                Width = Math.Min(nw, SystemParameters.WorkArea.Width - 10);
                Height = Math.Min(nh, SystemParameters.WorkArea.Height - 10);
            };
            gripGrid.MouseLeftButtonUp += (s, e) =>
            {
                if (!gripDrag) return;
                gripDrag = false;
                gripGrid.ReleaseMouseCapture();
                try
                {
                    var st = Store.Read<Settings>("settings.json", new Settings());
                    st.winRect = new double[] { Left, Top, ActualWidth, ActualHeight };
                    Store.Write("settings.json", st);
                }
                catch { }
                e.Handled = true;
            };
            outer.Children.Add(gripGrid);
            GripGrid = gripGrid;
            ApplyOpacity();   // single source: per-element opacity for the freshly built tree
        }

        // bottom overlay toast (created before the main grid so it can overlay it)
        void BuildToast()
        {
            ToastText = new TextBlock
            {
                Foreground = Theme.FgBrush,
                FontSize = Ui.S(11.5),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 320,
            };
            ToastHost = new Border
            {
                CornerRadius = new CornerRadius(10),
                Background = Skin.IsWallpaper ? (Brush)new SolidColorBrush(Color.FromArgb(200, 20, 26, 36)) : (Brush)new SolidColorBrush(Color.FromArgb(235, 20, 26, 36)),   // CSS #toast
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

        // icon button (vector glyph, hover brightens) - used in the title bar island
        Button IconBtn(FrameworkElement glyph, string tip)
        {
            var b = new Button
            {
                Content = glyph,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Padding = new Thickness(4, 3, 4, 3),
                Margin = new Thickness(1, 0, 1, 0),
                Cursor = Cursors.Hand,
                ToolTip = tip,
            };
            var tpl = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(7));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            content.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            border.AppendChild(content);
            tpl.VisualTree = border;
            var trig = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            trig.Setters.Add(new Setter(Border.BackgroundProperty, Theme.CardHotBrush, "bd"));
            tpl.Triggers.Add(trig);
            b.Template = tpl;
            return b;
        }

        // full-width subtle info bar (week stats / trash row) - light tint, no border
        Button InfoBar(FrameworkElement glyph, string text, string tip)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(glyph);
            var tb = new TextBlock
            {
                Text = text, Foreground = Theme.FgBrush, FontSize = Ui.S(11.5),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0),
            };
            row.Children.Add(tb);
            var b = new Button
            {
                Content = row,
                Background = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 0, 0, 6),
                Cursor = Cursors.Hand,
                ToolTip = tip,
                HorizontalContentAlignment = HorizontalAlignment.Left,
            };
            var tpl = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.Name = "bd";
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
            border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Button.BackgroundProperty));
            border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Button.PaddingProperty));
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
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
                Content = new TextBlock { Text = text, Foreground = Theme.FgBrush, FontSize = Ui.S(12) },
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

}
