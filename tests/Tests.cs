using System;
using System.IO;

namespace TaskbarUsage
{
    public static class Tests
    {
        static int failed, passed;
        static readonly DateTime Now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);
        static readonly TimeSpan H5 = TimeSpan.FromHours(5), D7 = TimeSpan.FromDays(7);

        static void Eq(string name, object expected, object actual)
        {
            if (Equals(expected, actual)) { passed++; return; }
            failed++;
            Console.WriteLine("FAIL " + name + ": expected <" + expected + "> got <" + actual + ">");
        }

        static Pace P(double used, double hoursLeft, TimeSpan length)
        {
            return Pace.Of(new Limit(used, Now.AddHours(hoursLeft), length), Now);
        }

        public static int Main()
        {
            // Results must not depend on the language of Windows.
            foreach (string c in new[] { "en-US", "da-DK", "tr-TR", "ar-SA", "th-TH", "fa-IR" })
            {
                System.Threading.Thread.CurrentThread.CurrentCulture = new System.Globalization.CultureInfo(c);
                All();
            }
            Console.WriteLine(passed + " passed, " + failed + " failed");
            return failed == 0 ? 0 : 1;
        }

        static void All()
        {
            // Mark position
            Eq("mark is in the middle after 2.5h of 5h", 50.0, P(10, 2.5, H5).Elapsed.Value);
            Eq("weekly mark", 25.0, P(10, 126, D7).Elapsed.Value);

            // Levels
            Eq("safe", Level.Green, P(38, 2.5, H5).Level);
            Eq("exactly 90 projected is still green", Level.Green, P(45, 2.5, H5).Level);
            Eq("close", Level.Yellow, P(48, 2.5, H5).Level);
            Eq("exactly 100 projected is yellow", Level.Yellow, P(50, 2.5, H5).Level);
            Eq("runs out", Level.Red, P(60, 2.5, H5).Level);
            Eq("limit reached", Level.Red, P(100, 0.01, H5).Level);
            Eq("small burst after reset is not an alarm", Level.Green, P(7, 4.86, H5).Level);
            Eq("big burst after reset is an alarm", Level.Red, P(20, 4.86, H5).Level);

            // Forecast
            Eq("run-out time", TimeSpan.FromHours(1.25), P(66.666666666666666, 2.5, H5).RunsOutIn.Value.Subtract(TimeSpan.FromTicks(P(66.666666666666666, 2.5, H5).RunsOutIn.Value.Ticks % TimeSpan.TicksPerMinute)));
            Eq("no run-out when safe", null, P(38, 2.5, H5).RunsOutIn);
            Eq("forecast safe", "On pace. About 76% used by the reset.", Format.Forecast(P(38, 2.5, H5)));
            Eq("forecast red", "Runs out in 1h 40m, 50m before the reset.", Format.Forecast(P(60, 2.5, H5)));
            Eq("forecast reached", "Limit reached.", Format.Forecast(P(100, 2.5, H5)));
            Eq("forecast idle", "Not started yet.", Format.Forecast(Pace.Of(new Limit(0, null, H5), Now)));

            // Missing, idle and passed windows
            Pace idle = Pace.Of(new Limit(0, null, H5), Now);
            Eq("idle has no mark", null, idle.Elapsed);
            Eq("idle is green", Level.Green, idle.Level);
            Pace past = Pace.Of(new Limit(80, Now.AddMinutes(-1), H5), Now);
            Eq("after the reset shows zero", 0.0, past.Used);
            Eq("after the reset no mark", null, past.Elapsed);
            Eq("null limit", null, Pace.Of(null, Now));
            Eq("full without a reset time is red", Level.Red, Pace.Of(new Limit(100, null, H5), Now).Level);
            Eq("reset further away than the window clamps the mark", 0.0, P(1, 5.2, H5).Elapsed.Value);

            // Time text
            Eq("days", "2d 14h", Format.Left(new TimeSpan(2, 14, 20, 0)));
            Eq("hours", "2h 05m", Format.Left(new TimeSpan(2, 5, 0)));
            Eq("minutes", "12m", Format.Left(TimeSpan.FromMinutes(12.4)));
            Eq("under a minute", "1m", Format.Left(TimeSpan.FromSeconds(20)));

            Eq("widget hours", "2h 05", Format.Short(new TimeSpan(2, 5, 0)));
            Eq("widget days", "2d 14h", Format.Short(new TimeSpan(2, 14, 20, 0)));

            // Claude replies
            Limits c = Parse.Claude("{\"five_hour\":{\"utilization\":1.0,\"resets_at\":\"2026-12-24T17:20:00+00:00\"},\"seven_day\":{\"utilization\":24.0,\"resets_at\":\"2026-12-27T14:00:00+00:00\"}}");
            Eq("claude 5h", 1.0, c.FiveHour.Used);
            Eq("claude reset is UTC", new DateTime(2026, 12, 24, 17, 20, 0, DateTimeKind.Utc), c.FiveHour.ResetUtc.Value);
            Eq("claude weekly", 24.0, c.Weekly.Used);
            c = Parse.Claude("{\"five_hour\":null,\"seven_day\":{\"utilization\":24,\"resets_at\":null}}");
            Eq("claude no active 5h", 0.0, c.FiveHour.Used);
            Eq("claude null reset", null, c.Weekly.ResetUtc);

            // Codex replies
            Limits x = Parse.Codex("{\"rate_limit\":{\"primary_window\":{\"used_percent\":7,\"limit_window_seconds\":18000,\"reset_at\":1798148929},\"secondary_window\":{\"used_percent\":31,\"limit_window_seconds\":604800,\"reset_at\":1798464830}}}");
            Eq("codex 5h", 7.0, x.FiveHour.Used);
            Eq("codex weekly", 31.0, x.Weekly.Used);
            Eq("codex reset", new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(1798148929), x.FiveHour.ResetUtc.Value);
            x = Parse.Codex("{\"rate_limit\":{\"primary_window\":{\"used_percent\":31,\"limit_window_seconds\":604800,\"reset_at\":1798464830},\"secondary_window\":null}}");
            Eq("codex weekly-only goes to the weekly slot", 31.0, x.Weekly.Used);
            Eq("codex weekly-only has no 5h", null, x.FiveHour);
            Throws("garbage reply", () => Parse.Codex("<html>"));
            Throws("reply without limits", () => Parse.Claude("{\"error\":\"x\"}"));

            // Back-off
            Eq("first failure", TimeSpan.FromMinutes(5), Backoff.Next(1, null));
            Eq("fourth failure", TimeSpan.FromMinutes(30), Backoff.Next(9, null));
            Eq("server's wait wins", TimeSpan.FromMinutes(60), Backoff.Next(1, TimeSpan.FromMinutes(60)));

            // Logins
            Login l = Login.Claude("{\"claudeAiOauth\":{\"accessToken\":\"t\",\"expiresAt\":" + Ms(Now.AddHours(1)) + "}}", Now);
            Eq("valid login", null, l.Problem);
            l = Login.Claude("{\"claudeAiOauth\":{\"accessToken\":\"t\",\"expiresAt\":" + Ms(Now.AddHours(-1)) + "}}", Now);
            Eq("expired login", "Login expired. Use Claude Code once to renew it.", l.Problem);
            Eq("claude signed out", "Not signed in. Sign in to Claude Code.", Login.Claude("{}", Now).Problem);
            Eq("codex signed out", "Not signed in. Sign in to the Codex app.", Login.Codex("{\"tokens\":null}").Problem);
            Eq("codex login", "acc", Login.Codex("{\"tokens\":{\"access_token\":\"t\",\"account_id\":\"acc\"}}").AccountId);

            // Placement (physical pixels)
            Eq("by the clock", "940/Full", Placement.Choose(743, 1464, 516, 380, true, 8).ToString());
            Eq("by the apps", "751/Full", Placement.Choose(743, 1464, 516, 380, false, 8).ToString());
            Eq("less room drops the times", "1076/Compact", Placement.Choose(1000, 1464, 516, 380, true, 8).ToString());
            Eq("no room hides", "0/Hidden", Placement.Choose(1200, 1464, 516, 380, true, 8).ToString());

            // Only one of the two apps in use
            Eq("signed out is known", true, Login.Claude("{}", Now).Missing);
            Eq("expired is not signed out", false, Login.Claude("{\"claudeAiOauth\":{\"accessToken\":\"t\",\"expiresAt\":1}}", Now).Missing);
            Eq("hide the app that is not in use", true, Login.HideWhenMissing(true, true, false));
            Eq("both missing: show both, so the panel can explain", false, Login.HideWhenMissing(true, true, true));
            Eq("the only one switched on stays", false, Login.HideWhenMissing(true, false, false));
            Eq("signed in stays", false, Login.HideWhenMissing(false, true, true));

            // Free room on the taskbar
            Eq("left-aligned icons", "743..2147483647", Gap.Find(new[] { I("StartButton", "ToggleButton", 0, 83), I("Appid: x", "Taskbar.TaskListButtonAutomationPeer", 677, 743), I("SystemTrayIcon", "SystemTray.NormalButton", 1470, 1500) }).ToString());
            Eq("widgets button by the clock", "743..1300", Gap.Find(new[] { I("Appid: x", "b", 677, 743), I("WidgetsButton", "ToggleButton", 1300, 1460) }).ToString());
            Eq("widgets button on the far left", "1200..2147483647", Gap.Find(new[] { I("WidgetsButton", "ToggleButton", 0, 160), I("StartButton", "ToggleButton", 700, 760), I("Appid: x", "b", 1100, 1200) }).ToString());
            Eq("nothing found", null, Gap.Find(new Gap.Item[0]));

            // Drawing at every common screen scaling
            foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2, 3 })
                foreach (bool compact in new[] { true, false })
                    Eq("draws at " + scale + (compact ? " compact" : " wide"), true, Draws(scale, compact));
            foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2 })
                Eq("text stands on a whole pixel at " + scale, true, TextIsSharp(scale));

            // The panel, closed and with its settings open
            foreach (double scale in new[] { 1, 1.25, 1.5, 1.75, 2 })
                foreach (bool open in new[] { false, true })
                {
                    double height;
                    Eq("no letters cut off at " + scale + (open ? " in settings" : ""), "", CutOff(scale, open, out height));
                    Eq("fits a small screen at " + scale + (open ? " in settings" : ""), true, height < 550);
                }

            // Double-click
            ClickPair k = new ClickPair(500);
            Eq("first click", false, k.IsSecond(Now));
            Eq("second click in time", true, k.IsSecond(Now.AddMilliseconds(400)));
            Eq("third click starts over", false, k.IsSecond(Now.AddMilliseconds(600)));
            Eq("too slow is two single clicks", false, k.IsSecond(Now.AddMilliseconds(1200)));

            // Settings
            string dir = Path.Combine(Path.GetTempPath(), "taskbar-usage-ai-tests-" + Guid.NewGuid().ToString("N"));
            string file = Path.Combine(dir, "settings.json");
            Eq("defaults", true, Settings.Load(file).ShowMark);
            Settings s = new Settings(); s.ShowMark = false; s.ShowLeft = true; s.Save(file);
            Eq("saved", false, Settings.Load(file).ShowMark);
            Eq("saved 2", true, Settings.Load(file).ShowLeft);
            File.WriteAllText(file, "{\"ShowMark\":false}");
            Eq("older settings file gets the compact layout", true, Settings.Load(file).Compact);
            File.WriteAllText(file, "{\"ShowMark\":false,\"Bigger\":true}");
            Eq("a setting that no longer exists is ignored", false, Settings.Load(file).ShowMark);
            Eq("older settings file keeps its choices", false, Settings.Load(file).ShowMark);
            File.WriteAllText(file, "{broken");
            Eq("broken file gives defaults", true, Settings.Load(file).ShowMark);
            File.Delete(file); Directory.Delete(dir);

        }

        static Gap.Item I(string id, string cls, double left, double right) { return new Gap.Item { Id = id, Class = cls, Left = left, Right = right }; }

        static bool Draws(double scale, bool compact)
        {
            var a = new System.Collections.Generic.List<AccountView> { new AccountView { Name = "Claude", IsClaude = true, FiveHour = P(60, 2.5, H5), Weekly = P(20, 60, D7) } };
            int w = (int)Math.Ceiling(WidgetView.WidthFor(1, Fit.Full, compact) * scale), h = (int)(48 * scale);
            var image = WidgetView.Render(a, new Settings { Compact = compact }, new Theme(false), Fit.Full, false, scale, w, h);
            var px = new byte[w * h * 4];
            image.CopyPixels(px, w * 4, 0);
            int solid = 0, edge = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i + 3] > 200) solid++;
                int y = i / 4 / w;
                if (px[i + 3] > 200 && (y == 0 || y == h - 1)) edge++;
            }
            return image.PixelWidth == w && solid > 200 * scale * scale && edge == 0; // something drawn, nothing cut off
        }

        /// <summary>The flat foot of a 1 ends exactly at the baseline: strong row above it, nothing below.</summary>
        static bool TextIsSharp(double scale)
        {
            var v = new System.Windows.Media.DrawingVisual();
            using (var dc = v.RenderOpen()) Draw.TextAt(dc, Draw.Text("1", 11.5, System.Windows.FontWeights.SemiBold, System.Windows.Media.Brushes.White, scale), 2.3, 14.2, scale);
            var image = new System.Windows.Media.Imaging.RenderTargetBitmap(40, 60, 96 * scale, 96 * scale, System.Windows.Media.PixelFormats.Pbgra32);
            image.Render(v);
            var px = new byte[40 * 60 * 4];
            image.CopyPixels(px, 160, 0);
            int foot = (int)Math.Round(14.2 * scale), above = 0, below = 0;
            for (int x = 0; x < 40; x++) { above = Math.Max(above, px[(foot - 1) * 160 + x * 4 + 3]); below = Math.Max(below, px[foot * 160 + x * 4 + 3]); }
            return above > 200 && below < 30;
        }

        static PanelWindow Panel()
        {
            var a = new System.Collections.Generic.List<AccountView>();
            foreach (bool claude in new[] { true, false })
                a.Add(new AccountView { Name = claude ? "Claude" : "Codex", IsClaude = claude, UpdatedUtc = Now, FiveHour = P(60, 2.5, H5), Weekly = P(20, 60, D7) });
            var p = new PanelWindow(new Settings(), delegate { }, delegate { }, delegate { }, () => false, b => { });
            p.Update(a, null, new Theme(false));
            return p;
        }

        /// <summary>The texts that get less room than they need.</summary>
        static string CutOff(double scale, bool settingsOpen, out double height)
        {
            PanelWindow p = Panel();
            if (settingsOpen) p.ToggleSettings();
            var content = (System.Windows.FrameworkElement)p.Content;
            p.Content = null;
            var host = new System.Windows.Controls.Border { Child = content, Width = p.Width, UseLayoutRounding = true };
            System.Windows.Media.TextOptions.SetTextFormattingMode(host, System.Windows.Media.TextOptions.GetTextFormattingMode(p));
            System.Windows.Controls.TextBlock.SetFontFamily(host, p.FontFamily);
            System.Windows.Media.VisualTreeHelper.SetRootDpi(host, new System.Windows.DpiScale(scale, scale));
            host.Measure(new System.Windows.Size(p.Width, 3000));
            host.Arrange(new System.Windows.Rect(host.DesiredSize));
            host.UpdateLayout();
            height = host.ActualHeight;
            var cut = new System.Collections.Generic.List<string>();
            FindCut(host, cut);
            return string.Join(", ", cut);
        }

        static void FindCut(System.Windows.DependencyObject o, System.Collections.Generic.List<string> cut)
        {
            var text = o as System.Windows.Controls.TextBlock;
            if (text != null && System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(text) != null) cut.Add(text.Text);
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++) FindCut(System.Windows.Media.VisualTreeHelper.GetChild(o, i), cut);
        }

        static string Ms(DateTime utc) { return ((long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds).ToString(); }
        static void Throws(string name, Action a)
        {
            try { a(); } catch (Exception) { passed++; return; }
            failed++; Console.WriteLine("FAIL " + name + ": no error raised");
        }
    }
}
