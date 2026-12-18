// ClickProbe — throws the REAL app tree at the dead-pin question.
// Builds the actual Shell (shown off-screen) with test todos, then:
//  1. reveal actions like hover does, InputHitTest at the pin glyph center in the
//     REAL tree (overlap? card? pin?)
//  2. RaiseEvent MouseLeftButtonDown on the pin -> did TogglePin fire (disk pin
//     flag flips + toast text set)?
//  3. hit map over the input box (click-through understanding)
// Needs: Memo.exe + data/todos.json next to THIS exe (copy from a test dir).
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WallpaperMemo;

class ClickProbe
{
    [STAThread]
    static void Main()
    {
        var app = new Application();
        var shell = new Shell();
        shell.Pane.Reload(true);
        // show the Shell ITSELF off-screen (re-parenting shell.Root into a wrapper
        // window throws — the visual already has the Shell window as its parent)
        shell.Left = -32000; shell.Top = 0; shell.ShowInTaskbar = false;
        shell.Show();
        Pump(400);

        var pane = shell.TodoListPane;
        Console.WriteLine("pane children: " + pane.Children.Count);
        if (pane.Children.Count == 0) { Console.WriteLine("NO TODOS next to exe"); Environment.Exit(2); }

        var card = pane.Children[0] as FrameworkElement;
        TextBlock pin = FindByName(card, "\u7f6e\u9876:");   // 置顶:
        Console.WriteLine("pin found=" + (pin != null));
        if (pin == null) { Environment.Exit(3); }

        // hover-reveal: the card's MouseEnter handler does exactly this — set it directly
        // (MouseEventArgs ctor overloads are awkward under C#5; the reveal itself is trivial)
        StackPanel acts = FindAncestorStack(pin);
        if (acts != null) acts.Visibility = Visibility.Visible;
        Pump(100);
        Console.WriteLine("actions visibility after reveal: " + (acts != null ? acts.Visibility.ToString() : "??"));

        // 1. hit test at pin center in the real tree (Content-local coords)
        var content = shell.Content as FrameworkElement;
        Point contentLocal = pin.TransformToVisual((Visual)content).Transform(new Point(pin.ActualWidth / 2, pin.ActualHeight / 2));
        var hit = content.InputHitTest(contentLocal);
        Console.WriteLine("hit at pin center: " + Describe(hit) + "   [expect TextBlock '" + "\uD83D\uDCCC" + "' if sound]");

        // 2. RaiseEvent on the pin: does the full handler chain work?
        bool pinBefore = DiskPinState();
        var down = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent };
        pin.RaiseEvent(down);
        Pump(300);
        bool pinAfter = DiskPinState();
        Console.WriteLine("RaiseEvent pin: diskBefore=" + pinBefore + " diskAfter=" + pinAfter +
            " toast='" + shell.ToastText.Text + "' toastVis=" + shell.ToastHost.Visibility);

        // 4. the persistent pin chip (round-6 fix): after the pin flip above, a
        //    re-render must show "📌 已置顶" in the time row. Find it by automation
        //    name, hit-test it, and RaiseEvent it to verify unpin.
        shell.Pane.Reload(true);
        Pump(100);
        var card2 = shell.TodoListPane.Children[0] as FrameworkElement;
        TextBlock chip = FindByName(card2, "\u53d6\u6d88\u7f6e\u9876:");   // 取消置顶:
        Console.WriteLine("persistent pin chip found=" + (chip != null) + " text='" + (chip != null ? chip.Text : "") + "'");
        if (chip != null)
        {
            Point cp = chip.TransformToVisual((Visual)content).Transform(new Point(chip.ActualWidth / 2, chip.ActualHeight / 2));
            Console.WriteLine("hit at chip center: " + Describe(content.InputHitTest(cp)));
            bool b4 = DiskPinState();
            chip.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            Pump(300);
            Console.WriteLine("chip RaiseEvent: diskBefore=" + b4 + " diskAfter=" + DiskPinState());
        }

