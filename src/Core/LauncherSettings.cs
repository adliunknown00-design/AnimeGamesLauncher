using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Small line-based settings file in %APPDATA%\AnimeGamesLauncher\settings.ini.
    /// Stores manually chosen game folders and the junction preference.
    /// </summary>
    public static class LauncherSettings
    {
        public static string SettingsDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AnimeGamesLauncher"); }
        }

        public static string SettingsFile
        {
            get { return Path.Combine(SettingsDirectory, "settings.ini"); }
        }

        public static Dictionary<string, string> LoadCustomPaths()
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> pair in ReadAll())
            {
                if (pair.Key.StartsWith("custom.", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(pair.Value))
                {
                    result[pair.Key.Substring(7)] = pair.Value;
                }
            }
            return result;
        }

        public static bool LoadJunctionPreference()
        {
            string value;
            if (ReadAll().TryGetValue("junction", out value))
            {
                return value != "0";
            }
            return true;
        }

        /// <summary>
        /// True (default) when the main button opens the official launcher (HoYoPlay, Gryphline, Kuro,
        /// Silver Palace, NTE) so updates are handled there; false when it starts the game executable directly.
        /// </summary>
        public static bool LoadLauncherMode()
        {
            string value;
            if (ReadAll().TryGetValue("launch_mode", out value))
            {
                return !string.Equals(value, "direct", StringComparison.OrdinalIgnoreCase);
            }
            return true;
        }

        public static void SaveLauncherMode(bool launcherMode)
        {
            Dictionary<string, string> all = ReadAll();
            all["launch_mode"] = launcherMode ? "launcher" : "direct";
            WriteAll(all);
        }

        public static void SaveCustomPath(string gameId, string path)
        {
            Dictionary<string, string> all = ReadAll();
            string key = "custom." + gameId;
            if (string.IsNullOrWhiteSpace(path)) all.Remove(key);
            else all[key] = path;
            WriteAll(all);
        }

        public static void SaveJunctionPreference(bool enabled)
        {
            Dictionary<string, string> all = ReadAll();
            all["junction"] = enabled ? "1" : "0";
            WriteAll(all);
        }

        /// <summary>Interface language: "ms" (Bahasa Melayu, default) or "en" (English).</summary>
        public static string LoadLanguage()
        {
            string value;
            if (ReadAll().TryGetValue("language", out value))
            {
                return Loc.Normalize(value);
            }
            return Loc.Malay;
        }

        public static void SaveLanguage(string language)
        {
            Dictionary<string, string> all = ReadAll();
            all["language"] = Loc.Normalize(language);
            WriteAll(all);
        }

        private static Dictionary<string, string> ReadAll()
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(SettingsFile)) return result;
                foreach (string raw in File.ReadAllLines(SettingsFile, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim();
                    string value = line.Substring(eq + 1).Trim();
                    result[key] = value;
                }
            }
            catch { }
            return result;
        }

        private static void WriteAll(Dictionary<string, string> values)
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                List<string> lines = new List<string>();
                lines.Add("# Anime Games Launcher settings");
                foreach (KeyValuePair<string, string> pair in values)
                {
                    lines.Add(pair.Key + "=" + pair.Value);
                }
                File.WriteAllLines(SettingsFile, lines.ToArray(), Encoding.UTF8);
            }
            catch { }
        }
    }
}
