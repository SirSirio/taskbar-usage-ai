using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;

namespace TaskbarUsage
{
    public sealed class App
    {
        readonly string root, demo;
        readonly Settings settings = Settings.Load(Settings.DefaultPath);
        readonly Provider claude = new Provider("Claude", true), codex = new Provider("Codex", false);
        readonly Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        TaskbarHost host;
        PanelWindow panel;
        Theme theme;
        System.Windows.Forms.NotifyIcon tray;
        DateTime panelClosed = DateTime.MinValue;
        int ticks;
        readonly ClickPair clicks = new ClickPair(System.Windows.Forms.SystemInformation.DoubleClickTime);
        /// <summary>Holds the panel back for a moment, in case a second click follows.</summary>
        readonly DispatcherTimer openSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        bool refreshing;
        string shown, hiddenNote;

        /// <param name="root">Folder with taskbar-usage-ai.ps1.</param>
        /// <param name="demo">Null for real data, or "safe", "fast", "out" for sample numbers.</param>
        public static void Run(string root, string demo)
        {
            bool first;
            using (new Mutex(true, "taskbar-usage-ai", out first))
            {
                if (!first) return;
                Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
                Native.SetThreadDpiAwarenessContext(new IntPtr(-4));
                new App(root, demo).Start();
            }
        }

        App(string root, string demo) { this.root = root; this.demo = demo; }

        void Start()
        {
            app.DispatcherUnhandledException += (o, e) => { Log(e.Exception); e.Handled = true; };
            theme = new Theme(LightTaskbar());
            host = new TaskbarHost();
            panel = new PanelWindow(settings, SettingsChanged, RefreshNow, Quit, StartsWithWindows, SetStartWithWindows);
            panel.Deactivated += delegate { if (panel.IsVisible) { panelClosed = DateTime.UtcNow; panel.Hide(); } };
            host.Clicked += delegate { app.Dispatcher.BeginInvoke(new Action(WidgetClicked)); };
            host.RightClicked += delegate { app.Dispatcher.BeginInvoke(new Action(TogglePanel)); };
            openSoon.Tick += delegate { openSoon.Stop(); OpenPanel(); };
            host.HoverChanged += Redraw;

            // The installer and uninstaller set this event to close a running copy cleanly.
            var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "taskbar-usage-ai.quit");
            ThreadPool.RegisterWaitForSingleObject(quit, delegate { app.Dispatcher.BeginInvoke(new Action(Quit)); }, null, -1, true);

            var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += delegate { Tick(); };
            timer.Start();
            FetchAll(false);
            Tick();
            app.Run();
            timer.Stop();
            host.Detach();
            if (tray != null) tray.Dispose();
        }

        void Tick()
        {
            if (ticks % 5 == 0) FetchAll(false);
            if (ticks % 5 == 0 && LightTaskbar() != theme.Light) theme = new Theme(!theme.Light);
            if (ticks % 2 == 0) Redraw();
            ticks++;
        }

        void Redraw()
        {
            List<AccountView> accounts = Accounts();
            bool placed = host.Place(WidgetView.WidthFor(accounts.Count, Fit.Full, settings), WidgetView.WidthFor(accounts.Count, Fit.Compact, settings), settings.ByClock);
            if (placed && host.Fit != Fit.Hidden)
            {
                string look = Look(accounts);
                if (look != shown) host.Show(WidgetView.Render(accounts, settings, theme, host.Fit, host.Hover, host.Scale,
                    host.Bounds.Right - host.Bounds.Left, host.Bounds.Bottom - host.Bounds.Top));
                shown = look;
            }
            else shown = null;
            if (panel.IsVisible) panel.Update(accounts, hiddenNote, theme);
            ShowTray(placed && host.Fit == Fit.Hidden);
        }

        /// <summary>Everything that affects the picture, so it is only redrawn when something changed.</summary>
        string Look(List<AccountView> accounts)
        {
            var s = new System.Text.StringBuilder();
            s.Append(host.Handle).Append(host.Fit).Append(host.Hover).Append(host.Scale).Append(host.Bounds.Left).Append(',').Append(host.Bounds.Right).Append(theme.Light);
            s.Append(settings.ShowLeft).Append(settings.ShowTime).Append(settings.ShowMark).Append(settings.Colors).Append(settings.Compact).Append(settings.Bigger);
            foreach (AccountView a in accounts)
                foreach (Pace p in new[] { a.FiveHour, a.Weekly })
                    s.Append(a.Name).Append(a.Stale).Append(p == null ? "-" : p.Used + "/" + p.Level + "/" + Math.Round(p.Elapsed ?? -1) + "/" + (p.Left == null ? "" : Format.Short(p.Left.Value)));
            return s.ToString();
        }

        List<AccountView> Accounts()
        {
            DateTime now = DateTime.UtcNow;
            var list = new List<AccountView>();
            bool hideClaude = demo == null && Login.HideWhenMissing(claude.Missing, settings.ShowCodex, codex.Missing);
            bool hideCodex = demo == null && Login.HideWhenMissing(codex.Missing, settings.ShowClaude, claude.Missing);
            if (settings.ShowClaude && !hideClaude) list.Add(demo != null ? Demo(true, now) : View(claude, true, now));
            if (settings.ShowCodex && !hideCodex) list.Add(demo != null ? Demo(false, now) : View(codex, false, now));
            hiddenNote = settings.ShowClaude && hideClaude ? "Claude is hidden: not signed in to Claude Code."
                : settings.ShowCodex && hideCodex ? "Codex is hidden: not signed in to the Codex app." : null;
            if (refreshing) foreach (AccountView a in list) a.Stale = true;
            return list;
        }

