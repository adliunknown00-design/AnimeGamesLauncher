using System;
using System.Collections.Generic;
using System.IO;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Static description of a supported game. Same shape as the Windows model, with folder
    /// templates written using forward slashes for Linux.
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

    /// <summary>Where the app is running: on real Linux, or in the Windows preview/test harness.</summary>
    public sealed class LinuxEnvironment
    {
        public string HomeDir { get; set; }
        public string ConfigDir { get; set; }
        public string ProcRoot { get; set; }
        public string MountInfoPath { get; set; }
        public string UserName { get; set; }

        /// <summary>
        /// True when the app runs on Windows only to preview/test the Linux UI (no /proc, no Linux mounts).
        /// Drives and games come from <see cref="PreviewData"/> instead of the real Linux detection.
        /// </summary>
        public bool IsPreview { get; set; }

        public string SettingsFile { get { return Path.Combine(ConfigDir, "settings.ini"); } }

        public static LinuxEnvironment CreateDefault()
        {
            bool linux = OperatingSystem.IsLinux();
            string home = Environment.GetEnvironmentVariable("HOME");
            if (string.IsNullOrWhiteSpace(home)) home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            string config = Environment.GetEnvironmentVariable("AGL_LINUX_CONFIG_DIR");
            if (string.IsNullOrWhiteSpace(config))
            {
                if (linux)
                {
                    string xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
                    config = !string.IsNullOrWhiteSpace(xdg)
                        ? Path.Combine(xdg, "AnimeGamesLauncher")
                        : Path.Combine(home, ".config", "AnimeGamesLauncher");
                }
                else
                {
                    config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AnimeGamesLauncher-Linux");
                }
            }

            LinuxEnvironment env = new LinuxEnvironment();
            env.HomeDir = home;
            env.ConfigDir = config;
            env.ProcRoot = "/proc";
            env.MountInfoPath = "/proc/self/mountinfo";
            env.UserName = Environment.UserName;
            env.IsPreview = !linux || string.Equals(Environment.GetEnvironmentVariable("AGL_PREVIEW"), "1", StringComparison.OrdinalIgnoreCase);
            return env;
        }
    }

    public sealed class DriveEntry
    {
        /// <summary>Short display name: "/" for the drive holding the home folder, otherwise the mount point.</summary>
        public string Name { get; set; }
        /// <summary>Mount point, e.g. "/" or "/mnt/games". Used as the drive identity.</summary>
        public string RootPath { get; set; }
        /// <summary>Muted second line: "Sistem · btrfs", "Samsung SSD · ext4"...</summary>
        public string VolumeLabel { get; set; }
        public string FileSystem { get; set; }
        public DriveType DriveType { get; set; }
        public string TypeLabel { get; set; }
        public long TotalBytes { get; set; }
        public long FreeBytes { get; set; }
        public double FreePercent { get; set; }
        public double UsedPercent { get; set; }
        /// <summary>Folder on this drive where moved games are placed ("~/Games" for the home drive, "&lt;mount&gt;/AnimeGamesLauncher" for others).</summary>
        public string TargetBase { get; set; }
        public bool IsHomeDrive { get; set; }

        public bool IsFixed { get { return DriveType == DriveType.Fixed; } }
        public bool IsRemovable { get { return DriveType == DriveType.Removable; } }
        public bool IsNetwork { get { return DriveType == DriveType.Network; } }
    }

    public sealed class DetectedGame
    {
        public GameDefinition Definition { get; set; }
        public bool IsInstalled { get; set; }
        /// <summary>Real on-disk folder (the folder that would be moved).</summary>
        public string InstallPath { get; set; }
        /// <summary>Older symlink locations that point at <see cref="InstallPath"/>.</summary>
        public IList<string> LinkPaths { get; set; }
        /// <summary>Executable started by the "Main" button.</summary>
        public string ExePath { get; set; }
        /// <summary>Launcher executable (HoYoPlay, Gryphline, Kuro...) if present.</summary>
        public string LauncherPath { get; set; }
        public bool IsCustomPath { get; set; }
        /// <summary>Steam app id when the folder is inside a Steam library (steamapps/common/&lt;folder&gt;).</summary>
        public string SteamAppId { get; set; }
        /// <summary>Mount point of the drive holding the game (identity of <see cref="DriveEntry.RootPath"/>).</summary>
        public string DriveRoot { get; set; }
        public string DriveName { get; set; }
        /// <summary>True when the values come from the Windows preview data set (no real files on disk).</summary>
        public bool IsPreview { get; set; }

        public DetectedGame()
        {
            LinkPaths = new List<string>();
        }

        public string LinkPath
        {
            get { return LinkPaths.Count > 0 ? LinkPaths[0] : null; }
        }

        public string FolderName
        {
            get { return IsInstalled && InstallPath != null ? Path.GetFileName(InstallPath.TrimEnd('/')) : null; }
        }
    }

    public enum MovePhase
    {
        Preparing,
        Copying,
        Verifying,
        Finalizing,
        Done,
        Cancelled
    }

    public sealed class FolderStats
    {
        public long TotalBytes { get; set; }
        public int FileCount { get; set; }
        public int DirectoryCount { get; set; }
    }

    public sealed class MoveProgress
    {
        public MovePhase Phase { get; set; }
        public double Percent { get; set; }
        public long CopiedBytes { get; set; }
        public long TotalBytes { get; set; }
        public int FilesCopied { get; set; }
        public int TotalFiles { get; set; }
        public double BytesPerSecond { get; set; }
        public TimeSpan? Eta { get; set; }
        public string Message { get; set; }
    }

    public sealed class GameMoveOptions
    {
        public string SourcePath { get; set; }
        public string DestinationPath { get; set; }
        public bool CreateJunction { get; set; }
        public long MarginBytes { get; set; }
        public IList<string> RepointLinkPaths { get; set; }
        public IList<string> AdditionalWatchPaths { get; set; }

        public GameMoveOptions()
        {
            CreateJunction = true;
            MarginBytes = 256L * 1024 * 1024;
            RepointLinkPaths = new List<string>();
            AdditionalWatchPaths = new List<string>();
        }
    }

    public sealed class MoveValidationResult
    {
        public bool IsValid { get; set; }
        public string Message { get; set; }
        public string NormalizedSourcePath { get; set; }
        public string NormalizedDestinationPath { get; set; }
        public FolderStats SourceStats { get; set; }
        public long DestinationFreeBytes { get; set; }
        public long FreeBytesAfterMove { get; set; }
        public string DestinationRoot { get; set; }
        public IList<string> RunningProcesses { get; set; }

        public MoveValidationResult()
        {
            RunningProcesses = new List<string>();
        }
    }

    public sealed class MoveResult
    {
        public bool Success { get; set; }
        public bool Cancelled { get; set; }
        public string SourcePath { get; set; }
        public string DestinationPath { get; set; }
        public long TotalBytes { get; set; }
        public int TotalFiles { get; set; }
        public TimeSpan Elapsed { get; set; }
        public bool JunctionCreated { get; set; }
        public string Warning { get; set; }
        public string Message { get; set; }
    }

    public sealed class GameMoveException : Exception
    {
        public GameMoveException(string message) : base(message) { }
        public GameMoveException(string message, Exception inner) : base(message, inner) { }
    }
}
