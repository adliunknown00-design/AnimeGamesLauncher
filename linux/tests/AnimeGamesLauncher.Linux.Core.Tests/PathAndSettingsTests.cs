using AnimeGamesLauncher.Core;
using System;
using System.Collections.Generic;
using System.IO;

namespace AnimeGamesLauncher.Linux.Core.Tests
{
    internal static class PathAndSettingsTests
    {
        public static void Run()
        {
            T.Section("LinuxPath");

            T.Run("NormalizeDirectory trims trailing separators", () =>
            {
                string p = LinuxPath.NormalizeDirectory("/mnt/games/Genshin Impact game/");
                T.True(p.EndsWith("Genshin Impact game", StringComparison.Ordinal), "trailing slash kept: " + p);
                T.False(p.EndsWith("/", StringComparison.Ordinal) || p.EndsWith("\\", StringComparison.Ordinal), "still has trailing separator: " + p);
            });

            T.Run("IsRoot recognises filesystem root only", () =>
            {
                string root = Path.GetPathRoot(Path.GetTempPath());
                T.True(LinuxPath.IsRoot(root), "root should be root: " + root);
                T.False(LinuxPath.IsRoot(Path.Combine(root, "mnt")), "subfolder is not a root");
            });

            T.Run("IsSameOrInside respects path boundaries", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    string a = tmp.Sub("Games");
                    string inside = tmp.Sub("Games", "Game");
                    string sibling = tmp.Sub("Games2");
                    Directory.CreateDirectory(a);
                    Directory.CreateDirectory(inside);
                    Directory.CreateDirectory(sibling);
                    T.True(LinuxPath.IsSameOrInside(a, a), "same path");
                    T.True(LinuxPath.IsSameOrInside(inside, a), "child inside parent");
                    T.False(LinuxPath.IsSameOrInside(sibling, a), "prefix sibling must not count as inside");
                    T.False(LinuxPath.IsSameOrInside(a, inside), "parent is not inside child");
                }
            });

            T.Run("QuoteShell wraps in single quotes and escapes embedded quotes", () =>
            {
                T.Eq("'/mnt/games/My Game'", LinuxPath.QuoteShell("/mnt/games/My Game"));
                T.Eq("'/home/adli/it'\\''s here'", LinuxPath.QuoteShell("/home/adli/it's here"));
                T.Eq("''", LinuxPath.QuoteShell(null));
            });

            T.Run("FormatBytes uses binary units", () =>
            {
                T.Eq("0 B", LinuxPath.FormatBytes(0));
                T.Eq("512 B", LinuxPath.FormatBytes(512));
                T.Eq("1.00 KB", LinuxPath.FormatBytes(1024));
                T.Eq("5.00 MB", LinuxPath.FormatBytes(5L * 1024 * 1024));
                T.Eq("10.0 GB", LinuxPath.FormatBytes(10L * 1024 * 1024 * 1024));
                T.Eq("1.00 TB", LinuxPath.FormatBytes(1024L * 1024 * 1024 * 1024));
            });

            T.Run("Combine joins POSIX relative paths", () =>
            {
                string a = LinuxPath.Combine("/home/adli/Games", "Foo/Bar");
                T.Eq(Path.Combine("/home/adli/Games", "Foo", "Bar"), a);
            });

