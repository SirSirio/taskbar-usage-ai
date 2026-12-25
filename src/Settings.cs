using System;
using System.IO;
using System.Web.Script.Serialization;

namespace TaskbarUsage
{
    public sealed class Settings
    {
        public bool ShowClaude { get; set; }
        public bool ShowCodex { get; set; }
        /// <summary>Show what is left instead of what is used.</summary>
        public bool ShowLeft { get; set; }
        public bool ShowTime { get; set; }
        public bool ShowMark { get; set; }
        public bool Colors { get; set; }
        /// <summary>5h above weekly in small cells, about half as wide.</summary>
        public bool Compact { get; set; }
        /// <summary>Larger widget and panel.</summary>
        public bool Bigger { get; set; }
        /// <summary>Sit by the clock; otherwise right after the app icons.</summary>
        public bool ByClock { get; set; }

        internal double PanelZoom { get { return Bigger ? 1.2 : 1; } }

        public Settings()
        {
            ShowClaude = ShowCodex = ShowTime = ShowMark = Colors = Compact = ByClock = true;
        }

        public static string DefaultPath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "taskbar-usage-ai", "settings.json"); }
        }

        public static Settings Load(string path)
        {
            try { return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(path)) ?? new Settings(); }
            catch (Exception) { return new Settings(); }
        }

        public void Save(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, new JavaScriptSerializer().Serialize(this));
        }
    }
}
