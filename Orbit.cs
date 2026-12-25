using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace RealmLink
{
    internal static class Orbit
    {
        private static readonly Color Brass = Color.FromRgb(245, 199, 128);
        private static readonly Color Ice = Color.FromRgb(185, 225, 248);
        private static readonly Point Center = new Point(125, 83);

        private static SolidColorBrush Ink(Color color, byte alpha)
        {
            return new SolidColorBrush(Color.FromArgb(alpha, color.R, color.G, color.B));
        }

        private static Point Bearing(double angle, double radius)
        {
            double radians = Math.PI * angle / 180;
            return new Point(Center.X + Math.Sin(radians) * radius, Center.Y - Math.Cos(radians) * radius);
        }

        private static void Star(DrawingContext dc, Point origin, double size, Brush brush)
        {
            var shape = new StreamGeometry();
            using (var path = shape.Open())
            {
                path.BeginFigure(new Point(origin.X, origin.Y - size), true, true);
                path.QuadraticBezierTo(origin, new Point(origin.X + size, origin.Y), true, false);
                path.QuadraticBezierTo(origin, new Point(origin.X, origin.Y + size), true, false);
                path.QuadraticBezierTo(origin, new Point(origin.X - size, origin.Y), true, false);
                path.QuadraticBezierTo(origin, new Point(origin.X, origin.Y - size), true, false);
            }
            dc.DrawGeometry(brush, null, shape);
        }

        private static void Sky(DrawingContext dc)
        {
            var dust = Ink(Ice, 128);
            var random = new Random(1984);
            for (int i = 0; i < 80; i++)
            {
                var location = new Point(random.Next(18, 226), random.Next(3, 164));
                double size = random.NextDouble() * .68 + .28;
                dc.DrawEllipse(dust, null, location, size, size);
            }
            var faint = new Pen(Ink(Ice, 52), .75);
            dc.DrawEllipse(null, faint, Center, 81, 81);
            foreach (int angle in new[] { -32, 24 })
            {
                dc.PushTransform(new RotateTransform(angle, Center.X, Center.Y));
                dc.DrawEllipse(null, faint, Center, 107, 40);
                dc.Pop();
            }
            Star(dc, new Point(39, 43), 4, Ink(Brass, 203));
            Star(dc, new Point(195, 139), 3.8, Ink(Ice, 182));
            Star(dc, new Point(213, 54), 2.8, dust);
            Star(dc, new Point(63, 135), 2.6, dust);
        }

        private static void Dial(DrawingContext dc)
        {
            var gold = Ink(Brass, 204);
            var minor = new Pen(Ink(Brass, 107), .8);
            var major = new Pen(gold, 1.15);
            dc.DrawEllipse(null, new Pen(Ink(Brass, 86), .85), Center, 65, 65);
            dc.DrawEllipse(null, minor, Center, 61, 61);
            dc.DrawEllipse(null, new Pen(Ink(Brass, 134), 1), Center, 49, 49);
            for (int degree = 0; degree < 360; degree += 5)
            {
                bool cardinal = degree % 90 == 0;
                bool longTick = degree % 30 == 0;
                double inside = cardinal ? 50 : longTick ? 52 : 56;
                dc.DrawLine(longTick ? major : minor, Bearing(degree, inside), Bearing(degree, 60));
                if (cardinal) Star(dc, Bearing(degree, 65), 6.5, gold);
                else if (longTick) dc.DrawEllipse(gold, null, Bearing(degree, 65), 1.45, 1.45);
            }
        }

        internal static void Draw(Canvas chart, string color, string glyph)
        {
            chart.Children.Clear();
            Color tint = (Color)ColorConverter.ConvertFromString(color);
            var art = new DrawingGroup();
            using (var dc = art.Open())
            {
                dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 226, 166));
                Sky(dc);
                var halo = new RadialGradientBrush(Ink(tint, 78).Color, Ink(tint, 0).Color);
                dc.DrawEllipse(halo, null, Center, 73, 73);
                Dial(dc);
                dc.DrawEllipse(Ink(Color.FromRgb(9, 25, 35), 224), new Pen(Ink(tint, 96), 1), Center, 43, 43);
                var core = new RadialGradientBrush(Ink(tint, 54).Color, Ink(tint, 9).Color);
                dc.DrawEllipse(core, new Pen(Ink(tint, 200), 1.5), Center, 39, 39);

                var text = new FormattedText(glyph, CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight, new Typeface("Segoe MDL2 Assets"), 35, Ink(tint, 255),
                    VisualTreeHelper.GetDpi(chart).PixelsPerDip);
                Geometry symbol = text.BuildGeometry(new Point());
                Rect bounds = symbol.Bounds;
                if (!bounds.IsEmpty)
                {
                    dc.PushTransform(new TranslateTransform(Center.X - bounds.X - bounds.Width / 2,
                                                           Center.Y - bounds.Y - bounds.Height / 2));
                    dc.DrawGeometry(Ink(tint, 255), null, symbol);
                    dc.Pop();
                }
            }
            art.Freeze();
            chart.Children.Add(new Image { Width = 226, Height = 166, Source = new DrawingImage(art) });
        }
    }
}
