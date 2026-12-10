// Wallpaper Memo (WPF edition) - entry point
// Functionally mirrors the Electron edition; single exe, no external deps.
using System;
using System.Windows;

namespace WallpaperMemo
{
    public static class Program
    {
        [STAThread]
        public static void Main()
        {
            // single instance: another running copy just brings its window up
            bool isNew;
            var created = new System.Threading.Mutex(true, "WallpaperMemo.SingleInstance", out isNew);
            if (!isNew)
            {
                // try to signal the existing instance to show itself, then exit
                try { Native.ShowExisting(); } catch { }
                return;
            }
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                try
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(Shell.DataLogDir(), "crash.log"),
                        DateTime.Now + "\r\n" + e.ExceptionObject);
                }
                catch { }
            };
            var app = new Application();
            try
            {
                var win = new Shell();
                win.Show();
                app.Run();
            }
            catch (Exception ex)
            {
                try
                {
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(Shell.DataLogDir(), "startup-error.log"),
                        DateTime.Now + "\r\n" + ex);
                }
                catch { }
                throw;
            }
            GC.KeepAlive(created);
        }
    }
}
