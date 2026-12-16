// Skins: "normal" (framed window) vs "wp-dark"/"wp-light" (wallpaper-blend, no chrome).
// Electron CSS reference (wallpaper mode):
//   #app: border none, box-shadow none, background transparent; #app::before tint: none
//   titlebar/sidebar: transparent, no divider
//   controls: background var(--faint-fill), border var(--faint-line), radius 10
//   dark-bg:  --fg rgba(255,255,255,.94), faint-line rgba(255,255,255,.13), faint-fill rgba(255,255,255,.09)
//   light-bg: --fg rgba(30,27,24,.94),   faint-line rgba(0,0,0,.10),      faint-fill rgba(0,0,0,.05)
using System;
using System.Windows;
using System.Windows.Media;

namespace WallpaperMemo
{
    public static class Skin
    {
        public static string Current = "normal";   // normal | wp-dark | wp-light

        // 2026-12-16 user: opacity slider keeps the two KEY surfaces (todo list + input box)
        // at HALF the transparency of everything else, so they stay readable. UserOpacity is
        // the raw slider value (0.5-1); KeyOpacity = transparency halved.
        public static double UserOpacity = 1;
        public static double KeyOpacity { get { return 1.0 - (1.0 - UserOpacity) / 2.0; } }

        public static bool IsWallpaper { get { return Current != "normal"; } }
        public static bool ShowChrome { get { return Current == "normal"; } }   // frame/shadow/titlebar bg

        static Color Solid(byte a, byte r, byte g, byte b) { return Color.FromArgb(a, r, g, b); }

        // ---- panel ----
        public static Brush PanelBg
        {
            get
            {
                if (Current == "normal")
                {
                    // panel backdrop fades with the slider (alpha-scaled brush, NOT window
                    // Opacity — child elements keep their own opacities)
                    byte a = (byte)Math.Round(Theme.BgBase.A * UserOpacity);
                    return Theme.Brush(Color.FromArgb(a, Theme.BgBase.R, Theme.BgBase.G, Theme.BgBase.B));
                }
                return Brushes.Transparent;                       // wallpaper shows through
            }
        }
        public static Brush PanelBorder
        {
            get
            {
                if (Current != "normal") return Brushes.Transparent;
                byte a = (byte)Math.Round(Theme.LineMed.A * UserOpacity);
                return Theme.Brush(Color.FromArgb(a, Theme.LineMed.R, Theme.LineMed.G, Theme.LineMed.B));
            }
        }
        public static bool PanelShadow { get { return Current == "normal"; } }

        // ---- titlebar ----
        public static Brush TitleBg
        {
            get { return Current == "normal" ? Theme.Bg2Brush : Brushes.Transparent; }
        }
        public static Brush TitleDivider
        {
            get { return Current == "normal" ? Theme.LineSoftBrush : Brushes.Transparent; }
        }

        // ---- controls ----
        public static Brush CardFill
        {
            get
            {
                if (Current == "normal") return Theme.CardBrush;                       // white 11%
                if (Current == "wp-dark") return Theme.Brush(Solid(23, 255, 255, 255));   // faint-fill .09
                return Theme.Brush(Solid(13, 0, 0, 0));                                    // .05 black
            }
        }
        public static Brush CardLine
        {
            get
            {
                if (Current == "normal") return Theme.LineSoftBrush;
                if (Current == "wp-dark") return Theme.Brush(Solid(33, 255, 255, 255));   // .13
                return Theme.Brush(Solid(26, 0, 0, 0));                                    // .10
            }
        }
        public static Brush InputFill
        {
            get
            {
                if (Current == "normal") return Theme.Brush(Solid(38, 0, 0, 0));
                return CardFill;
            }
        }
        public static Brush InputLine { get { return CardLine; } }

        // ---- text ----
        public static Brush Fg
        {
            get
            {
                if (Current == "normal") return Theme.FgBrush;
                if (Current == "wp-dark") return Theme.Brush(Solid(240, 255, 255, 255));
                return Theme.Brush(Solid(240, 30, 27, 24));
            }
        }
        public static Brush FgDim
        {
            get
            {
                if (Current == "normal") return Theme.FgDimBrush;
                if (Current == "wp-dark") return Theme.Brush(Solid(150, 255, 255, 255));
                return Theme.Brush(Solid(150, 30, 27, 24));
            }
        }
        public static Brush Accent { get { return Theme.AccentBrush; } }
        public static Brush Gold { get { return Theme.GoldBrush; } }
    }
}