        static AccountView View(Provider p, bool isClaude, DateTime now)
        {
            Limits l = p.Limits ?? new Limits();
            return new AccountView
            {
                Name = p.Name, IsClaude = isClaude, Stale = p.IsStale(now), Error = p.Error, UpdatedUtc = p.UpdatedUtc,
                FiveHour = Pace.Of(l.FiveHour, now), Weekly = Pace.Of(l.Weekly, now)
            };
        }

        AccountView Demo(bool isClaude, DateTime now)
        {
            double five = !isClaude ? (demo == "out" ? 67 : 22) : demo == "out" ? 94 : demo == "fast" ? 71 : 38;
            double week = !isClaude ? 18 : demo == "out" ? 100 : demo == "fast" ? 60 : 52;
            double fiveLeft = !isClaude ? 1.5 : demo == "out" ? 1.25 : 2.5, weekLeft = isClaude ? 62 : 101;
            return new AccountView
            {
                Name = isClaude ? "Claude" : "Codex", IsClaude = isClaude, UpdatedUtc = now,
                FiveHour = Pace.Of(new Limit(five, now.AddHours(fiveLeft), Parse.FiveHours), now),
                Weekly = Pace.Of(new Limit(week, now.AddHours(weekLeft), Parse.Week), now)
            };
        }

        Task FetchAll(bool force)
        {
            var jobs = new List<Task>();
            if (demo != null) return Task.WhenAll(jobs);
            // On a pool thread: file, proxy and network work must not block the thread the taskbar depends on.
            foreach (Provider p in new[] { settings.ShowClaude ? claude : null, settings.ShowCodex ? codex : null })
            {
                if (p == null) continue;
                Provider provider = p;
                jobs.Add(Task.Run(() => provider.FetchIfDue(DateTime.UtcNow, force)));
            }
            return Task.WhenAll(jobs);
        }

        void SettingsChanged()
        {
            settings.Save(Settings.DefaultPath);
            FetchAll(false);
            Redraw();
        }

        /// <summary>Asks for new numbers and dims the old ones meanwhile, long enough to notice.</summary>
        async void RefreshNow()
        {
            if (refreshing) return;
            refreshing = true;
            Redraw();
            try { await Task.WhenAll(FetchAll(true), Task.Delay(500)); }
            finally { refreshing = false; }
            Redraw();
        }

        /// <summary>One click opens or closes the panel; a double-click refreshes.</summary>
        void WidgetClicked()
        {
            if (clicks.IsSecond(DateTime.UtcNow)) { openSoon.Stop(); panel.Hide(); RefreshNow(); }
            else if (PanelWasOpen()) panel.Hide();
            else openSoon.Start();
        }

        /// <summary>The click that lands on the widget already closed the panel by taking focus away.</summary>
        bool PanelWasOpen() { return panel.IsVisible || DateTime.UtcNow - panelClosed < TimeSpan.FromMilliseconds(300); }

        void TogglePanel()
        {
            if (PanelWasOpen()) panel.Hide(); else OpenPanel();
        }

        void OpenPanel()
        {
            panel.Update(Accounts(), hiddenNote, theme);
            Rect area = SystemParameters.WorkArea;
            double wpf = SystemParameters.PrimaryScreenWidth / System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width;
            double center = host.Fit == Fit.Hidden ? area.Right : (host.Bounds.Left + host.Bounds.Right) / 2.0 * wpf;
            panel.ShowAbove(center, area.Bottom);
        }

        /// <summary>A tray icon appears only while the taskbar is too full for the widget.</summary>
        void ShowTray(bool show)
        {
            if (tray == null)
            {
                if (!show) return;
                tray = new System.Windows.Forms.NotifyIcon { Icon = new System.Drawing.Icon(Path.Combine(root, "assets", "icon.ico")), Text = "Taskbar Usage AI" };
                tray.MouseUp += delegate { TogglePanel(); };
            }
            if (tray.Visible != show) tray.Visible = show;
        }

        static bool LightTaskbar()
        {
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "SystemUsesLightTheme", 0);
            return v is int && (int)v == 1;
        }

        static string ShortcutPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "taskbar-usage-ai.lnk"); }
        }

        static bool StartsWithWindows() { return File.Exists(ShortcutPath); }

        void SetStartWithWindows(bool on)
        {
            if (!on) { File.Delete(ShortcutPath); return; }
            File.Copy(Path.Combine(root, "taskbar-usage-ai.lnk"), ShortcutPath, true);
        }

        void Quit() { panel.Hide(); app.Shutdown(); }

        static void Log(Exception e)
        {
            try
            {
                string file = Path.Combine(Path.GetDirectoryName(Settings.DefaultPath), "errors.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                if (File.Exists(file) && new FileInfo(file).Length > 200000) File.Delete(file);
                File.AppendAllText(file, DateTime.Now.ToString("s") + " " + e + Environment.NewLine);
            }
            catch (Exception) { }
        }
    }
}
