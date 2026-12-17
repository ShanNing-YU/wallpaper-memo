// ZTester — reproduce the Win+D "restored but covered" state and verify the Z-raise fix.
// Phase A: real trigger attempt (PostMessage WM_USER+83 to Progman, the shell's show-desktop message)
// Phase B: synthetic injection of the Markpad#957 state (desktop raised to topmost band + our window minimized)
// For each phase: report IsIconic of the app window, and Z-order comparison (app vs Progman vs icon WorkerW).
// Usage: ZTester.exe <appExePath> <label>
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

class ZTester
{
    [DllImport("user32.dll")] static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint f);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    const int GW_HWNDNEXT = 2;
    const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
    static IntPtr TOP = new IntPtr(-1), BOT = new IntPtr(1), NOTOP = new IntPtr(-2);

    static string Cls(IntPtr h) { var sb = new StringBuilder(256); GetClassName(h, sb, 256); return sb.ToString(); }

    static List<IntPtr> ZBottomToTop()
    {
        var list = new List<IntPtr>();
        IntPtr h = GetWindow(BOT, GW_HWNDNEXT);
        int guard = 0;
        while (h != IntPtr.Zero && guard++ < 800) { list.Add(h); h = GetWindow(h, GW_HWNDNEXT); }
        return list;
    }

    static int ZIndex(List<IntPtr> z, IntPtr h) { return z.IndexOf(h); }

    static string Report(IntPtr app, IntPtr progman, IntPtr iconWorker)
    {
        var z = ZBottomToTop();
        int ia = ZIndex(z, app), ip = ZIndex(z, progman), iw = ZIndex(z, iconWorker);
        return string.Format("iconic={0} vis={1} | zIdx app={2} progman={3} iconWorkerW={4} | progmanAboveApp={5} iconWAboveApp={6}",
            IsIconic(app), IsWindowVisible(app), ia, ip, iw,
            (ip > ia), (iw > ia));
    }

    static IntPtr FindApp(uint pid)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr l) {
            uint p; GetWindowThreadProcessId(h, out p);
            if (p == pid && IsWindowVisible(h)) {
                RECT r; GetWindowRect(h, out r);
                if (r.R - r.L > 100 && r.B - r.T > 100) { found = h; return false; }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    static IntPtr FindIconWorker(IntPtr progman)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows(delegate(IntPtr h, IntPtr l) {
            if (Cls(h) == "WorkerW") {
                RECT r; GetWindowRect(h, out r);
                if (IsWindowVisible(h) && (r.R - r.L) > 2000) {
                    // icon-hosting WorkerW: has SHELLDLL_DefView descendant — approximate by checking FindWindowEx
                    found = h; // refine below
                    return false;
                }
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);

    static void Main(string[] args)
    {
        string exe = args.Length > 0 ? args[0] : @"C:\Users\YUZQ\AppData\Local\Temp\wzt\Memo.exe";
        string label = args.Length > 1 ? args[1] : "run";
        Console.WriteLine("=== ZTester " + label + " " + DateTime.Now.ToString("HH:mm:ss") + " ===");

        IntPtr progman = GetShellWindow();
        Console.WriteLine("Progman=" + progman + " class=" + Cls(progman));

        var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
        var app = Process.Start(psi);
        IntPtr ha = IntPtr.Zero;
        for (int i = 0; i < 24; i++)
        {
            System.Threading.Thread.Sleep(750);
            if (app.HasExited) { Console.WriteLine("FAIL: app exited early"); return; }
            ha = FindApp((uint)app.Id);
            if (ha != IntPtr.Zero) break;
        }
        if (ha == IntPtr.Zero) { Console.WriteLine("FAIL: no app window"); try { app.Kill(); } catch { } return; }
        System.Threading.Thread.Sleep(1500);
        Console.WriteLine("app hwnd=" + ha + " | baseline: " + Report(ha, progman, IntPtr.Zero));

        // ---- Phase A: real show-desktop trigger (WM_USER+83 to Progman) ----
        Console.WriteLine("--- Phase A: PostMessage(Progman, WM_USER+83=0x0453) ---");
        PostMessage(progman, 0x0453, IntPtr.Zero, IntPtr.Zero);
        System.Threading.Thread.Sleep(600);
        Console.WriteLine("A after 600ms: " + Report(ha, progman, IntPtr.Zero));
        bool minimized = IsIconic(ha);
        System.Threading.Thread.Sleep(600);
        Console.WriteLine("A after 1200ms: " + Report(ha, progman, IntPtr.Zero) + " (repaired=" + (!IsIconic(ha)) + ")");

        // ---- Phase B: synthetic Markpad state (desktop topmost + app minimized) ----
        // ensure a clean start: un-minimize if still iconic, desktop back to bottom
        if (IsIconic(ha)) ShowWindow(ha, 9);
        SetWindowPos(progman, BOT, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
        System.Threading.Thread.Sleep(400);
        Console.WriteLine("--- Phase B: synthetic (progman->TOPMOST band, app minimized) ---");
        SetWindowPos(progman, TOP, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
        ShowWindow(ha, 6); // SW_MINIMIZE
        System.Threading.Thread.Sleep(600);
        string b1 = Report(ha, progman, IntPtr.Zero);
        Console.WriteLine("B after 600ms: " + b1);
        System.Threading.Thread.Sleep(800);
        Console.WriteLine("B after 1400ms: " + Report(ha, progman, IntPtr.Zero));

        // cleanup: desktop back to bottom
        SetWindowPos(progman, BOT, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
        if (IsIconic(ha)) ShowWindow(ha, 9);
        System.Threading.Thread.Sleep(300);
        try { app.Kill(); } catch { }
        System.Threading.Thread.Sleep(500);
        var left = Process.GetProcessesByName("Memo");
        Console.WriteLine("cleanup: leftover=" + left.Length);
    }
}