// Tray (NotifyIcon), close-to-tray, autostart (HKCU Run key), settings window, backup export/import
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using WF = System.Windows.Forms;

namespace WallpaperMemo
{
    public class TrayService : IDisposable
    {
        readonly Shell shell;
        readonly WF.NotifyIcon icon;
        bool realExit;

        public TrayService(Shell shell)
        {
            this.shell = shell;
            icon = new WF.NotifyIcon
            {
                Text = "桌面备忘录",
                Visible = true,
            };
            try
            {
                var icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.ico");
                icon.Icon = File.Exists(icoPath)
                    ? new System.Drawing.Icon(icoPath)
                    : System.Drawing.SystemIcons.Application;
            }
            catch { icon.Icon = System.Drawing.SystemIcons.Application; }

            var menu = new WF.ContextMenuStrip();
            menu.Items.Add("打开备忘录", null, (s, e) => ShowMain());
            menu.Items.Add("切换 贴壁纸/普通 模式", null, (s, e) =>
            {
                try { shell.Wall.Toggle(); } catch (Exception err) { System.Windows.MessageBox.Show(err.Message); }
            });
            var petItem = new WF.ToolStripMenuItem("平时也显示猫爪（未实现，Phase 8）");
            petItem.Enabled = false;
            menu.Items.Add(petItem);
            menu.Items.Add("测试提醒", null, (s, e) =>
            {
                try { PetStage.Show(shell, "测试提醒", "这是一次测试，做完记得勾掉"); }
                catch { }
            });
            menu.Items.Add("设置", null, (s, e) =>
            {
                ShowMain();
                try { SettingsWindow.Open(shell); } catch { }
            });
            menu.Items.Add(new WF.ToolStripSeparator());
            menu.Items.Add("退出", null, (s, e) => { realExit = true; icon.Visible = false; shell.Close(); });
            icon.ContextMenuStrip = menu;
            icon.DoubleClick += (s, e) => ShowMain();

            // P10: tray badge — the icon carries the open-todo count (red corner dot),
            // tooltip reads it out; refreshed every 15s in step with the reminder scanner
            var badgeTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            badgeTimer.Tick += (s, e) => UpdateBadge();
            badgeTimer.Start();
            UpdateBadge();

            // close (✕) hides to tray instead of exiting - same as the Electron edition
            shell.Closing += (s, e) =>
            {
                if (!realExit) { e.Cancel = true; shell.Hide(); }
            };
        }

        public void ShowMain()
        {
            shell.Show();
            shell.WindowState = WindowState.Normal;
            shell.Activate();
        }

        // ---- P10 tray badge ----
        System.Drawing.Icon curIcon;   // last icon we handed to NotifyIcon (handle must be destroyed on replace)

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr h);

        void UpdateBadge()
        {
            try
            {
                var todos = Store.Read<List<Todo>>("todos.json", new List<Todo>());
                int open = 0;
                foreach (var t in todos) if (t.deletedAt == null && t.status != "done") open++;
                icon.Text = "桌面备忘录" + (open > 0 ? "（" + open + " 条待办）" : "");
                var ni = MakeBadgeIcon(open);
                if (ni != null)
                {
                    var old = curIcon;
                    icon.Icon = ni;
                    curIcon = ni;
                    if (old != null && old.Handle != IntPtr.Zero)
                    {
                        try { DestroyIcon(old.Handle); } catch { }
                        old.Dispose();
                    }
                }
            }
            catch { }
        }

