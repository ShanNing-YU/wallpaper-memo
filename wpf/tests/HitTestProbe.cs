// HitTestProbe v2 — maps the REAL hit-testable area of a MiniAct-style glyph.
// Fixes over v1: correct 📌 surrogate pair (U+1F4CC = D83D DCCC), layout BEFORE
// Show, dispatcher pump after Show (hit-test infra needs a rendered frame),
// and THREE test points: glyph center / box left edge (margin zone) / box top.
// Question being answered: where does a null-Background TextBlock receive clicks
// vs a Transparent-Background one — i.e. exactly how forgiving is the target?
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

class HitTestProbe
{
    static readonly string PinGlyph = new string(new char[] { (char)0xD83D, (char)0xDCCC }); // U+1F4CC

    [STAThread]
    static void Main(string[] args)
    {
        var app = new Application();
        // one replica per process: two sequential windows in one process turned
        // out to be unreliable (second window's hit-test came back all-null)
        if (args.Length > 0 && args[0] == "B") Run(true,  "B fixed (Background=Transp)");
        else Run(false, "A old (Background=null)    ");
        Console.WriteLine("DONE");
        Environment.Exit(0);
    }

    static void Run(bool transparentBg, string label)
    {
        var card = MakeCard(transparentBg);
        var win = new Window { Width = 220, Height = 60, Left = -32000, Top = 0,
            WindowStyle = WindowStyle.None, AllowsTransparency = true,
            Background = Brushes.Transparent, ShowInTaskbar = false, Content = card };
        card.Measure(new Size(200, 40));
        card.Arrange(new Rect(10, 10, 200, 40));
        win.Show();
        Pump(200);   // let the dispatcher render a frame so hit-testing works

        TextBlock pin = FindPin(card);
        if (pin == null) { Console.WriteLine(label + ": PIN NOT FOUND"); win.Close(); return; }
        double w = pin.ActualWidth, h = pin.ActualHeight;
        Console.WriteLine(label + ": pin box = " + w.ToString("0.#") + "x" + h.ToString("0.#"));
        TestPoint(card, pin, label, "center  ", new Point(w / 2, h / 2));
        TestPoint(card, pin, label, "leftedge", new Point(1.5, h / 2));
        TestPoint(card, pin, label, "topstrip", new Point(w / 2, 1.5));
        win.Close();
        Pump(100);
    }

    static void TestPoint(Border card, TextBlock pin, string label, string name, Point local)
    {
        Point center = pin.TransformToVisual(card).Transform(local);
        var hit = card.InputHitTest(center) as DependencyObject;
        var tbHit = hit as TextBlock;
        string desc = hit == null ? "null(FALL-THROUGH)"
            : tbHit != null ? "TextBlock(glyph hit)"
            : hit.GetType().Name;
        Console.WriteLine(label + " " + name + " -> " + desc);
    }

    static Border MakeCard(bool transparentBg)
    {
        var card = new Border { Width = 200, Height = 40, Background = new SolidColorBrush(Color.FromRgb(40, 44, 52)) };
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = new TextBlock { Text = "test todo", FontSize = 13, Foreground = Brushes.White, Margin = new Thickness(6, 0, 0, 0) };
        if (transparentBg) title.Background = Brushes.Transparent;
        Grid.SetColumn(title, 0);
        row.Children.Add(title);
        var acts = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var pin = new TextBlock { Text = PinGlyph, FontSize = 12, Foreground = Brushes.Gray, Margin = new Thickness(4, 0, 2, 0) };
        if (transparentBg) pin.Background = Brushes.Transparent;
        acts.Children.Add(pin);
        Grid.SetColumn(acts, 1);
        row.Children.Add(acts);
        card.Child = row;
        return card;
    }

    static void Pump(int ms)
    {
        var frame = new DispatcherFrame();
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        t.Tick += (s, e) => { t.Stop(); frame.Continue = false; };
        t.Start();
        Dispatcher.PushFrame(frame);
    }

    static TextBlock FindPin(DependencyObject d)
    {
        var tb2 = d as TextBlock;
        if (tb2 != null && tb2.Text == PinGlyph) return tb2;
        var v = d as Visual;
        if (v == null) return null;
        int n = VisualTreeHelper.GetChildrenCount(v);
        for (int i = 0; i < n; i++)
        {
            var r = FindPin(VisualTreeHelper.GetChild(v, i));
            if (r != null) return r;
        }
        return null;
    }
}