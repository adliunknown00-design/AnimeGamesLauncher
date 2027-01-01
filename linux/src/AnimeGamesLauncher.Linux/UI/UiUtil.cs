using System;
using Avalonia;
using Avalonia.Media;

namespace AnimeGamesLauncher.Linux.UI
{
    internal static class UiUtil
    {
        public static IBrush Brush(byte r, byte g, byte b)
        {
            return new SolidColorBrush(Color.FromRgb(r, g, b));
        }

        public static IBrush Hex(string hex)
        {
            return new SolidColorBrush(Color.Parse(hex));
        }

        public static IBrush Gradient(string fromHex, string toHex)
        {
            LinearGradientBrush brush = new LinearGradientBrush();
            brush.StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative);
            brush.EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative);
            brush.GradientStops.Add(new GradientStop(Color.Parse(fromHex), 0));
            brush.GradientStops.Add(new GradientStop(Color.Parse(toHex), 1));
            return brush;
        }
    }
}
