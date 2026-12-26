// Cat cursor Lite - settings persisted in the same file the Electron build uses:
// %APPDATA%\Cat cursor\settings.json
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace CatCursorLite
{
    class Settings
    {
        // Keep the original saved coat keys and tray order.
        internal static readonly KeyValuePair<string,string>[] Coats = {
            new KeyValuePair<string,string>("black", "黑猫"),
            new KeyValuePair<string,string>("orange", "橘色虎斑猫"),
            new KeyValuePair<string,string>("british", "英短蓝猫"),
            new KeyValuePair<string,string>("siamese", "暹罗猫"),
            new KeyValuePair<string,string>("ragdoll", "布偶猫"),
            new KeyValuePair<string,string>("silver", "美短银虎斑"),
            new KeyValuePair<string,string>("calico", "三花猫"),
            new KeyValuePair<string,string>("tuxedo", "奶牛猫")
        };

        internal static string ValidCoat(string key)
        {
            return Array.Exists(Coats, item => item.Key == key) ? key : "black";
        }

        public bool paused = false;
        public string coat = "black";
        // "auto" or energy, curiosity, excitement, affection and sleepiness (0..100).
        public string mood = "auto";
        internal static string ValidMood(string value)
        {
            string[] levels = (value ?? "").Split(',');
            if (levels.Length != 5) return "auto";
            foreach (string level in levels)
            {
                int n;
                if (!int.TryParse(level, NumberStyles.None, CultureInfo.InvariantCulture, out n)
                    || n > 100 || level != n.ToString(CultureInfo.InvariantCulture)) return "auto";
            }
            return value;
        }
        public double scale = 0.95;
        public bool sound = true;
        public bool hideCursor = true;
        public bool autoStart = false;
        public bool windowTug = true;

        public const double SizeSmall = 0.72;
        public const double SizeMedium = 0.95;
        public const double SizeLarge = 1.25;

        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cat cursor");
        public static readonly string FilePath = Path.Combine(Dir, "settings.json");

        public static bool Debug
        {
            get { return Environment.GetEnvironmentVariable("CC_DEBUG") == "1"; }
        }

        static bool ReadBool(string raw, string key, bool fallback)
        {
            Match m = Regex.Match(raw, "\"" + key + "\"\\s*:\\s*(true|false)", RegexOptions.IgnoreCase);
            if (!m.Success) return fallback;
            return m.Groups[1].Value.ToLowerInvariant() == "true";
        }

        static string ReadString(string raw, string key, string fallback)
        {
            Match m = Regex.Match(raw, "\"" + key + "\"\\s*:\\s*\"([^\"]*)\"");
            if (!m.Success) return fallback;
            return m.Groups[1].Value;
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            try
            {
                if (File.Exists(FilePath))
                {
                    string raw = File.ReadAllText(FilePath, Encoding.UTF8);
                    s.paused = ReadBool(raw, "paused", s.paused);
                    s.coat = ReadString(raw, "coat", s.coat);
                    s.mood = ValidMood(ReadString(raw, "mood", s.mood));
                    s.sound = ReadBool(raw, "sound", s.sound);
                    s.hideCursor = ReadBool(raw, "hideCursor", s.hideCursor);
                    s.autoStart = ReadBool(raw, "autoStart", s.autoStart);
                    s.windowTug = ReadBool(raw, "windowTug", s.windowTug);
                    Match m = Regex.Match(raw, "\"scale\"\\s*:\\s*([-0-9.eE+]+)");
                    if (m.Success)
                    {
                        double v;
                        if (double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) s.scale = v;
                    }
                }
            }
            catch { /* broken settings file -> defaults */ }

            s.coat = ValidCoat(s.coat);
            if (double.IsNaN(s.scale) || s.scale < 0.5 || s.scale > 2) s.scale = 0.95;

            // The registry is the source of truth for auto start, same as the Electron build.
            s.autoStart = AutoStart.IsEnabled();
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                StringBuilder sb = new StringBuilder();
                sb.Append("{\n");
                sb.Append("  \"paused\": ").Append(paused ? "true" : "false").Append(",\n");
                sb.Append("  \"coat\": \"").Append(coat).Append("\",\n");
                sb.Append("  \"mood\": \"").Append(mood).Append("\",\n");
                sb.Append("  \"scale\": ").Append(scale.ToString("0.###", CultureInfo.InvariantCulture)).Append(",\n");
                sb.Append("  \"sound\": ").Append(sound ? "true" : "false").Append(",\n");
                sb.Append("  \"hideCursor\": ").Append(hideCursor ? "true" : "false").Append(",\n");
                sb.Append("  \"autoStart\": ").Append(autoStart ? "true" : "false").Append(",\n");
                sb.Append("  \"windowTug\": ").Append(windowTug ? "true" : "false").Append("\n");
                sb.Append("}\n");
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { /* ignore */ }
        }
    }

    static class AutoStart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "Cat cursor Lite";

        public static bool IsEnabled()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, false))
                {
                    if (k == null) return false;
                    object v = k.GetValue(ValueName);
                    return v != null && v.ToString().Length > 0;
                }
            }
            catch { return false; }
        }

        public static void Set(bool on, string exePath)
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (k == null) return;
                    if (on) k.SetValue(ValueName, "\"" + exePath + "\"");
                    else k.DeleteValue(ValueName, false);
                }
            }
            catch { /* ignore */ }
        }
    }
}