        // 5. hidden feature (2026-12-17): hide via the hover-row 🙈, verify the item
        //    leaves the pending pane, lands in HiddenListPane, disk keeps status=pending
        //    + hidden=true (reminder-scanner safety), header shows 已隐藏(1); unhide back.
        shell.Pane.Reload(true);
        Pump(100);
        var card3 = shell.TodoListPane.Children.Count > 0 ? shell.TodoListPane.Children[0] as FrameworkElement : null;
        TextBlock hideAct = card3 != null ? FindByName(card3, "\u9690\u85cf:") : null;   // 隐藏:
        Console.WriteLine("hide action found=" + (hideAct != null));
        if (hideAct != null)
        {
            hideAct.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
            Pump(300);
            Console.WriteLine("after hide: pendingPane=" + shell.TodoListPane.Children.Count +
                " hiddenPane=" + shell.HiddenListPane.Children.Count +
                " head='" + shell.HiddenHead.Text + "' headVis=" + shell.HiddenHead.Visibility);
            Console.WriteLine("disk after hide: " + DiskState());
            // reminder-safety proof: apply Remind.cs's exact scan predicate to disk state
            var all = Store.Read<List<Todo>>("todos.json", new List<Todo>());
            long nowMs = Store.Now();
            bool remindWouldFire = false;
            foreach (var tt in all)
                if (tt.deletedAt == null && tt.status == "pending" && tt.remindAt != null && tt.remindAt > 0
                    && tt.remindAt <= nowMs && (tt.remindFiredAt == null || tt.remindFiredAt == 0))
                    remindWouldFire = true;
            Console.WriteLine("reminder would fire while hidden: " + remindWouldFire + "  [test todo has remindAt=90s ago]");
            // restore: the hidden card's ↩ action
            shell.Pane.Reload(true);
            Pump(100);
            var hiddenCard = shell.HiddenListPane.Children.Count > 0 ? shell.HiddenListPane.Children[0] as FrameworkElement : null;
            TextBlock unhideAct = hiddenCard != null ? FindByName(hiddenCard, "\u6062\u590d:") : null;   // 恢复:
            Console.WriteLine("unhide action found=" + (unhideAct != null));
            if (unhideAct != null)
            {
                unhideAct.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                Pump(300);
                Console.WriteLine("after unhide: pendingPane=" + shell.TodoListPane.Children.Count +
                    " hiddenPane=" + shell.HiddenListPane.Children.Count +
                    " headVis=" + shell.HiddenHead.Visibility);
                Console.WriteLine("disk after unhide: " + DiskState());
            }
        }

        // 3. hit map: input box center
        Point ib = shell.TodoInput.TransformToVisual((Visual)content).Transform(new Point(shell.TodoInput.ActualWidth / 2, 5));
        Console.WriteLine("hit at input box: " + Describe(content.InputHitTest(ib)));

        Environment.Exit(0);
    }

    static bool DiskPinState()
    {
        var todos = Store.Read<List<Todo>>("todos.json", new List<Todo>());
        foreach (var t in todos) if (t.status == "pending" && t.deletedAt == null) return t.pin;
        return false;
    }

    static string DiskState()
    {
        var todos = Store.Read<List<Todo>>("todos.json", new List<Todo>());
        if (todos.Count == 0) return "empty";
        var t = todos[0];
        return "status=" + t.status + " hidden=" + t.hidden + " pin=" + t.pin;
    }

    static string Describe(object hit)
    {
        if (hit == null) return "null(FALL-THROUGH)";
        var fe = hit as FrameworkElement;
        if (fe == null) return hit.GetType().Name;
        string txt = fe is TextBlock ? ((TextBlock)fe).Text : "";
        string tag = fe.Tag != null ? " Tag=" + fe.Tag : "";
        return fe.GetType().Name + " '" + txt + "'" + tag;
    }

    static TextBlock FindByName(DependencyObject d, string namePrefix)
    {
        var tb = d as TextBlock;
        if (tb != null)
        {
            string n = AutomationProperties.GetName(tb);
            if (n != null && n.StartsWith(namePrefix)) return tb;
        }
        var v = d as Visual;
        if (v == null) return null;
        int n2 = VisualTreeHelper.GetChildrenCount(v);
        for (int i = 0; i < n2; i++)
        {
            var r = FindByName(VisualTreeHelper.GetChild(v, i), namePrefix);
            if (r != null) return r;
        }
        return null;
    }

    static StackPanel FindAncestorStack(DependencyObject d)
    {
        var cur = d as DependencyObject;
        while (cur != null)
        {
            var sp = cur as StackPanel;
            if (sp != null) return sp;
            cur = LogicalTreeHelper.GetParent(cur);
        }
        return null;
    }

    static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (s, e) => { t.Stop(); frame.Continue = false; };
        t.Start();
        Dispatcher.PushFrame(frame);
    }
}