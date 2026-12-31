using System;
using System.Windows.Media;

namespace AnimeGamesLauncher.UI
{
    internal static class UiUtil
    {
        public static SolidColorBrush Brush(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        public static SolidColorBrush Hex(string hex)
        {
            Color color = (Color)ColorConverter.ConvertFromString(hex);
            SolidColorBrush brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        public static LinearGradientBrush Gradient(string fromHex, string toHex)
        {
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new System.Windows.Point(0, 0);
            brush.EndPoint = new System.Windows.Point(1, 1);
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(fromHex), 0));
            brush.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(toHex), 1));
            brush.Freeze();
            return brush;
        }
    }
}
