// Theme: dark, rounded, semi-transparent - mirrors the Electron edition's CSS palette
using System.Windows;
using System.Windows.Media;

namespace WallpaperMemo
{
    public static class Theme
    {
        // CSS: --bg rgba(30,34,44,.92), --bg2 rgba(38,43,55,.92)
        public static readonly Color BgBase   = Color.FromArgb(235, 30, 34, 44);
        public static readonly Color Bg2Base  = Color.FromArgb(235, 38, 43, 55);
        public static readonly Color Card     = Color.FromArgb(13, 255, 255, 255);   // rgba(255,255,255,.05)
        public static readonly Color CardHot  = Color.FromArgb(40, 255, 255, 255);   // .16 hover
        public static readonly Color Fg       = Color.FromRgb(232, 238, 247);
        public static readonly Color FgDim    = Color.FromRgb(150, 156, 168);
        public static readonly Color Accent   = Color.FromRgb(127, 184, 255);        // #7fb8ff
        public static readonly Color Danger   = Color.FromRgb(255, 123, 123);        // #ff7b7b
        public static readonly Color Ok       = Color.FromRgb(120, 200, 120);
        public static readonly Color Gold     = Color.FromRgb(255, 217, 138);        // #ffd98a 已提醒/置顶
        public static readonly Color LineSoft = Color.FromArgb(20, 255, 255, 255);   // 边框白 .08
        public static readonly Color LineMed  = Color.FromArgb(36, 255, 255, 255);   // 边框白 .14

        public static Brush Brush(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static Brush BgBrush  { get { return Brush(BgBase); } }
        public static Brush Bg2Brush { get { return Brush(Bg2Base); } }
        public static Brush CardBrush  { get { return Brush(Card); } }
        public static Brush CardHotBrush { get { return Brush(CardHot); } }
        public static Brush FgBrush  { get { return Brush(Fg); } }
        public static Brush FgDimBrush { get { return Brush(FgDim); } }
        public static Brush AccentBrush { get { return Brush(Accent); } }
        public static Brush GoldBrush { get { return Brush(Gold); } }
        public static Brush LineSoftBrush { get { return Brush(LineSoft); } }
        public static Brush LineMedBrush { get { return Brush(LineMed); } }

        public const string Font = "Microsoft YaHei UI";
        public const double FontSize = 13;
        public const double FontSmall = 11;
    }
}
