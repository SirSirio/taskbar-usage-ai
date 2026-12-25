using System.Collections.Generic;

namespace TaskbarUsage
{
    public enum Fit { Full, Compact, Hidden }

    /// <summary>Where the widget goes in the gap between the last app icon and the tray (physical pixels).</summary>
    public sealed class Placement
    {
        public int X;
        public Fit Fit;

        public static Placement Choose(int appsRight, int trayLeft, int full, int compact, bool byClock, int gap)
        {
            int free = trayLeft - appsRight - 2 * gap;
            Fit fit = full <= free ? Fit.Full : compact <= free ? Fit.Compact : Fit.Hidden;
            if (fit == Fit.Hidden) return new Placement { Fit = fit };
            int width = fit == Fit.Full ? full : compact;
            return new Placement { Fit = fit, X = byClock ? trayLeft - gap - width : appsRight + gap };
        }

        public override string ToString() { return X + "/" + Fit; }
    }

    /// <summary>The free stretch of taskbar right of the app icons.</summary>
    public sealed class Gap
    {
        public struct Item { public string Id, Class; public double Left, Right; }

        public int From;
        /// <summary>Left edge of the Windows widgets button when it sits by the tray, otherwise int.MaxValue.</summary>
        public int To;

        public static Gap Find(IList<Item> items)
        {
            double right = 0, widgets = -1;
            foreach (Item i in items)
            {
                // Windows lists the clock and tray icons here too.
                if ((i.Class ?? "").StartsWith("SystemTray.", System.StringComparison.Ordinal)) continue;
                if (i.Id == "WidgetsButton") widgets = i.Left;
                else if (i.Right > right) right = i.Right;
            }
            if (right <= 0) return null;
            return new Gap { From = (int)right, To = widgets >= right ? (int)widgets : int.MaxValue };
        }

        public override string ToString() { return From + ".." + To; }
    }
}
