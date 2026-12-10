// Theme: dark, rounded, semi-transparent - mirrors the Electron edition's CSS palette
using System.Windows;
using System.Windows.Media;

namespace WallpaperMemo
{
    public static class Theme
    {
        // CSS: --bg rgba(30,34,44,.85), --bg2 slightly darker, accent blue-violet
        public static readonly Color BgBase   = Color.FromArgb(216, 30, 34, 44);
        public static readonly Color Bg2Base  = Color.FromArgb(228, 24, 27, 36);
        public static readonly Color Card     = Color.FromArgb(30, 255, 255, 255);
        public static readonly Color CardHot  = Color.FromArgb(48, 255, 255, 255);
        public static readonly Color Fg       = Color.FromRgb(232, 236, 242);
        public static readonly Color FgDim    = Color.FromRgb(150, 156, 168);
        public static readonly Color Accent   = Color.FromRgb(127, 160, 255);
        public static readonly Color Danger   = Color.FromRgb(220, 90, 90);
        public static readonly Color Ok       = Color.FromRgb(120, 200, 120);

        public static Brush Brush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static Brush BgBrush  { get { return Brush(BgBase); } }
        public static Brush Bg2Brush { get { return Brush(Bg2Base); } }
        public static Brush CardBrush  { get { return Brush(Card); } }
        public static Brush CardHotBrush { get { return Brush(CardHot); } }
        public static Brush FgBrush  { get { return Brush(Fg); } }
        public static Brush FgDimBrush { get { return Brush(FgDim); } }
        public static Brush AccentBrush { get { return Brush(Accent); } }

        public const string Font = "Microsoft YaHei UI";
        public const double FontSize = 13;
        public const double FontSmall = 11;
    }
}
