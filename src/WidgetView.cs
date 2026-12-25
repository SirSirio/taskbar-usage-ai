using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TaskbarUsage
{
    /// <summary>Colours for the dark or light taskbar.</summary>
    public sealed class Theme
    {
        public readonly bool Light;
        public readonly Brush Ink, Ink2, Track, Calm, Mark, MarkRing, Line, Hover, Claude, Codex, Panel, Border;
        readonly Brush green, yellow, red;

        public Theme(bool light)
        {
            Light = light;
            Ink = B(light ? "#FF1B1B1B" : "#FFF2F2F3");
            Ink2 = B(light ? "#FF5C5C5C" : "#FFB4B6BC");
            Track = B(light ? "#30000000" : "#30FFFFFF");
            Calm = B(light ? "#FF70747C" : "#FFD5D8DE");
            Mark = B(light ? "#FF000000" : "#FFFFFFFF");
            MarkRing = B(light ? "#FFF3F3F3" : "#FF202124");
            Line = B(light ? "#22000000" : "#22FFFFFF");
            Hover = B(light ? "#14000000" : "#14FFFFFF");
            Claude = B(light ? "#FFB8532F" : "#FFD97757");
            Codex = B(light ? "#FF0B7F63" : "#FF10A37F");
            Panel = B(light ? "#FFF9F9F9" : "#FF26272B");
            Border = B(light ? "#FFD6D6D6" : "#FF3A3C41");
            green = B(light ? "#FF0A8A1E" : "#FF3FBF52");
            yellow = B(light ? "#FF9A6500" : "#FFFBB315");
            red = B(light ? "#FFC22F30" : "#FFF0605F");
        }

        public Brush ForLevel(Level l) { return l == Level.Red ? red : l == Level.Yellow ? yellow : green; }

        static Brush B(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }
    }

    public static class Draw
    {
        static readonly FontFamily Font = new FontFamily("Segoe UI Variable Text, Segoe UI");

        public static FormattedText Text(string s, double size, FontWeight weight, Brush brush, double scale)
        {
            return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                new Typeface(Font, FontStyles.Normal, weight, FontStretches.Normal), size, brush, scale);
        }

        /// <summary>Draws text with its start and baseline on whole pixels.</summary>
        public static void TextAt(DrawingContext dc, FormattedText text, double x, double baseline, double scale)
        {
            dc.DrawText(text, new Point(Snap(x, scale), Snap(baseline, scale) - text.Baseline));
        }

        /// <param name="over">How far the mark reaches past the bar, above and below.</param>
        /// <param name="scale">Pixels per unit, to keep edges sharp.</param>
        public static void Bar(DrawingContext dc, Rect r, Pace p, Settings s, Theme t, double over, double scale)
        {
            r = new Rect(new Point(Snap(r.X, scale), Snap(r.Y, scale)), new Size(Snap(r.Width, scale), Snap(r.Height, scale)));
            over = Snap(over, scale);
            double radius = r.Height / 2;
            dc.DrawRoundedRectangle(t.Track, null, r, radius, radius);
            if (p == null) return;
            double fill = (s.ShowLeft ? 100 - p.Used : p.Used) / 100 * r.Width;
            if (fill > 0)
            {
                dc.PushClip(new RectangleGeometry(r, radius, radius));
                dc.DrawRoundedRectangle(s.Colors ? t.ForLevel(p.Level) : t.Calm, null, new Rect(r.X, r.Y, Math.Max(fill, r.Height), r.Height), radius, radius);
                dc.Pop();
            }
            if (s.ShowMark && p.Elapsed != null)
            {
                double at = (s.ShowLeft ? 100 - p.Elapsed.Value : p.Elapsed.Value) / 100 * r.Width;
                double wide = Snap(2, scale), ring = Snap(1.5, scale);
                double x = Snap(r.X + Math.Max(0, Math.Min(r.Width - wide, at - wide / 2)), scale);
                dc.DrawRoundedRectangle(t.MarkRing, null, new Rect(x - ring, r.Y - over, wide + 2 * ring, r.Height + 2 * over), 2, 2);
                dc.DrawRoundedRectangle(t.Mark, null, new Rect(x, r.Y - over, wide, r.Height + 2 * over), 1, 1);
            }
        }

        public static double Snap(double v, double scale) { return Math.Round(v * scale, MidpointRounding.AwayFromZero) / scale; }

        public static string Percent(Pace p, Settings s)
        {
            return p == null ? "–" : Math.Round(s.ShowLeft ? 100 - p.Used : p.Used) + "%";
        }
    }

    public sealed class AccountView
    {
        public string Name;
        public bool IsClaude, Stale;
        public Pace FiveHour, Weekly;
        public string Error;
        public DateTime? UpdatedUtc;
    }

    /// <summary>
    /// Vertical name, then the 5h and weekly cells. 48 units high.
    /// Compact: 5h above weekly, small. Wide: side by side, large.
    /// </summary>
    public static class WidgetView
    {
        const double H = 48, Pad = 7, NameW = 12, NameGap = 8, CellGap = 13, Sep = 23;
        const double SmallNameGap = 6, SmallSep = 19;

        static double Cell(Fit f, bool small)
        {
            if (small) return f == Fit.Full ? 64 : 34;
            return f == Fit.Full ? 68 : 38;
        }

        /// <summary>The compact layout has two rows, so the taskbar leaves it less room to grow.</summary>
        static double Zoom(Settings s) { return !s.Bigger ? 1 : s.Compact ? 1.15 : 1.25; }

        public static double WidthFor(int accounts, Fit f, Settings settings)
        {
            if (accounts == 0) return 0;
            bool small = settings.Compact;
            double cell = Cell(f, small);
            return Zoom(settings) * (2 * Pad + (small
                ? accounts * (NameW + SmallNameGap + cell) + (accounts - 1) * SmallSep
                : accounts * (NameW + NameGap + 2 * cell + CellGap) + (accounts - 1) * Sep));
        }

        /// <summary>The widget as an image, at exact taskbar pixels.</summary>
        public static BitmapSource Render(List<AccountView> accounts, Settings settings, Theme theme, Fit fit, bool hover, double scale, int pixelWidth, int pixelHeight)
        {
            scale *= Zoom(settings);
            double width = pixelWidth / scale, height = pixelHeight / scale;
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                // Nearly transparent fill, so the whole area takes clicks.
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(2, 128, 128, 128)), null, new Rect(0, 0, width, height));
                if (hover) dc.DrawRoundedRectangle(theme.Hover, null, new Rect(0, 4, width, height - 8), 4, 4);
                double up = settings.Bigger && settings.Compact ? 1.2 : 0; // the two rows sit a little low
                dc.PushTransform(new TranslateTransform(0, Draw.Snap((height - H) / 2 - up, scale)));
                Paint(dc, accounts, settings, theme, fit, scale);
            }
            var image = new RenderTargetBitmap(pixelWidth, pixelHeight, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            image.Render(visual);
            return image;
        }

        static void Paint(DrawingContext dc, List<AccountView> accounts, Settings settings, Theme theme, Fit fit, double scale)
        {

            bool small = settings.Compact;
            double x = Pad, cell = Cell(fit, small), sep = small ? SmallSep : Sep;
            for (int i = 0; i < accounts.Count; i++)
            {
                AccountView a = accounts[i];
                if (i > 0)
                {
                    dc.DrawRectangle(theme.Line, null, new Rect(Draw.Snap(x + sep / 2 - 0.5, scale), Draw.Snap(small ? 8 : 12, scale), Draw.Snap(1, scale), Draw.Snap(small ? 32 : 24, scale)));
                    x += sep;
                }
                FormattedText name = Draw.Text(a.Name, 10.5, FontWeights.SemiBold, a.IsClaude ? theme.Claude : theme.Codex, scale);
                dc.PushTransform(new RotateTransform(-90, x + NameW / 2, H / 2));
                dc.DrawText(name, new Point(x + NameW / 2 - name.Width / 2, H / 2 - name.Height / 2));
                dc.Pop();
                x += NameW + (small ? SmallNameGap : NameGap);

                dc.PushOpacity(a.Stale ? 0.45 : 1);
                if (small)
                {
                    DrawCell(dc, x, cell, a.FiveHour, settings, theme, fit, scale, 11.5, 10, 14, 17.4, 3.4, 2);
                    DrawCell(dc, x, cell, a.Weekly, settings, theme, fit, scale, 11.5, 10, 35.6, 39, 3.4, 2);
                }
                else
                {
                    DrawCell(dc, x, cell, a.FiveHour, settings, theme, fit, scale, 13.5, 10.5, 24, 31, 5, 3);
                    x += cell + CellGap;
                    DrawCell(dc, x, cell, a.Weekly, settings, theme, fit, scale, 13.5, 10.5, 24, 31, 5, 3);
                }
                x += cell;
                dc.Pop();
            }
        }

        static void DrawCell(DrawingContext dc, double x, double w, Pace p, Settings settings, Theme theme, Fit fit, double scale,
            double percentSize, double timeSize, double baseline, double barTop, double barHeight, double markOver)
        {
            Brush ink = p != null && settings.Colors && p.Level != Level.Green ? theme.ForLevel(p.Level) : theme.Ink;
            // Measured from the bar, so both rows keep the same gap at every scale.
            baseline = Draw.Snap(barTop, scale) - Draw.Snap(barTop - baseline, scale);
            FormattedText percent = Draw.Text(Draw.Percent(p, settings), percentSize, FontWeights.SemiBold, ink, scale);
            Draw.TextAt(dc, percent, x, baseline, scale);
            if (fit == Fit.Full && settings.ShowTime && p != null && p.Left != null)
            {
                FormattedText left = Draw.Text(Format.Short(p.Left.Value), timeSize, FontWeights.Normal, theme.Ink2, scale);
                Draw.TextAt(dc, left, x + w - left.Width - 0.5 / scale, baseline, scale); // rounded down, to end with the bar
            }
            Draw.Bar(dc, new Rect(x, barTop, w, barHeight), p, settings, theme, markOver, scale);
        }
    }
}