            T.Run("ResolveFinalPath returns normalized path for plain folder", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    string dir = tmp.Sub("plain");
                    Directory.CreateDirectory(dir);
                    T.Eq(LinuxPath.ResolveFinalPath(dir + Path.DirectorySeparatorChar), dir);
                }
            });

            T.Section("LinuxSettings");

            T.Run("Defaults: link on, launcher mode, Malay", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    LinuxEnvironment env = new LinuxEnvironment { HomeDir = tmp.Path, ConfigDir = tmp.Sub("cfg") };
                    LinuxSettings s = new LinuxSettings(env);
                    T.True(s.LoadJunctionPreference(), "junction default should be true");
                    T.True(s.LoadLauncherMode(), "launcher mode default should be true");
                    T.Eq(Loc.Malay, s.LoadLanguage(), "language default");
                    T.Eq(0, s.LoadCustomPaths().Count, "custom default");
                    T.Eq(0, s.LoadLaunchCommands().Count, "launch commands default");
                }
            });

            T.Run("Round trip of every setting", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    LinuxEnvironment env = new LinuxEnvironment { HomeDir = tmp.Path, ConfigDir = tmp.Sub("cfg") };
                    LinuxSettings s = new LinuxSettings(env);
                    s.SaveJunctionPreference(false);
                    s.SaveLauncherMode(false);
                    s.SaveLanguage(Loc.English);
                    s.SaveCustomPath("genshin", "/mnt/games/Genshin Impact game");
                    s.SaveCustomPath("zzz", "/run/media/adli/TOSHIBA/ZZZ");
                    s.SaveLaunchCommand("wutheringwaves", "steam steam://rungameid/3513350");
                    s.SaveLaunchCommand("nte", "heroic://launch/nte");

                    LinuxSettings again = new LinuxSettings(env);
                    T.False(again.LoadJunctionPreference(), "junction off persisted");
                    T.False(again.LoadLauncherMode(), "direct mode persisted");
                    T.Eq(Loc.English, again.LoadLanguage(), "language persisted");
                    Dictionary<string, string> custom = again.LoadCustomPaths();
                    T.Eq(2, custom.Count, "custom count");
                    T.Eq("/mnt/games/Genshin Impact game", custom["genshin"]);
                    T.Eq("/run/media/adli/TOSHIBA/ZZZ", custom["zzz"]);
                    T.Eq("steam steam://rungameid/3513350", again.LoadLaunchCommand("wutheringwaves"));
                    T.Eq("heroic://launch/nte", again.LoadLaunchCommand("nte"));
                    T.Eq(string.Empty, again.LoadLaunchCommand("genshin"));
                }
            });

            T.Run("Clearing a custom path or command removes the key", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    LinuxEnvironment env = new LinuxEnvironment { HomeDir = tmp.Path, ConfigDir = tmp.Sub("cfg") };
                    LinuxSettings s = new LinuxSettings(env);
                    s.SaveCustomPath("genshin", "/games/genshin");
                    s.SaveLaunchCommand("genshin", "wine foo");
                    s.SaveCustomPath("genshin", "   ");
                    s.SaveLaunchCommand("genshin", "");
                    T.Eq(0, s.LoadCustomPaths().Count, "custom removed");
                    T.Eq(0, s.LoadLaunchCommands().Count, "command removed");
                }
            });

            T.Run("Hand-written file with comments, blanks, CRLF and unknown keys", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    string cfg = tmp.Sub("cfg");
                    Directory.CreateDirectory(cfg);
                    File.WriteAllText(Path.Combine(cfg, "settings.ini"),
                        "# comment\r\n\r\njunction=0\r\nlaunch_mode=DIRECT\r\nlanguage=en\r\nfuture_key=abc\r\ncustom.nte = C:\\Games\\NTE \r\n");
                    LinuxEnvironment env = new LinuxEnvironment { HomeDir = tmp.Path, ConfigDir = cfg };
                    LinuxSettings s = new LinuxSettings(env);
                    T.False(s.LoadJunctionPreference(), "junction=0");
                    T.False(s.LoadLauncherMode(), "launch_mode=DIRECT (case-insensitive)");
                    T.Eq(Loc.English, s.LoadLanguage());
                    T.Eq("C:\\Games\\NTE", s.LoadCustomPaths()["nte"]);
                    T.Eq("abc", s.ReadAll()["future_key"]);
                }
            });

            T.Run("Launcher mode toggles back to launcher", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    LinuxEnvironment env = new LinuxEnvironment { HomeDir = tmp.Path, ConfigDir = tmp.Sub("cfg") };
                    LinuxSettings s = new LinuxSettings(env);
                    s.SaveLauncherMode(false);
                    T.False(s.LoadLauncherMode());
                    s.SaveLauncherMode(true);
                    T.True(s.LoadLauncherMode());
                    string text = File.ReadAllText(s.SettingsFile);
                    T.Contains("launch_mode=launcher", text);
                }
            });
        }
    }
}
