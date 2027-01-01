using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Line-based settings file, normally ~/.config/AnimeGamesLauncher/settings.ini
    /// (or $XDG_CONFIG_HOME/AnimeGamesLauncher/settings.ini).
    /// Keys: custom.&lt;id&gt;, launch.&lt;id&gt;, junction, launch_mode, language.
    /// </summary>
    public sealed class LinuxSettings
    {
        private readonly string _file;

        public LinuxSettings(LinuxEnvironment env)
        {
            _file = env.SettingsFile;
        }

        public string SettingsFile { get { return _file; } }
        public string SettingsDirectory { get { return Path.GetDirectoryName(_file); } }

        public Dictionary<string, string> LoadCustomPaths()
        {
            return LoadPrefixed("custom.");
        }

        public Dictionary<string, string> LoadLaunchCommands()
        {
            return LoadPrefixed("launch.");
        }

        public string LoadLaunchCommand(string gameId)
        {
            string value;
            return LoadLaunchCommands().TryGetValue(gameId, out value) ? value : string.Empty;
        }

        public bool LoadJunctionPreference()
        {
            string value;
            if (ReadAll().TryGetValue("junction", out value)) return value != "0";
            return true;
        }

        /// <summary>True (default) when the main button uses the launcher plan; false for direct launch.</summary>
        public bool LoadLauncherMode()
        {
            string value;
            if (ReadAll().TryGetValue("launch_mode", out value))
            {
                return !string.Equals(value, "direct", StringComparison.OrdinalIgnoreCase);
            }
            return true;
        }

        public string LoadLanguage()
        {
            string value;
            if (ReadAll().TryGetValue("language", out value)) return Loc.Normalize(value);
            return Loc.Malay;
        }

        public void SaveLauncherMode(bool launcherMode)
        {
            Dictionary<string, string> all = ReadAll();
            all["launch_mode"] = launcherMode ? "launcher" : "direct";
            WriteAll(all);
        }

        public void SaveCustomPath(string gameId, string path)
        {
            Dictionary<string, string> all = ReadAll();
            string key = "custom." + gameId;
            if (string.IsNullOrWhiteSpace(path)) all.Remove(key);
            else all[key] = path.Trim();
            WriteAll(all);
        }

        public void SaveJunctionPreference(bool enabled)
        {
            Dictionary<string, string> all = ReadAll();
            all["junction"] = enabled ? "1" : "0";
            WriteAll(all);
        }

        public void SaveLanguage(string language)
        {
            Dictionary<string, string> all = ReadAll();
            all["language"] = Loc.Normalize(language);
            WriteAll(all);
        }

        public void SaveLaunchCommand(string gameId, string command)
        {
            Dictionary<string, string> all = ReadAll();
            string key = "launch." + gameId;
            if (string.IsNullOrWhiteSpace(command)) all.Remove(key);
            else all[key] = command.Trim();
            WriteAll(all);
        }

        private Dictionary<string, string> LoadPrefixed(string prefix)
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, string> pair in ReadAll())
            {
                if (pair.Key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(pair.Value))
                {
                    result[pair.Key.Substring(prefix.Length)] = pair.Value;
                }
            }
            return result;
        }

        public Dictionary<string, string> ReadAll()
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(_file)) return result;
                foreach (string raw in File.ReadAllLines(_file, Encoding.UTF8))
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

        public void WriteAll(Dictionary<string, string> values)
        {
            try
            {
                string dir = SettingsDirectory;
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                List<string> lines = new List<string>();
                lines.Add("# Anime Games Launcher settings (Linux)");
                foreach (KeyValuePair<string, string> pair in values.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    lines.Add(pair.Key + "=" + pair.Value);
                }
                // Write to a temporary file first so a crash never leaves a half-written settings file.
                string temp = _file + ".tmp";
                File.WriteAllLines(temp, lines.ToArray(), new UTF8Encoding(false));
                File.Move(temp, _file, true);
            }
            catch { }
        }
    }
}
