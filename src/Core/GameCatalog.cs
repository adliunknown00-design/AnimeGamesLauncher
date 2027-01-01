using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Static description of a supported game: where it is usually installed, how to detect it,
    /// which executable to run and which launcher belongs to it.
    /// </summary>
    public sealed class GameDefinition
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Publisher { get; set; }
        public string Emblem { get; set; }
        public string Color1 { get; set; }
        public string Color2 { get; set; }
        public string LauncherLabel { get; set; }
        /// <summary>English caption for the launcher button ("Buka Launcher NTE" -> "Open NTE Launcher").</summary>
        public string LauncherLabelEn { get; set; }
        public string[] CandidateFolders { get; set; }
        public string[] MarkerFiles { get; set; }
        public string PlayExe { get; set; }
        public string LauncherExe { get; set; }
        public string[] StandaloneLaunchers { get; set; }
    }

    /// <summary>
    /// Result of looking for one game on this PC.
    /// </summary>
    public sealed class DetectedGame
    {
        public GameDefinition Definition { get; set; }
        public bool IsInstalled { get; set; }
        /// <summary>Real on-disk folder (the folder that would be moved).</summary>
        public string InstallPath { get; set; }
        /// <summary>Older junction paths that point at <see cref="InstallPath"/>.</summary>
        public IList<string> LinkPaths { get; set; }
        /// <summary>Executable started by the "Main" button.</summary>
        public string ExePath { get; set; }
        /// <summary>Launcher executable (HoYoPlay, Gryphline, Kuro...) if present.</summary>
        public string LauncherPath { get; set; }
        public bool IsCustomPath { get; set; }

        public DetectedGame()
        {
            LinkPaths = new List<string>();
        }

        public string LinkPath
        {
            get { return LinkPaths.Count > 0 ? LinkPaths[0] : null; }
        }

        public string DriveRoot
        {
            get { return IsInstalled && InstallPath != null ? Path.GetPathRoot(InstallPath) : null; }
        }

        public string FolderName
        {
            get { return IsInstalled && InstallPath != null ? Path.GetFileName(InstallPath.TrimEnd('\\')) : null; }
        }
    }

    public static class GameCatalog
    {
        private static readonly List<GameDefinition> Definitions = BuildDefinitions();

        public static IList<GameDefinition> Games
        {
            get { return Definitions; }
        }

        public static GameDefinition Find(string id)
        {
            return Definitions.FirstOrDefault(d => string.Equals(d.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        private static GameDefinition Make(string id, string title, string publisher, string emblem,
            string color1, string color2, string launcherLabel,
            string[] folders, string[] markers, string playExe, string launcherExe, string[] standaloneLaunchers,
            string launcherLabelEn = null)
        {
            GameDefinition d = new GameDefinition();
            d.Id = id;
            d.Title = title;
            d.Publisher = publisher;
            d.Emblem = emblem;
            d.Color1 = color1;
            d.Color2 = color2;
            d.LauncherLabel = launcherLabel;
            d.LauncherLabelEn = launcherLabelEn ?? launcherLabel;
            d.CandidateFolders = folders;
            d.MarkerFiles = markers;
            d.PlayExe = playExe;
            d.LauncherExe = launcherExe;
            d.StandaloneLaunchers = standaloneLaunchers;
            return d;
        }

        private static string[] HoYoLaunchers()
        {
            return new[]
            {
                "Program Files\\HoYoPlay\\launcher.exe",
                "Program Files (x86)\\HoYoPlay\\launcher.exe"
            };
        }

        private static List<GameDefinition> BuildDefinitions()
        {
            List<GameDefinition> list = new List<GameDefinition>();

            list.Add(Make("genshin", "Genshin Impact", "HoYoPlay", "GI",
                "#2F8FBF", "#122C56", "Buka HoYoPlay",
                new[]
                {
                    "Genshin Impact game", "Genshin Impact",
                    "Games\\Genshin Impact game", "Games\\Genshin Impact",
                    "HoYoPlay\\Genshin Impact game",
                    "Program Files\\HoYoPlay\\Genshin Impact game",
                    "Program Files (x86)\\HoYoPlay\\Genshin Impact game",
                    "Program Files\\HoYoPlay\\Genshin Impact"
                },
                new[] { "GenshinImpact.exe" },
                "GenshinImpact.exe", "", HoYoLaunchers(), "Open HoYoPlay"));

            list.Add(Make("starrail", "Honkai: Star Rail", "HoYoPlay", "SR",
                "#6E55D6", "#191642", "Buka HoYoPlay",
                new[]
                {
                    "Star Rail Games", "Star Rail", "Honkai Star Rail",
                    "Games\\Star Rail Games", "Games\\Star Rail", "Games\\Honkai Star Rail",
                    "HoYoPlay\\Star Rail Games",
                    "Program Files\\HoYoPlay\\Star Rail Games"
                },
                new[] { "StarRail.exe" },
                "StarRail.exe", "", HoYoLaunchers(), "Open HoYoPlay"));

            list.Add(Make("zzz", "Zenless Zone Zero", "HoYoPlay", "ZZZ",
                "#98A62A", "#191C22", "Buka HoYoPlay",
                new[]
                {
                    "ZenlessZoneZero Game", "Zenless Zone Zero", "ZenlessZoneZero",
                    "Games\\ZenlessZoneZero Game", "Games\\Zenless Zone Zero",
                    "HoYoPlay\\ZenlessZoneZero Game",
                    "Program Files\\HoYoPlay\\ZenlessZoneZero Game"
                },
                new[] { "ZenlessZoneZero.exe" },
                "ZenlessZoneZero.exe", "", HoYoLaunchers(), "Open HoYoPlay"));

            list.Add(Make("petitplanet", "Petit Planet", "HoYoPlay", "PP",
                "#3FB79B", "#143B4F", "Buka HoYoPlay",
                new[]
                {
                    "Petit Planet Game", "Petit Planet", "PetitPlanet Game", "PetitPlanet",
                    "Games\\Petit Planet Game", "Games\\Petit Planet",
                    "HoYoPlay\\Petit Planet Game",
                    "Program Files\\HoYoPlay\\Petit Planet Game"
                },
                new[] { "PetitPlanet.exe" },
                "PetitPlanet.exe", "", HoYoLaunchers(), "Open HoYoPlay"));

            list.Add(Make("nte", "Neverness To Everness", "NTE", "NTE",
                "#7C45C9", "#1E1038", "Buka Launcher NTE",
                new[]
                {
                    "Neverness To Everness", "NevernessToEverness",
                    "Games\\Neverness To Everness", "Games\\NevernessToEverness",
                    "NTE", "Games\\NTE"
                },
                new[] { "NTEGlobalLauncher.exe", "Client\\WindowsNoEditor\\HT\\Binaries\\Win64\\HTGame.exe" },
                "Client\\WindowsNoEditor\\HT\\Binaries\\Win64\\HTGame.exe", "NTEGlobalLauncher.exe", null, "Open NTE Launcher"));

            list.Add(Make("wutheringwaves", "Wuthering Waves", "Kuro Games", "WW",
                "#2C8AA6", "#101E2C", "Buka Launcher Kuro",
                new[]
                {
                    "Wuthering Waves Game", "Wuthering Waves",
                    "Games\\Wuthering Waves Game", "Games\\Wuthering Waves",
                    "KuroGames Launcher\\Wuthering Waves Game",
                    "Kuro Games Launcher\\Wuthering Waves Game"
                },
                new[] { "Wuthering Waves.exe", "WutheringWaves.exe", "Client\\Binaries\\Win64\\Client-Win64-Shipping.exe" },
                "Wuthering Waves.exe", "launcher.exe",
                new[] { "KuroGames Launcher\\launcher.exe", "Kuro Games Launcher\\launcher.exe" }, "Open Kuro Launcher"));

            list.Add(Make("silverpalace", "Silver Palace", "Silver Palace", "SP",
                "#8FA8D6", "#1B2440", "Buka Launcher Silver Palace",
                new[]
                {
                    "SilverPalaceGamesGlobal", "Games\\SilverPalaceGamesGlobal",
                    "Silver Palace", "Games\\Silver Palace"
                },
                new[] { "Silver Palace\\SilverPalaceClient.exe", "SilverPalaceClient.exe" },
                "SilverPalaceClient.exe", "Launcher.exe",
                new[] { "Games\\SilverPalaceLauncherGlobal\\Launcher.exe", "SilverPalaceLauncherGlobal\\Launcher.exe" }, "Open Silver Palace Launcher"));

            list.Add(Make("endfield", "Arknights: Endfield", "Gryphline", "EF",
                "#B98A3A", "#241B12", "Buka Launcher Gryphline",
                new[]
                {
                    "EndField Game", "Endfield Game", "Endfield",
                    "Games\\EndField Game", "Games\\Endfield Game",
                    "GRYPHLINK\\games\\EndField Game", "GRYPHLINK\\games\\Endfield"
                },
                new[] { "Endfield.exe", "Endfield Game.exe" },
                "Endfield.exe", "",
                new[] { "GRYPHLINK\\Launcher.exe", "Gryphline\\Launcher.exe" }, "Open Gryphline Launcher"));

            return list;
        }

        /// <summary>
        /// Finds one game on all local drives and resolves junctions so the returned InstallPath is
        /// always the real folder. Older junction paths are kept in LinkPaths.
        /// </summary>
        public static DetectedGame Detect(GameDefinition definition, IEnumerable<DriveEntry> drives, string customPath)
        {
            DetectedGame game = new DetectedGame();
            game.Definition = definition;

            List<string> customList = new List<string>();
            if (!string.IsNullOrWhiteSpace(customPath))
            {
                try
                {
                    string normalizedCustom = PathUtil.NormalizeDirectory(customPath);
                    customList.Add(normalizedCustom);
                }
                catch { }
            }

            List<string> candidates = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string c in customList)
            {
                if (seen.Add(c)) candidates.Add(c);
            }
            foreach (DriveEntry drive in drives)
            {
                if (drive == null || drive.DriveType == DriveType.Network || drive.DriveType == DriveType.CDRom) continue;
                foreach (string template in definition.CandidateFolders)
                {
                    try
                    {
                        string c = PathUtil.NormalizeDirectory(Path.Combine(drive.RootPath, template));
                        if (seen.Add(c)) candidates.Add(c);
                    }
                    catch { }
                }
            }

            // Collect every matching folder, grouped by its real path (junctions collapse into one entry).
            List<Observation> observations = new List<Observation>();
            Dictionary<string, Observation> byReal = new Dictionary<string, Observation>(StringComparer.OrdinalIgnoreCase);
            foreach (string candidate in candidates)
            {
                string marker = FindMarker(candidate, definition);
                if (marker == null) continue;

                string real = PathUtil.ResolveFinalPath(candidate);
                if (FindMarker(real, definition) == null) continue;

                bool isLink = !string.Equals(real, candidate, StringComparison.OrdinalIgnoreCase);
                Observation obs;
                if (!byReal.TryGetValue(real, out obs))
                {
                    obs = new Observation();
                    obs.Real = real;
                    obs.Marker = marker;
                    obs.IsCustom = customList.Contains(candidate, StringComparer.OrdinalIgnoreCase);
                    byReal[real] = obs;
                    observations.Add(obs);
                }
                if (isLink)
                {
                    if (!obs.Links.Contains(candidate, StringComparer.OrdinalIgnoreCase)) obs.Links.Add(candidate);
                }
                if (customList.Contains(candidate, StringComparer.OrdinalIgnoreCase)) obs.IsCustom = true;
                if (string.IsNullOrEmpty(obs.Marker)) obs.Marker = marker;
            }

            Observation chosen = observations.FirstOrDefault(o => o.IsCustom) ?? observations.FirstOrDefault();
            if (chosen == null)
            {
                game.IsInstalled = false;
                game.LauncherPath = FindLauncher(definition, drives, null);
                return game;
            }

            game.IsInstalled = true;
            game.InstallPath = chosen.Real;
            game.LinkPaths = new List<string>(chosen.Links);
            game.IsCustomPath = chosen.IsCustom;

            string playRel = definition.PlayExe;
            string exe = null;
            if (!string.IsNullOrEmpty(playRel))
            {
                string p = Path.Combine(chosen.Real, playRel);
                if (File.Exists(p)) exe = p;
            }
            if (exe == null)
            {
                foreach (string marker in definition.MarkerFiles)
                {
                    string p = Path.Combine(chosen.Real, marker);
                    if (File.Exists(p)) { exe = p; break; }
                }
            }
            game.ExePath = exe;
            game.LauncherPath = FindLauncher(definition, drives, chosen.Real);
            return game;
        }

        private static string FindMarker(string folder, GameDefinition definition)
        {
            if (!Directory.Exists(folder)) return null;
            foreach (string marker in definition.MarkerFiles)
            {
                try
                {
                    if (File.Exists(Path.Combine(folder, marker))) return marker;
                }
                catch { }
            }
            return null;
        }

        /// <summary>
        /// True when the folder directly contains one of the game's marker executables.
        /// </summary>
        public static bool IsValidGameFolder(GameDefinition definition, string folder, out string marker)
        {
            marker = FindMarker(folder, definition);
            return marker != null;
        }

        /// <summary>First marker filename, used in help messages (for example "GenshinImpact.exe").</summary>
        public static string PrimaryMarker(GameDefinition definition)
        {
            return definition.MarkerFiles.Length > 0 ? definition.MarkerFiles[definition.MarkerFiles.Length - 1] : definition.PlayExe;
        }

        /// <summary>
        /// Finds the official launcher for a game: a standalone launcher on any local drive first,
        /// then a launcher executable inside the game's own folder.
        /// </summary>
        public static string FindLauncherFor(GameDefinition definition, IEnumerable<DriveEntry> drives, string installPath)
        {
            return FindLauncher(definition, drives, installPath);
        }

        private static string FindLauncher(GameDefinition definition, IEnumerable<DriveEntry> drives, string installPath)
        {
            if (definition.StandaloneLaunchers != null)
            {
                foreach (DriveEntry drive in drives)
                {
                    if (drive == null) continue;
                    foreach (string template in definition.StandaloneLaunchers)
                    {
                        try
                        {
                            string p = Path.Combine(drive.RootPath, template);
                            if (File.Exists(p)) return p;
                        }
                        catch { }
                    }
                }
            }
            if (!string.IsNullOrEmpty(installPath) && !string.IsNullOrEmpty(definition.LauncherExe))
            {
                try
                {
                    string p = Path.Combine(installPath, definition.LauncherExe);
                    if (File.Exists(p)) return p;
                }
                catch { }
            }
            return null;
        }

        private sealed class Observation
        {
            public string Real;
            public string Marker;
            public bool IsCustom;
            public readonly List<string> Links = new List<string>();
        }
    }
}
