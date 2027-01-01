using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Sample data used when the Linux UI runs on Windows for preview/tests (AGL_PREVIEW=1 or when
    /// /proc is unavailable). It mirrors a typical CachyOS/Bazzite machine: the btrfs root holding
    /// home, an ext4 games SSD, an exFAT USB drive and an NFS share, with five games installed.
    /// Nothing here touches the real file system.
    /// </summary>
    public static class PreviewData
    {
        public const string PreviewHome = "/home/adli";
        public const string WineLauncher = "/home/adli/.wine/drive_c/Program Files/HoYoPlay/launcher.exe";

        private const long Kb = 1024L;
        private const long Mb = Kb * 1024;
        private const long Gb = Mb * 1024;
        private const long Tb = Gb * 1024;

        public static List<DriveEntry> GetDrives(LinuxEnvironment env)
        {
            List<DriveEntry> list = new List<DriveEntry>();

            list.Add(MakeDrive(Loc.Get("Lx_Drive_System"), "/", Loc.Get("Lx_Drive_System"), "btrfs", DriveType.Fixed, 512 * Gb, 118 * Gb, PreviewHome + "/Games", true));
            list.Add(MakeDrive("/mnt/games", "/mnt/games", "Games SSD", "ext4", DriveType.Fixed, 1024 * Gb, 642 * Gb, "/mnt/games/Games", false));
            list.Add(MakeDrive("/run/media/adli/TOSHIBA", "/run/media/adli/TOSHIBA", "TOSHIBA", "exfat", DriveType.Removable, 2048 * Gb, 1630 * Gb, "/run/media/adli/TOSHIBA/Games", false));
            list.Add(MakeDrive("/mnt/nas", "/mnt/nas", "NAS", "nfs4", DriveType.Network, 8192 * Gb, 5324 * Gb, "/mnt/nas", false));
            return list;
        }

        private static DriveEntry MakeDrive(string name, string root, string label, string fs, DriveType type, long total, long free, string targetBase, bool isHome)
        {
            DriveEntry d = new DriveEntry();
            d.Name = name;
            d.RootPath = root;
            d.VolumeLabel = Loc.Format("Lx_Drive_ModelFormat", label, fs);
            d.FileSystem = fs;
            d.DriveType = type;
            d.TypeLabel = LinuxDrives.DriveTypeLabel(type);
            d.TotalBytes = total;
            d.FreeBytes = free;
            d.FreePercent = total > 0 ? free * 100.0 / total : 0;
            d.UsedPercent = total > 0 ? (total - free) * 100.0 / total : 0;
            d.TargetBase = targetBase;
            d.IsHomeDrive = isHome;
            return d;
        }

        public static LinuxSearchContext BuildContext(LinuxEnvironment env, List<DriveEntry> drives)
        {
            LinuxSearchContext ctx = new LinuxSearchContext();
            ctx.Env = env;
            ctx.Drives = drives ?? GetDrives(env);
            ctx.IsPreview = true;
            return ctx;
        }

        public static bool HasSize(string id)
        {
            return GetSizeBytes(id).HasValue;
        }

        public static long? GetSizeBytes(string id)
        {
            switch (id)
            {
                case "genshin": return 92L * Gb;
                case "starrail": return 68L * Gb;
                case "zzz": return 55L * Gb;
                case "wutheringwaves": return 41L * Gb;
                case "nte": return 74L * Gb;
                default: return null;
            }
        }

        public static DetectedGame Detect(GameDefinition definition, LinuxSearchContext ctx, string customPath)
        {
            List<DriveEntry> drives = ctx != null && ctx.Drives != null && ctx.Drives.Count > 0 ? ctx.Drives : GetDrives(ctx != null && ctx.Env != null ? ctx.Env : LinuxEnvironment.CreateDefault());
            DetectedGame game = new DetectedGame();
            game.Definition = definition;
            game.IsPreview = true;

            if (!string.IsNullOrWhiteSpace(customPath))
            {
                string folder = customPath.Trim();
                game.IsInstalled = true;
                game.IsCustomPath = true;
                game.InstallPath = folder;
                game.ExePath = CombineFake(folder, !string.IsNullOrEmpty(definition.PlayExe) ? definition.PlayExe : definition.MarkerFiles[0]);
                game.LauncherPath = string.IsNullOrEmpty(definition.LauncherExe) ? null : CombineFake(folder, definition.LauncherExe);
                AssignDrive(game, drives, folder);
                return game;
            }

            switch (definition.Id)
            {
                case "genshin":
                    Install(game, drives, "/mnt/games/Genshin Impact game", "Genshin Impact game");
                    game.ExePath = "/mnt/games/Genshin Impact game/GenshinImpact.exe";
                    game.LauncherPath = WineLauncher;
                    break;
                case "starrail":
                    Install(game, drives, PreviewHome + "/Games/Star Rail Games", "Star Rail Games");
                    game.ExePath = PreviewHome + "/Games/Star Rail Games/StarRail.exe";
                    game.LauncherPath = WineLauncher;
                    game.LinkPaths.Add("/mnt/games/Star Rail Games");
                    break;
                case "zzz":
                    Install(game, drives, "/run/media/adli/TOSHIBA/ZenlessZoneZero Game", "ZenlessZoneZero Game");
                    game.ExePath = "/run/media/adli/TOSHIBA/ZenlessZoneZero Game/ZenlessZoneZero.exe";
                    game.LauncherPath = WineLauncher;
                    break;
                case "wutheringwaves":
                    Install(game, drives, "/home/adli/.local/share/Steam/steamapps/common/Wuthering Waves Game", "Wuthering Waves Game");
                    game.ExePath = "/home/adli/.local/share/Steam/steamapps/common/Wuthering Waves Game/Wuthering Waves.exe";
                    game.SteamAppId = "3513350";
                    break;
                case "nte":
                    Install(game, drives, "/mnt/games/Neverness To Everness", "Neverness To Everness");
                    game.ExePath = "/mnt/games/Neverness To Everness/Client/WindowsNoEditor/HT/Binaries/Win64/HTGame.exe";
                    game.LauncherPath = "/mnt/games/Neverness To Everness/NTEGlobalLauncher.exe";
                    break;
                default:
                    game.IsInstalled = false;
                    break;
            }
            return game;
        }

        private static void Install(DetectedGame game, List<DriveEntry> drives, string folder, string folderName)
        {
            game.IsInstalled = true;
            game.InstallPath = folder;
            AssignDrive(game, drives, folder);
        }

        private static void AssignDrive(DetectedGame game, List<DriveEntry> drives, string folder)
        {
            DriveEntry best = null;
            foreach (DriveEntry drive in drives)
            {
                if (drive == null || string.IsNullOrEmpty(drive.RootPath)) continue;
                string root = drive.RootPath.TrimEnd('/');
                if (root.Length == 0) root = "/";
                if (!folder.StartsWith(root, StringComparison.Ordinal)) continue;
                if (root != "/" && folder.Length > root.Length && folder[root.Length] != '/') continue;
                if (best == null || root.Length > best.RootPath.Length) best = drive;
            }
            if (best == null) best = drives.FirstOrDefault();
            if (best != null)
            {
                game.DriveRoot = best.RootPath;
                game.DriveName = best.Name;
            }
        }

        private static string CombineFake(string folder, string relative)
        {
            return folder.TrimEnd('/') + "/" + relative.Replace('\\', '/');
        }
    }
}
