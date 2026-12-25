using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media.Imaging;
using WinForms = System.Windows.Forms;

namespace TaskbarUsage
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int W, H; }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte Op, Flags, Alpha, Format; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFO { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, XPpm, YPpm, Used, Important, Colors; }
        [StructLayout(LayoutKind.Sequential)] public struct TRACK { public int Size, Flags; public IntPtr Window; public int Hover; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
        [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] public static extern bool TrackMouseEvent(ref TRACK t);
        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll", SetLastError = true)]
        public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, IntPtr position, ref SIZE size, IntPtr source, ref POINT from, int key, ref BLEND blend, int flags);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO info, int usage, out IntPtr bits, IntPtr section, int offset);
    }

    /// <summary>A small window inside the taskbar, in the gap between the app icons and the tray. It shows an image it is given.</summary>
    sealed class TaskbarHost : WinForms.NativeWindow
    {
        const int WS_CHILD = 0x40000000, WS_CLIPSIBLINGS = 0x04000000;
        const int WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
        const uint SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        const int WM_MOUSEMOVE = 0x200, WM_LBUTTONUP = 0x202, WM_RBUTTONUP = 0x205, WM_MOUSELEAVE = 0x2A3;

        IntPtr taskbar;
        volatile Gap gap;
        volatile bool measuring;
        DateTime measured = DateTime.MinValue;
        string last = "";

        public event Action Clicked, RightClicked, HoverChanged;
        public bool Hover { get; private set; }
        public Fit Fit { get; private set; }
        /// <summary>Widget rectangle on screen, physical pixels.</summary>
        public Native.RECT Bounds { get; private set; }
        /// <summary>Physical pixels per unit on the taskbar.</summary>
        public double Scale { get; private set; }

        public TaskbarHost() { Fit = Fit.Hidden; Scale = 1; }

        /// <summary>Finds room and moves the window there. False while there is nothing to draw on yet.</summary>
        public bool Place(double fullWidth, double compactWidth, bool byClock)
        {
            IntPtr bar = Native.FindWindow("Shell_TrayWnd", null);
            if (bar == IntPtr.Zero) return false; // Explorer is restarting; try again on the next tick.
            if (Handle == IntPtr.Zero || bar != taskbar || !Native.IsWindow(Handle)) Attach(bar);
            Measure();
            Gap room = gap;
            if (room == null) return false;

            Native.RECT b, tray;
            IntPtr trayWindow = Native.FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
            if (trayWindow == IntPtr.Zero || !Native.GetWindowRect(trayWindow, out tray) || !Native.GetWindowRect(bar, out b)) return false;

            Scale = Native.GetDpiForWindow(bar) / 96.0;
            int full = (int)Math.Ceiling(fullWidth * Scale), compact = (int)Math.Ceiling(compactWidth * Scale);
            Placement p = Placement.Choose(room.From, Math.Min(tray.Left, room.To), full, compact, byClock, (int)(6 * Scale));
            Fit = fullWidth <= 0 ? Fit.Hidden : p.Fit;
            if (Fit == Fit.Hidden)
            {
                if (last != "hidden") { Native.ShowWindow(Handle, 0); last = "hidden"; }
                return true;
            }

            int w = Fit == Fit.Full ? full : compact, h = b.Bottom - b.Top;
            Bounds = new Native.RECT { Left = p.X, Top = b.Top, Right = p.X + w, Bottom = b.Bottom };
            string now = p.X + "," + w + "," + h;
            if (now != last) Native.SetWindowPos(Handle, IntPtr.Zero, p.X - b.Left, 0, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            last = now;
            return true;
        }

        /// <summary>Shows a premultiplied BGRA image, transparent where the taskbar should shine through.</summary>
        public void Show(BitmapSource image)
        {
            int w = image.PixelWidth, h = image.PixelHeight;
            var info = new Native.BITMAPINFO { Size = 40, Width = w, Height = -h, Planes = 1, Bits = 32 };
            IntPtr screen = Native.GetDC(IntPtr.Zero), dc = Native.CreateCompatibleDC(screen), bits;
            IntPtr dib = Native.CreateDIBSection(dc, ref info, 0, out bits, IntPtr.Zero, 0);
            IntPtr old = Native.SelectObject(dc, dib);
            try
            {
                image.CopyPixels(new Int32Rect(0, 0, w, h), bits, w * h * 4, w * 4);
                var size = new Native.SIZE { W = w, H = h };
                var from = new Native.POINT();
                var blend = new Native.BLEND { Alpha = 255, Format = 1 };
                Native.UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, dc, ref from, 0, ref blend, 2);
            }
            finally
            {
                Native.SelectObject(dc, old); Native.DeleteObject(dib); Native.DeleteDC(dc); Native.ReleaseDC(IntPtr.Zero, screen);
            }
        }

        void Attach(IntPtr bar)
        {
            Detach();
            taskbar = bar;
            gap = null;
            last = "";
            measured = DateTime.MinValue;
            CreateHandle(new WinForms.CreateParams
            {
                Caption = "Taskbar Usage AI", Parent = bar, Width = 1, Height = 1,
                Style = WS_CHILD | WS_CLIPSIBLINGS, ExStyle = WS_EX_LAYERED | WS_EX_NOACTIVATE
            });
        }

        public void Detach()
        {
            if (Handle == IntPtr.Zero) return;
            if (Native.IsWindow(Handle)) DestroyHandle(); else ReleaseHandle();
        }

        protected override void WndProc(ref WinForms.Message m)
        {
            switch (m.Msg)
            {
                case WM_MOUSEMOVE:
                    if (!Hover)
                    {
                        var t = new Native.TRACK { Flags = 2, Window = Handle };
                        t.Size = Marshal.SizeOf(t);
                        Native.TrackMouseEvent(ref t);
                        SetHover(true);
                    }
                    return;
                case WM_MOUSELEAVE: SetHover(false); return;
                case WM_LBUTTONUP: if (Clicked != null) Clicked(); return;
                case WM_RBUTTONUP: if (RightClicked != null) RightClicked(); return;
            }
            base.WndProc(ref m);
        }

        void SetHover(bool on) { Hover = on; if (HoverChanged != null) HoverChanged(); }

        /// <summary>Finds the free stretch of taskbar, off the UI thread.</summary>
        void Measure()
        {
            if (measuring || DateTime.UtcNow - measured < TimeSpan.FromSeconds(4)) return;
            measuring = true;
            measured = DateTime.UtcNow;
            IntPtr bar = taskbar;
            Task.Run(() => FindGap(bar)).ContinueWith(t =>
            {
                if (t.Status == TaskStatus.RanToCompletion && t.Result != null) gap = t.Result;
                else { var ignored = t.Exception; } // Explorer was busy; keep the last value.
                measuring = false;
            });
        }

        static Gap FindGap(IntPtr bar)
        {
            Native.SetThreadDpiAwarenessContext(new IntPtr(-4)); // real pixels
            AutomationElement frame = AutomationElement.FromHandle(bar).FindFirst(TreeScope.Descendants,
                new PropertyCondition(AutomationElement.AutomationIdProperty, "TaskbarFrame"));
            if (frame == null) return null;
            // Fetch everything in one call to Explorer instead of two calls per icon.
            var cache = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            cache.Add(AutomationElement.BoundingRectangleProperty);
            cache.Add(AutomationElement.ClassNameProperty);
            cache.Add(AutomationElement.AutomationIdProperty);
            AutomationElementCollection icons;
            using (cache.Activate())
                icons = frame.FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition);
            var items = new System.Collections.Generic.List<Gap.Item>();
            for (int i = 0; i < icons.Count; i++)
            {
                AutomationElement.AutomationElementInformation c = icons[i].Cached;
                if (c.BoundingRectangle.IsEmpty) continue;
                items.Add(new Gap.Item { Id = c.AutomationId, Class = c.ClassName, Left = c.BoundingRectangle.Left, Right = c.BoundingRectangle.Right });
            }
            return Gap.Find(items);
        }
    }
}
