using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace TaskbarUsage
{
    public enum Level { Green, Yellow, Red }

    /// <summary>One usage limit as the provider reports it.</summary>
    public sealed class Limit
    {
        public readonly double Used;
        public readonly DateTime? ResetUtc;
        public readonly TimeSpan Length;

        public Limit(double used, DateTime? resetUtc, TimeSpan length)
        {
            Used = Math.Max(0, Math.Min(100, used));
            ResetUtc = resetUtc;
            Length = length;
        }
    }

    public sealed class Limits
    {
        public Limit FiveHour;
        public Limit Weekly;
    }

    /// <summary>Usage compared with the clock.</summary>
    public sealed class Pace
    {
        // Right after a reset any small burst projects to a huge number, so count at least this much time as elapsed.
        const double MinElapsedShare = 0.10;

        public double Used;
        /// <summary>Share of the window already gone, 0-100: where the mark goes. Null when the window is not running.</summary>
        public double? Elapsed;
        public double Projected;
        public Level Level;
        public TimeSpan? Left;
        public TimeSpan? RunsOutIn;

        public static Pace Of(Limit limit, DateTime nowUtc)
        {
            if (limit == null) return null;
            if (limit.ResetUtc == null)
                return new Pace { Used = limit.Used, Projected = limit.Used, Level = limit.Used >= 100 ? Level.Red : Level.Green };

            TimeSpan left = limit.ResetUtc.Value - nowUtc;
            if (left <= TimeSpan.Zero) return new Pace();

            double share = Math.Max(0, Math.Min(1, 1 - left.TotalSeconds / limit.Length.TotalSeconds));
            double rateShare = Math.Max(MinElapsedShare, share);
            double projected = limit.Used / rateShare;
            Pace p = new Pace
            {
                Used = limit.Used,
                Elapsed = share * 100,
                Projected = projected,
                Left = left,
                Level = limit.Used >= 100 || projected > 100 ? Level.Red : projected > 90 ? Level.Yellow : Level.Green
            };
            if (p.Level == Level.Red && limit.Used < 100)
            {
                double seconds = (100 - limit.Used) * rateShare * limit.Length.TotalSeconds / limit.Used;
                if (seconds < left.TotalSeconds) p.RunsOutIn = TimeSpan.FromSeconds(seconds);
            }
            return p;
        }
    }

    public static class Format
    {
        public static string Left(TimeSpan t)
        {
            long minutes = Math.Max(1, (long)Math.Round(t.TotalMinutes));
            long days = minutes / 1440, hours = minutes % 1440 / 60, mins = minutes % 60;
            if (days > 0) return days + "d " + hours + "h";
            if (hours > 0) return hours + "h " + mins.ToString("00") + "m";
            return mins + "m";
        }

        /// <summary>Tighter form for the taskbar: "2h 05".</summary>
        public static string Short(TimeSpan t)
        {
            string s = Left(t);
            return s.Contains("h ") ? s.TrimEnd('m') : s;
        }

        public static string Forecast(Pace p)
        {
            if (p.Used >= 100) return "Limit reached.";
            if (p.Left == null) return "Not started yet.";
            if (p.RunsOutIn != null)
                return "Runs out in " + Left(p.RunsOutIn.Value) + ", " + Left(p.Left.Value - p.RunsOutIn.Value) + " before the reset.";
            string about = "About " + Math.Round(Math.Min(100, p.Projected)) + "% used by the reset.";
            return (p.Level == Level.Green ? "On pace. " : "Close. ") + about;
        }
    }

    /// <summary>Tells a double-click from two single ones.</summary>
    public sealed class ClickPair
    {
        readonly double limitMs;
        DateTime? first;

        public ClickPair(double limitMs) { this.limitMs = limitMs; }

        public bool IsSecond(DateTime now)
        {
            bool second = first != null && (now - first.Value).TotalMilliseconds <= limitMs;
            first = second ? (DateTime?)null : now;
            return second;
        }
    }

    public static class Json
    {
        public static Dictionary<string, object> Object(string text)
        {
            var o = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 }.DeserializeObject(text) as Dictionary<string, object>;
            if (o == null) throw new FormatException("Not a JSON object.");
            return o;
        }

        public static object Get(Dictionary<string, object> o, string key)
        {
            object v;
            return o != null && o.TryGetValue(key, out v) ? v : null;
        }

        public static Dictionary<string, object> Child(Dictionary<string, object> o, string key)
        {
            return Get(o, key) as Dictionary<string, object>;
        }

        public static double Number(object v)
        {
            return v == null ? 0 : Convert.ToDouble(v, CultureInfo.InvariantCulture);
        }
    }

    public static class Parse
    {
        public static readonly TimeSpan FiveHours = TimeSpan.FromHours(5);
        public static readonly TimeSpan Week = TimeSpan.FromDays(7);
        public static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static Limits Claude(string json)
        {
            var root = Json.Object(json);
            if (!root.ContainsKey("five_hour") && !root.ContainsKey("seven_day")) throw new FormatException("No limits in the reply.");
            return new Limits
            {
                FiveHour = ClaudeWindow(Json.Child(root, "five_hour"), FiveHours),
                Weekly = ClaudeWindow(Json.Child(root, "seven_day"), Week)
            };
        }

        static Limit ClaudeWindow(Dictionary<string, object> w, TimeSpan length)
        {
            string reset = Json.Get(w, "resets_at") as string;
            DateTime? utc = null;
            if (!string.IsNullOrEmpty(reset))
                utc = DateTimeOffset.Parse(reset, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal).UtcDateTime;
            return new Limit(Json.Number(Json.Get(w, "utilization")), utc, length);
        }

        public static Limits Codex(string json)
        {
            var rate = Json.Child(Json.Object(json), "rate_limit");
            if (rate == null) throw new FormatException("No limits in the reply.");
            var limits = new Limits();
            foreach (string key in new[] { "primary_window", "secondary_window" })
            {
                var w = Json.Child(rate, key);
                if (w == null) continue;
                // Some plans have only a weekly window and send it first, so go by length and not by position.
                double seconds = Json.Number(Json.Get(w, "limit_window_seconds"));
                bool weekly = seconds > 0 ? seconds > 86400 : key == "secondary_window";
                object reset = Json.Get(w, "reset_at");
                var limit = new Limit(
                    Json.Number(Json.Get(w, "used_percent")),
                    reset == null ? (DateTime?)null : Epoch.AddSeconds(Json.Number(reset)),
                    seconds > 0 ? TimeSpan.FromSeconds(seconds) : weekly ? Week : FiveHours);
                if (weekly) limits.Weekly = limit; else limits.FiveHour = limit;
            }
            return limits;
        }
    }
}
