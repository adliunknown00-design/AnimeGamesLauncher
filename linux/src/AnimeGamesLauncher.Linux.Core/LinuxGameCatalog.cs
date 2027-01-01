using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace AnimeGamesLauncher.Core
{
    public sealed class LinuxSearchRoot
    {
        /// <summary>User-facing root as configured (may be an alias such as /home/... on Bazzite).</summary>
        public string Path;
        /// <summary>Same root with every symbolic link resolved.</summary>
        public string Canonical;
        /// <summary>Short label used only for diagnostics.</summary>
        public string Kind;
    }

    /// <summary>
    /// Everything that is discovered once and then shared by the detection of all eight games:
    /// drives, home, Steam libraries, Heroic/Lutris folders and Wine/Proton prefixes.
    /// </summary>
    public sealed class LinuxSearchContext
    {
        public LinuxEnvironment Env { get; set; }
        public List<DriveEntry> Drives { get; set; }
        public List<LinuxSearchRoot> Roots { get; set; }
        /// <summary>Normalized "&lt;steamapps/common&gt;/&lt;installdir&gt;" → Steam app id (from appmanifest files).</summary>
        public Dictionary<string, string> SteamGameDirs { get; set; }
        /// <summary>steamapps folders found (used to look up manifests that were not present at scan time).</summary>
        public List<string> SteamAppsDirs { get; set; }
        public bool IsPreview { get; set; }

        public LinuxSearchContext()
        {
            Roots = new List<LinuxSearchRoot>();
            SteamGameDirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            SteamAppsDirs = new List<string>();
        }
    }

    /// <summary>
    /// Static description of the supported games on Linux plus the detection logic across
    /// native mounts, Steam libraries, Heroic/Lutris folders, Wine/Proton prefixes and
    /// mounted Windows drives. Folder templates use forward slashes.
    /// </summary>
    public static class LinuxGameCatalog
    {
        private static readonly List<GameDefinition> Definitions = BuildDefinitions();

        public static IList<GameDefinition> Games { get { return Definitions; } }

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
                "Program Files/HoYoPlay/launcher.exe",
                "Program Files (x86)/HoYoPlay/launcher.exe"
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
                    "Games/Genshin Impact game", "Games/Genshin Impact",
                    "HoYoPlay/Genshin Impact game", "HoYoPlay/games/Genshin Impact game",
                    "Program Files/HoYoPlay/Genshin Impact game",
                    "Program Files/HoYoPlay/games/Genshin Impact game",
                    "Program Files (x86)/HoYoPlay/Genshin Impact game",
                    "Program Files/HoYoPlay/Genshin Impact"
                },
                new[] { "GenshinImpact.exe" },
                "GenshinImpact.exe", "", HoYoLaunchers(), "Open HoYoPlay"));

            list.Add(Make("starrail", "Honkai: Star Rail", "HoYoPlay", "SR",
                "#6E55D6", "#191642", "Buka HoYoPlay",
                new[]
                {
                    "Star Rail Games", "Star Rail", "Honkai Star Rail",
                    "Games/Star Rail Games", "Games/Star Rail", "Games/Honkai Star Rail",
                    "HoYoPlay/Star Rail Games", "HoYoPlay/games/Star Rail Games",
                    "Program Files/HoYoPlay/Star Rail Games",
                    "Program Files/HoYoPlay/games/Star Rail Games"
                },
                new[] { "StarRail.exe" },
                "StarRail.exe", "", HoYoLaunchers(), "Open HoYoPlay"));

            list.Add(Make("zzz", "Zenless Zone Zero", "HoYoPlay", "ZZZ",
                "#98A62A", "#191C22", "Buka HoYoPlay",
                new[]
                {
                    "ZenlessZoneZero Game", "Zenless Zone Zero", "ZenlessZoneZero",
                    "Games/ZenlessZoneZero Game", "Games/Zenless Zone Zero",
                    "HoYoPlay/ZenlessZoneZero Game", "HoYoPlay/games/ZenlessZoneZero Game",
                    "Program Files/HoYoPlay/ZenlessZoneZero Game",
                    "Program Files/HoYoPlay/games/ZenlessZoneZero Game"
                },
                new[] { "ZenlessZoneZero.exe" },
                "ZenlessZoneZero.exe", "", HoYoLaunchers(), "Open HoYoPlay"));

            list.Add(Make("petitplanet", "Petit Planet", "HoYoPlay", "PP",
                "#3FB79B", "#143B4F", "Buka HoYoPlay",
                new[]
                {
                    "Petit Planet Game", "Petit Planet", "PetitPlanet Game", "PetitPlanet",
                    "Games/Petit Planet Game", "Games/Petit Planet",
                    "HoYoPlay/Petit Planet Game", "HoYoPlay/games/Petit Planet Game",
                    "Program Files/HoYoPlay/Petit Planet Game",
                    "Program Files/HoYoPlay/games/Petit Planet Game"
                },
                new[] { "PetitPlanet.exe" },
                "PetitPlanet.exe", "", HoYoLaunchers(), "Open HoYoPlay"));

            list.Add(Make("nte", "Neverness To Everness", "NTE", "NTE",
                "#7C45C9", "#1E1038", "Buka Launcher NTE",
                new[]
                {
                    "Neverness To Everness", "NevernessToEverness",
                    "Games/Neverness To Everness", "Games/NevernessToEverness",
                    "NTE", "Games/NTE"
                },
                new[] { "NTEGlobalLauncher.exe", "Client/WindowsNoEditor/HT/Binaries/Win64/HTGame.exe" },
                "Client/WindowsNoEditor/HT/Binaries/Win64/HTGame.exe", "NTEGlobalLauncher.exe", null, "Open NTE Launcher"));

            list.Add(Make("wutheringwaves", "Wuthering Waves", "Kuro Games", "WW",
                "#2C8AA6", "#101E2C", "Buka Launcher Kuro",
                new[]
                {
                    "Wuthering Waves Game", "Wuthering Waves",
                    "Games/Wuthering Waves Game", "Games/Wuthering Waves",
                    "KuroGames Launcher/Wuthering Waves Game",
                    "Kuro Games Launcher/Wuthering Waves Game"
                },
                new[] { "Wuthering Waves.exe", "WutheringWaves.exe", "Client/Binaries/Win64/Client-Win64-Shipping.exe" },
                "Wuthering Waves.exe", "launcher.exe",
                new[] { "KuroGames Launcher/launcher.exe", "Kuro Games Launcher/launcher.exe" }, "Open Kuro Launcher"));

            list.Add(Make("silverpalace", "Silver Palace", "Silver Palace", "SP",
                "#8FA8D6", "#1B2440", "Buka Launcher Silver Palace",
                new[]
                {
                    "SilverPalaceGamesGlobal", "Games/SilverPalaceGamesGlobal",
                    "Silver Palace", "Games/Silver Palace"
                },
                new[] { "Silver Palace/SilverPalaceClient.exe", "SilverPalaceClient.exe" },
                "SilverPalaceClient.exe", "Launcher.exe",
                new[] { "Games/SilverPalaceLauncherGlobal/Launcher.exe", "SilverPalaceLauncherGlobal/Launcher.exe" }, "Open Silver Palace Launcher"));

            list.Add(Make("endfield", "Arknights: Endfield", "Gryphline", "EF",
                "#B98A3A", "#241B12", "Buka Launcher Gryphline",
                new[]
                {
                    "EndField Game", "Endfield Game", "Endfield",
                    "Games/EndField Game", "Games/Endfield Game",
                    "GRYPHLINK/games/EndField Game", "GRYPHLINK/games/Endfield",
                    "GRYPHLINK/EndField Game", "GRYPHLINK/Endfield"
                },
                new[] { "Endfield.exe", "Endfield Game.exe" },
                "Endfield.exe", "",
                new[] { "GRYPHLINK/Launcher.exe", "Gryphline/Launcher.exe" }, "Open Gryphline Launcher"));

            return list;
        }

        // ==================================================================
        // Search context (built once per scan)
        // ==================================================================

        public static LinuxSearchContext BuildContext(LinuxEnvironment env, IEnumerable<DriveEntry> drives)
        {
            LinuxSearchContext ctx = new LinuxSearchContext();
            ctx.Env = env;
            ctx.Drives = drives != null ? drives.ToList() : new List<DriveEntry>();
            if (env.IsPreview)
            {
                ctx.IsPreview = true;
                return PreviewData.BuildContext(env, ctx.Drives);
            }

            string home = env.HomeDir;
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);

            // Drives first (the home drive root is "/" or the mount holding home).
            foreach (DriveEntry drive in ctx.Drives)
            {
                if (drive == null || drive.IsNetwork) continue;
                AddRoot(ctx, seen, drive.RootPath, "drive");
            }
            AddRoot(ctx, seen, home, "home");
            AddRoot(ctx, seen, Path.Combine(home, "Games"), "games");
            AddRoot(ctx, seen, Path.Combine(home, "Games", "Heroic"), "heroic");

            // Steam libraries.
            string[] steamBases =
            {
                Path.Combine(home, ".local", "share", "Steam"),
                Path.Combine(home, ".steam", "steam"),
                Path.Combine(home, ".steam", "root"),
                Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam")
            };
            HashSet<string> seenSteam = new HashSet<string>(StringComparer.Ordinal);
            foreach (string baseDir in steamBases)
            {
                if (!Directory.Exists(baseDir)) continue;
                foreach (string lib in ReadSteamLibraries(baseDir))
                {
                    if (!seenSteam.Add(lib)) continue;
                    string steamapps = Path.Combine(lib, "steamapps");
                    if (!Directory.Exists(steamapps)) continue;
                    string common = Path.Combine(steamapps, "common");
                    AddRoot(ctx, seen, common, "steam");
                    if (!ctx.SteamAppsDirs.Contains(steamapps, LinuxPath.Comparer)) ctx.SteamAppsDirs.Add(steamapps);
                    ReadSteamManifests(steamapps, common, ctx);
                }
            }

            // Wine / Proton / Bottles / Heroic prefixes: drive_c is the Windows "C:" of that prefix.
            List<string> prefixes = new List<string>();
            prefixes.Add(Path.Combine(home, ".wine"));
            AddGlobDirectories(prefixes, Path.Combine(home, ".local", "share", "Steam", "steamapps", "compatdata"), "pfx");
            AddGlobDirectories(prefixes, Path.Combine(home, ".var", "app", "com.valvesoftware.Steam", ".local", "share", "Steam", "steamapps", "compatdata"), "pfx");
            AddGlobDirectories(prefixes, Path.Combine(home, ".steam", "steam", "steamapps", "compatdata"), "pfx");
            AddGlobDirectories(prefixes, Path.Combine(home, "Games", "Heroic", "Prefixes"), null);
            AddGlobDirectories(prefixes, Path.Combine(home, ".local", "share", "wineprefixes"), null);
            AddGlobDirectories(prefixes, Path.Combine(home, ".local", "share", "bottles", "bottles"), null);
            AddGlobDirectories(prefixes, Path.Combine(home, ".var", "app", "com.usebottles.bottles", "data", "bottles", "bottles"), null);

            // Lutris / Heroic games that are themselves prefixes ("~/Games/<name>/drive_c").
            string gamesDir = Path.Combine(home, "Games");
            try
            {
                if (Directory.Exists(gamesDir))
                {
                    foreach (string dir in Directory.EnumerateDirectories(gamesDir))
                    {
                        string name = Path.GetFileName(dir);
                        if (string.Equals(name, "Heroic", StringComparison.Ordinal)) continue;
                        string driveC = Path.Combine(dir, "drive_c");
                        if (Directory.Exists(driveC)) prefixes.Add(dir);
                    }
                }
            }
            catch { }

            foreach (string prefix in prefixes)
            {
                string driveC = Path.Combine(prefix, "drive_c");
                if (Directory.Exists(driveC)) AddRoot(ctx, seen, driveC, "wine");
            }

            // A second pass: Steam libraries and prefixes may live on drives added earlier; the
            // roots above already cover the drive mounts themselves, so nothing else is needed.
            return ctx;
        }

        private static void AddRoot(LinuxSearchContext ctx, HashSet<string> seen, string path, string kind)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            string normalized;
            try { normalized = LinuxPath.NormalizeDirectory(path); }
            catch { return; }
            if (!seen.Add(normalized)) return;
            if (!Directory.Exists(normalized)) return;

            LinuxSearchRoot root = new LinuxSearchRoot();
            root.Path = normalized;
            root.Canonical = LinuxPath.ResolveFinalPath(normalized);
            root.Kind = kind;
            ctx.Roots.Add(root);
        }

        private static void AddGlobDirectories(List<string> prefixes, string parent, string child)
        {
            try
            {
                if (!Directory.Exists(parent)) return;
                foreach (string dir in Directory.EnumerateDirectories(parent))
                {
                    string target = string.IsNullOrEmpty(child) ? dir : Path.Combine(dir, child);
                    if (Directory.Exists(target)) prefixes.Add(target);
                }
            }
            catch { }
        }

        private static readonly Regex VdfPathRegex = new Regex("^\\s*\"path\"\\s+\"([^\"]+)\"", RegexOptions.Compiled);
        private static readonly Regex VdfNumberPathRegex = new Regex("^\\s*\"\\d+\"\\s+\"(/[^\"]+)\"", RegexOptions.Compiled);

        /// <summary>Returns the Steam library roots (each containing a "steamapps" folder).</summary>
        public static List<string> ReadSteamLibraries(string steamBase)
        {
            List<string> libs = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            string normalizedBase = steamBase;
            try { normalizedBase = LinuxPath.NormalizeDirectory(steamBase); } catch { }
            seen.Add(normalizedBase);
            libs.Add(normalizedBase);

            string vdf = Path.Combine(normalizedBase, "steamapps", "libraryfolders.vdf");
            try
            {
                if (File.Exists(vdf))
                {
                    foreach (string raw in File.ReadAllLines(vdf))
                    {
                        string line = raw.Trim();
                        Match m = VdfPathRegex.Match(line);
                        string path = m.Success ? m.Groups[1].Value : null;
                        if (path == null)
                        {
                            Match old = VdfNumberPathRegex.Match(line);
                            if (old.Success) path = old.Groups[1].Value;
                        }
                        if (string.IsNullOrWhiteSpace(path)) continue;
                        path = path.Replace("\\\\", "\\");
                        try { path = LinuxPath.NormalizeDirectory(path); }
                        catch { continue; }
                        if (seen.Add(path) && Directory.Exists(path)) libs.Add(path);
                    }
                }
            }
            catch { }
            return libs;
        }

        private static readonly Regex AcfAppIdRegex = new Regex("\"appid\"\\s+\"(\\d+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex AcfInstallDirRegex = new Regex("\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        private static void ReadSteamManifests(string steamapps, string common, LinuxSearchContext ctx)
        {
            try
            {
                foreach (string manifest in Directory.EnumerateFiles(steamapps, "appmanifest_*.acf"))
                {
                    string appId, installDir;
                    if (!TryParseManifest(manifest, out appId, out installDir)) continue;
                    string dir = LinuxPath.Combine(common, installDir);
                    try { dir = LinuxPath.ResolveFinalPath(dir); } catch { }
                    ctx.SteamGameDirs[dir] = appId;
                }
            }
            catch { }
        }

        public static bool TryParseManifest(string manifestFile, out string appId, out string installDir)
        {
            appId = null;
            installDir = null;
            try
            {
                string text = File.ReadAllText(manifestFile);
                Match id = AcfAppIdRegex.Match(text);
                Match dir = AcfInstallDirRegex.Match(text);
                if (!id.Success || !dir.Success) return false;
                appId = id.Groups[1].Value;
                installDir = dir.Groups[1].Value;
                return appId.Length > 0 && installDir.Length > 0;
            }
            catch { return false; }
        }

        // ==================================================================
        // Detection
        // ==================================================================

        public static DetectedGame Detect(GameDefinition definition, LinuxSearchContext ctx, string customPath)
        {
            DetectedGame game = new DetectedGame();
            game.Definition = definition;

            if (ctx != null && ctx.IsPreview)
            {
                return PreviewData.Detect(definition, ctx, customPath);
            }

            List<Observation> observations = new List<Observation>();
            Dictionary<string, Observation> byReal = new Dictionary<string, Observation>(LinuxPath.Comparer);

            // 1. Manual folder (highest priority).
            if (!string.IsNullOrWhiteSpace(customPath))
            {
                Observation obs = ObservePath(definition, customPath, true, null, null);
                if (obs != null) AddObservation(observations, byReal, obs);
            }

            // 2. Standard folders under every search root.
            if (ctx != null)
            {
                foreach (LinuxSearchRoot root in ctx.Roots)
                {
                    foreach (string template in definition.CandidateFolders)
                    {
                        string canonCandidate;
                        try
                        {
                            canonCandidate = LinuxPath.Combine(root.Canonical, template);
                            string parent = Path.GetDirectoryName(canonCandidate);
                            if (parent == null || !Directory.Exists(parent)) continue;
                            string direct = Path.Combine(LinuxPath.ResolveFinalPath(parent), Path.GetFileName(canonCandidate));
                            if (LinuxFolderScanner.IsSymlink(direct))
                            {
                                string real = LinuxPath.ResolveFinalPath(direct);
                                if (real == null || !Directory.Exists(real)) continue;
                                if (FindMarker(real, definition) == null) continue;
                                Observation obs = new Observation();
                                obs.Real = real;
                                obs.Marker = FindMarker(real, definition);
                                obs.IsCustom = false;
                                string userLink = Path.Combine(root.Path, template);
                                if (!LinuxPath.EqualsPath(userLink, real) && !string.IsNullOrEmpty(LinkTargetOf(direct)))
                                {
                                    if (!obs.Links.Contains(userLink, LinuxPath.Comparer)) obs.Links.Add(userLink);
                                }
                                AddObservation(observations, byReal, obs);
                                continue;
                            }

                            string marker = FindMarker(direct, definition);
                            if (marker == null) continue;
                            Observation normal = new Observation();
                            normal.Real = direct;
                            normal.Marker = marker;
                            normal.IsCustom = false;
                            AddObservation(observations, byReal, normal);
                        }
                        catch { }
                    }
                }
            }

            Observation chosen = observations.FirstOrDefault(o => o.IsCustom) ?? observations.FirstOrDefault();
            if (chosen == null)
            {
                game.IsInstalled = false;
                game.LauncherPath = FindLauncher(definition, ctx, null);
                return game;
            }

            game.IsInstalled = true;
            game.InstallPath = chosen.Real;
            game.LinkPaths = new List<string>(chosen.Links);
            game.IsCustomPath = chosen.IsCustom;
            game.LauncherPath = FindLauncher(definition, ctx, chosen.Real);
            game.ExePath = FindExe(definition, chosen.Real);
            game.SteamAppId = FindSteamAppId(chosen.Real, ctx);

            DriveEntry drive = LinuxDrives.GetDriveForPath(ctx != null ? ctx.Drives : null, chosen.Real);
            if (drive != null)
            {
                game.DriveRoot = drive.RootPath;
                game.DriveName = drive.Name;
            }
            else
            {
                game.DriveRoot = "/";
                game.DriveName = Loc.Get("Lx_Drive_System");
            }
            return game;
        }

        private static string LinkTargetOf(string path)
        {
            try { return new DirectoryInfo(path).LinkTarget ?? new FileInfo(path).LinkTarget; }
            catch { return null; }
        }

        private static void AddObservation(List<Observation> list, Dictionary<string, Observation> byReal, Observation obs)
        {
            Observation existing;
            if (!byReal.TryGetValue(obs.Real, out existing))
            {
                byReal[obs.Real] = obs;
                list.Add(obs);
                return;
            }
            if (obs.IsCustom) existing.IsCustom = true;
            if (string.IsNullOrEmpty(existing.Marker)) existing.Marker = obs.Marker;
            foreach (string link in obs.Links)
            {
                if (!existing.Links.Contains(link, LinuxPath.Comparer)) existing.Links.Add(link);
            }
        }

        /// <summary>
        /// Observes one explicit folder (manual path): resolves the parent folder and then checks
        /// whether the folder itself (or the typed path) is a symbolic link.
        /// </summary>
        private static Observation ObservePath(GameDefinition definition, string path, bool isCustom, string linkAlias, string unused)
        {
            try
            {
                string normalized = LinuxPath.NormalizeDirectory(path);
                string parent = Path.GetDirectoryName(normalized);
                string name = Path.GetFileName(normalized);
                if (string.IsNullOrEmpty(name)) return null;
                string resolvedParent = parent != null && Directory.Exists(parent) ? LinuxPath.ResolveFinalPath(parent) : parent;
                if (string.IsNullOrEmpty(resolvedParent)) return null;
                string direct = Path.Combine(resolvedParent, name);

                bool isLink = LinuxFolderScanner.IsSymlink(direct);
                string real = isLink ? LinuxPath.ResolveFinalPath(direct) : direct;
                if (real == null || !Directory.Exists(real)) return null;
                string marker = FindMarker(real, definition);
                if (marker == null) return null;

                Observation obs = new Observation();
                obs.Real = real;
                obs.Marker = marker;
                obs.IsCustom = isCustom;
                if (isLink)
                {
                    string userPath = normalized;
                    if (!LinuxPath.EqualsPath(userPath, real)) obs.Links.Add(userPath);
                }
                return obs;
            }
            catch { return null; }
        }

        private static string FindMarker(string folder, GameDefinition definition)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return null;
            foreach (string marker in definition.MarkerFiles)
            {
                try
                {
                    if (File.Exists(LinuxPath.Combine(folder, marker))) return marker;
                }
                catch { }
            }
            return null;
        }

        /// <summary>True when the folder directly contains one of the game's marker executables.</summary>
        public static bool IsValidGameFolder(GameDefinition definition, string folder, out string marker)
        {
            marker = null;
            try
            {
                string normalized = LinuxPath.NormalizeDirectory(folder);
                string parent = Path.GetDirectoryName(normalized);
                string name = Path.GetFileName(normalized);
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(parent)) return false;
                string resolvedParent = Directory.Exists(parent) ? LinuxPath.ResolveFinalPath(parent) : parent;
                string direct = Path.Combine(resolvedParent, name);
                string real = LinuxFolderScanner.IsSymlink(direct) ? LinuxPath.ResolveFinalPath(direct) : direct;
                marker = FindMarker(real, definition);
                return marker != null;
            }
            catch { return false; }
        }

        /// <summary>Real on-disk folder for a user-typed path (resolves a symlinked game folder too).</summary>
        public static string ResolveGameFolder(string path, out bool isLink, out string linkPath)
        {
            isLink = false;
            linkPath = null;
            string normalized = LinuxPath.NormalizeDirectory(path);
            string parent = Path.GetDirectoryName(normalized);
            string name = Path.GetFileName(normalized);
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(parent)) return normalized;
            string resolvedParent = Directory.Exists(parent) ? LinuxPath.ResolveFinalPath(parent) : parent;
            string direct = Path.Combine(resolvedParent, name);
            if (LinuxFolderScanner.IsSymlink(direct))
            {
                isLink = true;
                linkPath = normalized;
                return LinuxPath.ResolveFinalPath(direct);
            }
            return direct;
        }

        public static string PrimaryMarker(GameDefinition definition)
        {
            return definition.MarkerFiles.Length > 0 ? definition.MarkerFiles[definition.MarkerFiles.Length - 1] : definition.PlayExe;
        }

        private static string FindExe(GameDefinition definition, string installReal)
        {
            string exe = null;
            if (!string.IsNullOrEmpty(definition.PlayExe))
            {
                try
                {
                    string p = LinuxPath.Combine(installReal, definition.PlayExe);
                    if (File.Exists(p)) exe = p;
                }
                catch { }
            }
            if (exe == null)
            {
                foreach (string marker in definition.MarkerFiles)
                {
                    try
                    {
                        string p = LinuxPath.Combine(installReal, marker);
                        if (File.Exists(p)) { exe = p; break; }
                    }
                    catch { }
                }
            }
            return exe;
        }

        private static string FindLauncher(GameDefinition definition, LinuxSearchContext ctx, string installReal)
        {
            if (ctx != null)
            {
                // Standalone launchers (HoYoPlay, Kuro, Gryphline, ...) on every root, including wine prefixes.
                foreach (LinuxSearchRoot root in ctx.Roots)
                {
                    if (definition.StandaloneLaunchers == null) break;
                    foreach (string template in definition.StandaloneLaunchers)
                    {
                        try
                        {
                            string p = LinuxPath.Combine(root.Canonical, template);
                            if (File.Exists(p)) return LinuxPath.ResolveFinalPath(p);
                        }
                        catch { }
                    }
                }
            }
            if (!string.IsNullOrEmpty(installReal) && !string.IsNullOrEmpty(definition.LauncherExe))
            {
                try
                {
                    string p = LinuxPath.Combine(installReal, definition.LauncherExe);
                    if (File.Exists(p)) return p;
                    foreach (string marker in definition.MarkerFiles)
                    {
                        if (marker.IndexOf('/') > 0)
                        {
                            string dir = Path.GetDirectoryName(LinuxPath.Combine(installReal, marker));
                            string candidate = LinuxPath.Combine(dir ?? installReal, definition.LauncherExe);
                            if (File.Exists(candidate)) return candidate;
                        }
                    }
                }
                catch { }
            }
            return null;
        }

        /// <summary>Finds the Steam app id when the folder lives inside a Steam library.</summary>
        public static string FindSteamAppId(string installReal, LinuxSearchContext ctx)
        {
            if (ctx == null || string.IsNullOrEmpty(installReal)) return null;
            try
            {
                foreach (KeyValuePair<string, string> pair in ctx.SteamGameDirs)
                {
                    if (LinuxPath.IsSameOrInside(installReal, pair.Key)) return pair.Value;
                }
                // The folder may sit inside a Steam library whose manifest was not listed in libraryfolders.vdf.
                string child = null;
                string node = installReal;
                for (int guard = 0; guard < 40 && !string.IsNullOrEmpty(node); guard++)
                {
                    string name = Path.GetFileName(node);
                    if (string.Equals(name, "common", StringComparison.Ordinal) && child != null)
                    {
                        string steamapps = Path.GetDirectoryName(node);
                        if (steamapps != null && string.Equals(Path.GetFileName(steamapps), "steamapps", StringComparison.Ordinal))
                        {
                            string id = LookupManifestAppId(steamapps, child);
                            if (id != null) return id;
                        }
                    }
                    child = name;
                    node = Path.GetDirectoryName(node);
                }
            }
            catch { }
            return null;
        }

        private static string LookupManifestAppId(string steamapps, string installDir)
        {
            try
            {
                if (!Directory.Exists(steamapps)) return null;
                foreach (string manifest in Directory.EnumerateFiles(steamapps, "appmanifest_*.acf"))
                {
                    string appId, dir;
                    if (TryParseManifest(manifest, out appId, out dir) && string.Equals(dir, installDir, StringComparison.OrdinalIgnoreCase))
                    {
                        return appId;
                    }
                }
            }
            catch { }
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
