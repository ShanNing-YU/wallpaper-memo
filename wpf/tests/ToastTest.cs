// ToastTest — behavior regression for the 2026-12-17 stale-toast resurrection fix.
// Bug: TodoPane.Render() re-showed ToastHost whenever Tag!=null && text non-empty
// (both persist after the first Toast), so any re-render after the hide timer had
// stopped brought the old toast back and it stayed forever.
//
// Build (from the wpf build dir, against a Memo.exe in the same folder):
//   set FX=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
//   "%FX%\csc.exe" /nologo /target:exe /out:ToastTest.exe /r:Memo.exe ^
//     /r:"%FX%\WPF\PresentationCore.dll" /r:"%FX%\WPF\PresentationFramework.dll" ^
//     /r:"%FX%\WPF\WindowsBase.dll" /r:"%FX%\System.Xaml.dll" ^
//     /r:"%FX%\System.Web.Extensions.dll" /r:"%FX%\System.Windows.Forms.dll" ^
//     /r:"%FX%\System.Drawing.dll" tests\ToastTest.cs
// Run: ToastTest.exe   → exit 0 = fixed, 1 = bug present, 2 = test error
using System;
using System.Windows;
using System.Windows.Threading;
using WallpaperMemo;

class ToastTest
{
    [STAThread]
    static int Main()
    {
        var app = new Application();
        int rc = 0;
        try
        {
            // Shell is never shown; DispatcherTimers still run while we pump frames.
            // Data dir = next to THIS exe (scratch), fully isolated from the real app.
            var shell = new Shell();

            // 1) a short toast shows, then auto-hides via its own timer
            shell.Toast("test-toast", 150);
            bool visibleDuring = shell.ToastHost.Visibility == Visibility.Visible;
            Pump(500);
            bool hiddenAfterTimer = shell.ToastHost.Visibility == Visibility.Collapsed;

            // 2) THE BUG: a re-render (what every toggle/reorder/scanner fire calls)
            //    used to resurrect the dismissed toast — it must stay hidden now
            shell.Pane.Reload(true);
            bool staysHiddenAfterRender = shell.ToastHost.Visibility == Visibility.Collapsed;

            // 3) a fresh Toast still works after the fix (no over-deletion)
            shell.Toast("second");
            bool visibleAgain = shell.ToastHost.Visibility == Visibility.Visible;

            Console.WriteLine("visibleDuring=" + visibleDuring);
            Console.WriteLine("hiddenAfterTimer=" + hiddenAfterTimer);
            Console.WriteLine("staysHiddenAfterRender=" + staysHiddenAfterRender);
            Console.WriteLine("visibleAgainAfterNewToast=" + visibleAgain);
            rc = (visibleDuring && hiddenAfterTimer && staysHiddenAfterRender && visibleAgain) ? 0 : 1;
        }
        catch (Exception e) { Console.WriteLine("EX " + e); rc = 2; }
        Environment.Exit(rc);
        return rc;
    }

    // run the dispatcher for ~ms milliseconds so DispatcherTimers fire
    static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (s, e) => { t.Stop(); frame.Continue = false; };
        t.Start();
        Dispatcher.PushFrame(frame);
    }
}