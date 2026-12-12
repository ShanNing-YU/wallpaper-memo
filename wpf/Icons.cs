// Vector line icons (1.6px stroke, 16x16 grid) - replaces emoji glyphs which render
// as chunky color bitmaps in WPF and read as stickers
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WallpaperMemo
{
    public static class Icons
    {
        public static FrameworkElement Make(string name, Color color, double size = 14)
        {
            Geometry g;
            bool fill = false;
            switch (name)
            {
                case "pin":
                    g = Geometry.Parse("M5.5 1.5 L10.5 6.5 L7 7 L9.5 12 L8 13.5 L5.5 8.5 L3 11 L2.5 2.5 Z");
                    fill = true;   // solid pushpin reads better at small size
                    break;
                case "bolt":
                    g = Geometry.Parse("M9 1.5 L4 9 H7.5 L6.5 14.5 L12 7 H8.5 Z");
                    fill = true;
                    break;
                case "gear":
                    g = Geometry.Parse("M8 5.2 A2.8 2.8 0 1 0 8 10.8 A2.8 2.8 0 1 0 8 5.2 Z M8 1.5 V3.2 M8 12.8 V14.5 M1.5 8 H3.2 M12.8 8 H14.5 M3.4 3.4 L4.6 4.6 M11.4 11.4 L12.6 12.6 M12.6 3.4 L11.4 4.6 M4.6 11.4 L3.4 12.6");
                    break;
                case "chart":
                    g = Geometry.Parse("M3 13.5 V8.5 M8 13.5 V4.5 M13 13.5 V6.5");
                    break;
                case "trash":
                    g = Geometry.Parse("M3 4.5 H13 M6.5 4.5 V3 H9.5 V4.5 M4.5 4.5 L5.2 13.5 H10.8 L11.5 4.5 M6.8 7 V11 M9.2 7 V11");
                    break;
                case "search":
                    g = Geometry.Parse("M7 2.5 A4.5 4.5 0 1 0 7 11.5 A4.5 4.5 0 1 0 7 2.5 Z M10.3 10.3 L13.5 13.5");
                    break;
                case "bell":
                    g = Geometry.Parse("M8 2 A1 1 0 0 1 8.9 2.8 C11 3.4 12 5 12 7.5 C12 10 12.8 11 13.5 11.8 L2.5 11.8 C3.2 11 4 10 4 7.5 C4 5 5 3.4 7.1 2.8 A1 1 0 0 1 8 2 Z M6.5 12.8 A1.6 1.6 0 0 0 9.5 12.8");
                    break;
                case "pen":
                    g = Geometry.Parse("M2.5 13.5 L3.2 10.8 L10.5 3.5 A1.3 1.3 0 0 1 12.3 5.3 L5 12.6 Z");
                    break;
                default:
                    g = Geometry.Parse("M3 3 H13 V13 H3 Z");
                    break;
            }
            var path = new System.Windows.Shapes.Path
            {
                Data = g,
                Stroke = new SolidColorBrush(color),
                StrokeThickness = 1.6,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                Fill = fill ? (Brush)new SolidColorBrush(color) : Brushes.Transparent,
                Width = 16, Height = 16,
                Stretch = Stretch.None,
            };
            var grid = new Grid { Width = size, Height = size };
            grid.Children.Add(path);
            return grid;
        }
    }
}