        // draw icon.ico + a red corner dot with the count (GDI, system-drawing only)
        static System.Drawing.Icon MakeBadgeIcon(int count)
        {
            try
            {
                using (var bmp = new System.Drawing.Bitmap(32, 32))
                {
                    using (var g = System.Drawing.Graphics.FromImage(bmp))
                    {
                        g.Clear(System.Drawing.Color.Transparent);
                        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                        var icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "icon.ico");
                        if (File.Exists(icoPath))
                            using (var ic = new System.Drawing.Icon(icoPath, 32, 32))
                                g.DrawIcon(ic, new System.Drawing.Rectangle(0, 0, 32, 32));
                        if (count > 0)
                        {
                            string txt = count > 99 ? "99+" : count.ToString();
                            using (var f = new System.Drawing.Font("Segoe UI", count >= 10 ? 8.5f : 10f, System.Drawing.FontStyle.Bold))
                            using (var red = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(235, 214, 72, 62)))
                            using (var white = new System.Drawing.SolidBrush(System.Drawing.Color.White))
                            {
                                var sz = g.MeasureString(txt, f);
                                float bw = sz.Width + 3, bh = sz.Height;
                                var rect = new System.Drawing.RectangleF(32 - bw, 32 - bh, bw, bh);
                                g.FillEllipse(red, rect.X, rect.Y, rect.Width, rect.Height);
                                var sf = new System.Drawing.StringFormat
                                {
                                    Alignment = System.Drawing.StringAlignment.Center,
                                    LineAlignment = System.Drawing.StringAlignment.Center,
                                };
                                g.DrawString(txt, f, white, rect.X + rect.Width / 2f, rect.Y + rect.Height / 2f, sf);
                            }
                        }
                    }
                    return System.Drawing.Icon.FromHandle(bmp.GetHicon());
                }
            }
            catch { return null; }
        }

        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose();
        }
    }

    public static class Autostart
    {
        const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";
        const string ValueName = "WallpaperMemo";

        public static bool GetEnabled()
        {
            using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, false))
            {
                return k != null && k.GetValue(ValueName) != null;
            }
        }

        public static bool SetEnabled(bool on)
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return false;
                    if (on) k.SetValue(ValueName, "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\"");
                    else if (k.GetValue(ValueName) != null) k.DeleteValue(ValueName);
                    return true;
                }
            }
            catch { return false; }
        }
    }

    public static class SettingsWindow
    {
        public static void Open(Shell shell)
        {
            var win = new Window
            {
                Title = "设置",
                SizeToContent = SizeToContent.Height,
                Width = 400,
                WindowStartupLocation = WindowStartupLocation.Manual,
                Background = Theme.Bg2Brush,
                ResizeMode = ResizeMode.NoResize,
                WindowStyle = WindowStyle.ToolWindow,
            };

            // open right beside the memo window (not screen center), flip inside if out of bounds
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

            WinGate.Register("settings", win);            var root = new StackPanel { Margin = new Thickness(16) };

            // --- autostart ---
            var row1 = new DockPanel { Margin = new Thickness(0, 0, 0, 14), LastChildFill = false };
            var t1 = new StackPanel();
            t1.Children.Add(new TextBlock { Text = "开机自启", Foreground = Theme.FgBrush, FontSize = 13 });
            t1.Children.Add(new TextBlock { Text = "开机后自动运行，待办清单直接在桌面上", Foreground = Theme.FgDimBrush, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });
            var loginBtn = new Button
            {
                Padding = new Thickness(12, 5, 12, 5),
                Background = Theme.CardBrush,
                Foreground = Theme.FgBrush,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand,
                FontSize = 12,
            };
            Action syncLogin = () =>
            {
                bool on = Autostart.GetEnabled();
                loginBtn.Content = on ? "已开启" : "已关闭";
                loginBtn.Background = on ? Theme.Brush(Theme.Ok) : Theme.CardBrush;
            };
            loginBtn.Click += (s, e) =>
            {
                bool next = !(loginBtn.Content as string == "已开启");
                Autostart.SetEnabled(next);
                syncLogin();
                shell.Toast(next ? "已开启开机自启" : "已关闭开机自启");
            };
            syncLogin();
            DockPanel.SetDock(loginBtn, Dock.Right);
            row1.Children.Add(loginBtn);
            row1.Children.Add(t1);
            root.Children.Add(row1);

            // --- opacity ---
            var row2 = new DockPanel { Margin = new Thickness(0, 0, 0, 14), LastChildFill = false };
            var t2 = new StackPanel();
            t2.Children.Add(new TextBlock { Text = "窗口透明度", Foreground = Theme.FgBrush, FontSize = 13 });
            t2.Children.Add(new TextBlock { Text = "贴桌面时调低更融入壁纸", Foreground = Theme.FgDimBrush, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });
            var slider = new Slider
            {
                Minimum = 0.5, Maximum = 1, Value = shell.Opacity,
                Width = 120, VerticalAlignment = VerticalAlignment.Center,
            };
            slider.ValueChanged += (s, e) => { shell.Opacity = slider.Value; };
            slider.ValueChanged += (s, e) =>
            {
                var st = Store.Read<Settings>("settings.json", new Settings());
                st.opacity = slider.Value;
                Store.Write("settings.json", st);
            };
            DockPanel.SetDock(slider, Dock.Right);
            row2.Children.Add(slider);
            row2.Children.Add(t2);
            root.Children.Add(row2);

            // --- font size ---
            var rowFont = new DockPanel { Margin = new Thickness(0, 0, 0, 14), LastChildFill = false };
            var tFont = new StackPanel();
            tFont.Children.Add(new TextBlock { Text = "字体大小", Foreground = Theme.FgBrush, FontSize = 13 });
            tFont.Children.Add(new TextBlock { Text = "待办列表文字缩放", Foreground = Theme.FgDimBrush, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });
            var fontSlider = new Slider
            {
                Minimum = 0.85, Maximum = 1.3, Value = Ui.V,
                Width = 120, VerticalAlignment = VerticalAlignment.Center,
            };
            fontSlider.ValueChanged += (s, e) => { shell.ApplyUiScale(fontSlider.Value); };
            DockPanel.SetDock(fontSlider, Dock.Right);
            rowFont.Children.Add(fontSlider);
            rowFont.Children.Add(tFont);
            root.Children.Add(rowFont);

            // --- window size presets (P11: dragging is unreliable under remote desktop,
            // so give three one-click sizes; 中 = factory default and doubles as reset) ---
            var rowSize = new DockPanel { Margin = new Thickness(0, 0, 0, 14), LastChildFill = false };
            var tSize = new StackPanel();
            tSize.Children.Add(new TextBlock { Text = "窗口大小", Foreground = Theme.FgBrush, FontSize = 13 });
            tSize.Children.Add(new TextBlock { Text = "拖不动窗口边框时，用这三档直接调", Foreground = Theme.FgDimBrush, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });
            var sizeBtns = new StackPanel { Orientation = Orientation.Horizontal };
            Action<double, double> applySize = (w2, h2) =>
            {
                try
                {
                    double maxW = SystemParameters.WorkArea.Width - 20;
                    double maxH = SystemParameters.WorkArea.Height - 20;
                    shell.Width = Math.Max(320, Math.Min(maxW, w2));
                    shell.Height = Math.Max(400, Math.Min(maxH, h2));
                    var st = Store.Read<Settings>("settings.json", new Settings());
                    st.winRect = new double[] { shell.Left, shell.Top, shell.Width, shell.Height };
                    Store.Write("settings.json", st);
                    shell.Toast("窗口大小已调整");
                }
                catch (Exception err) { shell.Toast("调整失败：" + err.Message, 4000); }
            };
            string[] sizeLabels = { "小", "中", "大" };
            double[] sizeW = { 360, 400, 480 };
            double[] sizeH = { 500, 580, 700 };
            for (int si = 0; si < sizeLabels.Length; si++)
            {
                var sb = new Button
                {
                    Content = sizeLabels[si],
                    Padding = new Thickness(12, 4, 12, 4),
                    Margin = new Thickness(0, 0, 6, 0),
                    Background = Theme.CardBrush, Foreground = Theme.FgBrush,
                    BorderThickness = new Thickness(0), Cursor = Cursors.Hand, FontSize = 12,
                };
                double cw = sizeW[si], ch = sizeH[si];   // C#5: copy loop vars into the closure
                sb.Click += (s4, e4) => applySize(cw, ch);
                sizeBtns.Children.Add(sb);
            }
            DockPanel.SetDock(sizeBtns, Dock.Right);
            rowSize.Children.Add(sizeBtns);
            rowSize.Children.Add(tSize);
            root.Children.Add(rowSize);

            // --- remind region picker (pet:pick-region parity) ---
            var rowPick = new DockPanel { Margin = new Thickness(0, 0, 0, 14), LastChildFill = false };
            var tPick = new StackPanel();
            tPick.Children.Add(new TextBlock { Text = "提醒演出位置", Foreground = Theme.FgBrush, FontSize = 13 });
            tPick.Children.Add(new TextBlock { Text = "默认右下角；框选后当场试演一次", Foreground = Theme.FgDimBrush, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });
            var pick = new Button { Content = "框选…", Padding = new Thickness(10, 2, 10, 2) };
            pick.Click += (s2, e2) => { try { win.Close(); } catch { } RegionPicker.Open(shell); };
            DockPanel.SetDock(pick, Dock.Right);
            rowPick.Children.Add(pick);
            rowPick.Children.Add(tPick);
            root.Children.Add(rowPick);

            // --- export / import ---
            var row3 = new DockPanel { Margin = new Thickness(0, 0, 0, 14), LastChildFill = false };
            var t3 = new StackPanel();
            t3.Children.Add(new TextBlock { Text = "导出备份", Foreground = Theme.FgBrush, FontSize = 13 });
            t3.Children.Add(new TextBlock { Text = "把全部数据（待办/规则/设置）存到你选的位置", Foreground = Theme.FgDimBrush, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });
            var exp = new Button
            {
                Content = "导出",
                Padding = new Thickness(14, 5, 14, 5),
                Background = Theme.CardBrush, Foreground = Theme.FgBrush,
                BorderThickness = new Thickness(0), Cursor = Cursors.Hand, FontSize = 12,
            };
            exp.Click += (s, e) => Export(shell);
            DockPanel.SetDock(exp, Dock.Right);
            row3.Children.Add(exp);
            row3.Children.Add(t3);
            root.Children.Add(row3);

            var row4 = new DockPanel { LastChildFill = false };
            var t4 = new StackPanel();
            t4.Children.Add(new TextBlock { Text = "导入备份", Foreground = Theme.FgBrush, FontSize = 13 });
            t4.Children.Add(new TextBlock { Text = "选之前导出的备份文件夹，导入后应用重启", Foreground = Theme.FgDimBrush, FontSize = 11, Margin = new Thickness(0, 2, 0, 0) });
            var imp = new Button
            {
                Content = "导入",
                Padding = new Thickness(14, 5, 14, 5),
                Background = Theme.CardBrush, Foreground = Theme.FgBrush,
                BorderThickness = new Thickness(0), Cursor = Cursors.Hand, FontSize = 12,
            };
            imp.Click += (s, e) => Import(shell);
            DockPanel.SetDock(imp, Dock.Right);
            row4.Children.Add(imp);
            row4.Children.Add(t4);
            root.Children.Add(row4);

            win.Content = root;
            win.Show();
        }

        static void Export(Shell shell)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "导出备份",
                FileName = "桌面备忘录-backup-" + DateTime.Now.ToString("yyyy-MM-dd"),
                Filter = "文件夹|*.*",
            };
            if (dlg.ShowDialog() != true) return;
            var dir = dlg.FileName + "-data";
            try
            {
                Directory.CreateDirectory(dir);
                foreach (var f in new[] { "notes.json", "todos.json", "rules.json", "settings.json" })
                {
                    var src = Path.Combine(Store.DataDir, f);
                    if (File.Exists(src)) File.Copy(src, Path.Combine(dir, f), true);
                }
                shell.Toast("备份已导出到：" + dir, 5000);
            }
            catch (Exception err) { shell.Toast("导出失败：" + err.Message, 5000); }
        }

        static void Import(Shell shell)
        {
            var dlg = new System.Windows.Forms.FolderBrowserDialog { Description = "选择之前导出的备份文件夹" };
            if (dlg.ShowDialog() != WF.DialogResult.OK) return;
            var src = dlg.SelectedPath;
            bool any = false;
            try
            {
                foreach (var f in new[] { "notes.json", "todos.json", "rules.json", "settings.json" })
                {
                    var sf = Path.Combine(src, f);
                    if (!File.Exists(sf)) continue;
                    File.Copy(sf, Path.Combine(Store.DataDir, f), true);
                    any = true;
                }
            }
            catch (Exception err) { shell.Toast("导入失败：" + err.Message, 5000); return; }
            if (!any) { shell.Toast("所选文件夹里没有备份文件", 4000); return; }
            // restart the app to apply imported data
            var exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            System.Diagnostics.Process.Start(exe);
            Application.Current.Shutdown();
        }
    }
}
