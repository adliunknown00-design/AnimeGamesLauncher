using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Enumerates real storage mounts on Linux from /proc/self/mountinfo instead of drive letters.
    /// The mount holding the user's home folder is shown as "Sistem"; user mounts (/mnt, /media,
    /// /run/media, extra top-level mounts) are shown with their mount point.
    /// </summary>
    public static class LinuxDrives
    {
        public sealed class MountRecord
        {
            public string MountPoint;
            public string FileSystem;
            public string Source;
        }

        private static readonly HashSet<string> PseudoFileSystems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "proc", "sysfs", "devtmpfs", "devpts", "tmpfs", "ramfs", "cgroup", "cgroup2", "pstore", "securityfs",
            "debugfs", "tracefs", "configfs", "fusectl", "mqueue", "hugetlbfs", "bpf", "autofs", "binfmt_misc",
            "efivarfs", "nsfs", "rpc_pipefs", "selinuxfs", "squashfs", "overlay", "erofs", "romfs", "iso9660",
            "udf", "fuse.portal", "fuse.gvfsd-fuse", "fuse.doc", "fuse.avfsd", "fuse.lxcfs", "devfs", "rootfs",
            "shiftfs", "fuse.snapfuse", "fuse.xdg-document-portal", "fuse.xdg-permission-store"
        };

        private static readonly HashSet<string> NetworkFileSystems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "nfs", "nfs4", "cifs", "smb3", "smbfs", "sshfs", "fuse.sshfs", "fuse.rclone", "ceph", "glusterfs",
            "afpfs", "davfs", "fuse.davfs2", "fuse.smbnetfs", "9p", "fuse.curlftpfs", "fuse.cephfs", "fuse.glusterfs"
        };

        private static readonly HashSet<string> RemovableFileSystems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "vfat", "msdos", "fat", "exfat", "ntfs", "ntfs3", "fuseblk", "hfsplus", "hfs"
        };

        private static readonly HashSet<string> SystemTopLevel = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "boot", "efi", "var", "usr", "etc", "tmp", "opt", "root", "dev", "proc", "sys", "run", "snap",
            "lost+found", "bin", "sbin", "lib", "lib32", "lib64", "libx32"
        };

        private static readonly string[] UserMountPrefixes =
        {
            "/mnt/", "/media/", "/run/media/", "/run/mount/", "/run/udisks2/", "/vol/", "/volumes/",
            "/data/", "/storage/", "/srv/", "/home/", "/var/mnt/", "/var/media/", "/var/run/media/"
        };

        private static readonly string[] IgnoredPathPrefixes =
        {
            "/snap", "/var/lib/snapd", "/var/lib/docker", "/var/lib/containers", "/var/lib/flatpak",
            "/run/containers", "/run/user", "/sys/", "/proc/", "/dev/"
        };

        public static List<DriveEntry> GetDrives(LinuxEnvironment env)
        {
            if (env.IsPreview) return PreviewData.GetDrives(env);
            try { return GetLinuxDrives(env); }
            catch { return new List<DriveEntry>(); }
        }

        /// <summary>A mount point selected as a usable game drive (no size information yet).</summary>
        public sealed class MountDrive
        {
            public string MountPoint { get; set; }
            public string FileSystem { get; set; }
            public string Source { get; set; }
            public bool IsHome { get; set; }
            public DriveType DriveType { get; set; }
        }

        private static List<DriveEntry> GetLinuxDrives(LinuxEnvironment env)
        {
            string mountInfoPath = env.MountInfoPath;
            if (string.IsNullOrEmpty(mountInfoPath) || !File.Exists(mountInfoPath)) mountInfoPath = "/proc/self/mountinfo";
            if (!File.Exists(mountInfoPath)) return new List<DriveEntry>();

            string homeReal = LinuxPath.ResolveFinalPath(env.HomeDir);
            List<MountDrive> selected = SelectMounts(File.ReadAllLines(mountInfoPath), homeReal);
            Dictionary<string, string> labels = ReadDiskLabels();

            List<DriveEntry> result = new List<DriveEntry>();
            foreach (MountDrive mount in selected)
            {
                MountRecord m = new MountRecord { MountPoint = mount.MountPoint, FileSystem = mount.FileSystem, Source = mount.Source };
                DriveEntry entry = BuildEntry(m, mount.IsHome, labels, env);
                if (entry != null) result.Add(entry);
            }

            return result
                .OrderBy(d => d.IsHomeDrive ? 0 : 1)
                .ThenBy(d => d.Name, StringComparer.Ordinal)
                .ToList();
        }

        /// <summary>
        /// Pure mount selection (no disk access): keeps the home mount and user storage mounts,
        /// skips pseudo/system filesystems, snap/loop mounts and system partitions.
        /// </summary>
        public static List<MountDrive> SelectMounts(IEnumerable<string> mountInfoLines, string homeReal)
        {
            List<MountRecord> mounts = ParseMountInfo(mountInfoLines as string[] ?? mountInfoLines.ToArray());
            Dictionary<string, MountRecord> byMount = new Dictionary<string, MountRecord>(LinuxPath.Comparer);
            foreach (MountRecord m in mounts)
            {
                if (!IsUsable(m)) continue;
                byMount[m.MountPoint] = m; // the last entry is the visible mount when the same point is mounted twice
            }

            MountRecord homeMount = null;
            foreach (MountRecord m in byMount.Values)
            {
                if (!LinuxPath.IsSameOrInside(homeReal, m.MountPoint)) continue;
                if (homeMount == null || m.MountPoint.Length > homeMount.MountPoint.Length) homeMount = m;
            }

            List<MountDrive> result = new List<MountDrive>();
            foreach (MountRecord m in byMount.Values)
            {
                bool isHome = homeMount != null && string.Equals(m.MountPoint, homeMount.MountPoint, LinuxPath.Comparison);
                if (!isHome && !IsUserMount(m.MountPoint)) continue;
                result.Add(new MountDrive
                {
                    MountPoint = m.MountPoint,
                    FileSystem = m.FileSystem,
                    Source = m.Source,
                    IsHome = isHome,
                    DriveType = ClassifyType(m, isHome)
                });
            }
            return result
                .OrderBy(d => d.IsHome ? 0 : 1)
                .ThenBy(d => d.MountPoint, StringComparer.Ordinal)
                .ToList();
        }

        public static List<MountRecord> ParseMountInfo(string[] lines)
        {
            List<MountRecord> result = new List<MountRecord>();
            foreach (string line in lines)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] fields = line.Split(' ');
                if (fields.Length < 10) continue;
                int dash = Array.IndexOf(fields, "-");
                if (dash < 6 || dash + 2 >= fields.Length) continue;

                string mountPoint = UnescapeMountField(fields[4]);
                MountRecord record = new MountRecord();
                record.MountPoint = mountPoint.Length > 1 ? mountPoint.TrimEnd('/') : mountPoint;
                record.FileSystem = fields[dash + 1];
                record.Source = UnescapeMountField(fields[dash + 2]);
                result.Add(record);
            }
            return result;
        }

        public static string UnescapeMountField(string value)
        {
            if (string.IsNullOrEmpty(value) || value.IndexOf('\\') < 0) return value;
            return value.Replace("\\040", " ").Replace("\\011", "\t").Replace("\\012", "\n").Replace("\\134", "\\");
        }

        private static bool IsUsable(MountRecord m)
        {
            string fs = m.FileSystem ?? string.Empty;
            string mp = m.MountPoint ?? string.Empty;
            if (mp.Length == 0) return false;
            if (PseudoFileSystems.Contains(fs)) return false;
            if (string.IsNullOrEmpty(m.Source) || m.Source == "none") return false;
            if (m.Source.StartsWith("/dev/loop", StringComparison.Ordinal)) return false;

            foreach (string ignored in IgnoredPathPrefixes)
            {
                if (mp.Equals(ignored, StringComparison.Ordinal) || mp.StartsWith(ignored + "/", StringComparison.Ordinal)) return false;
            }
            // The EFI system partition and /boot are not game storage.
            if (mp == "/boot" || mp.StartsWith("/boot/", StringComparison.Ordinal) || mp == "/efi") return false;
            return true;
        }

        private static bool IsUserMount(string mountPoint)
        {
            if (mountPoint == "/") return false;
            foreach (string prefix in UserMountPrefixes)
            {
                if (mountPoint.StartsWith(prefix, StringComparison.Ordinal)) return true;
            }
            // A mount at the top level (for example /games or /storage2) that is not a system folder.
            string trimmed = mountPoint.Trim('/');
            if (trimmed.Length == 0) return false;
            int slash = trimmed.IndexOf('/');
            string first = slash < 0 ? trimmed : trimmed.Substring(0, slash);
            if (string.Equals(first, "mnt", StringComparison.Ordinal) || string.Equals(first, "media", StringComparison.Ordinal)) return slash >= 0;
            return !SystemTopLevel.Contains(first);
        }

        private static DriveEntry BuildEntry(MountRecord m, bool isHome, Dictionary<string, string> labels, LinuxEnvironment env)
        {
            DriveEntry entry = new DriveEntry();
            entry.RootPath = m.MountPoint;
            entry.IsHomeDrive = isHome;
            entry.FileSystem = m.FileSystem ?? string.Empty;
            entry.DriveType = ClassifyType(m, isHome);
            entry.Name = isHome ? Loc.Get("Lx_Drive_System") : m.MountPoint;

            string label = null;
            if (!isHome && !string.IsNullOrEmpty(m.Source))
            {
                labels.TryGetValue(m.Source, out label);
            }
            string pretty = isHome ? Loc.Get("Lx_Drive_System") : (!string.IsNullOrWhiteSpace(label) ? label : BaseName(m.MountPoint));
            entry.VolumeLabel = string.IsNullOrEmpty(entry.FileSystem) ? pretty : Loc.Format("Lx_Drive_ModelFormat", pretty, entry.FileSystem);
            entry.TypeLabel = DriveTypeLabel(entry.DriveType);

            long total = 0, free = 0;
            try
            {
                DriveInfo info = new DriveInfo(m.MountPoint);
                total = info.TotalSize;
                free = info.AvailableFreeSpace;
            }
            catch { }

            entry.TotalBytes = total;
            entry.FreeBytes = free;
            entry.FreePercent = total > 0 ? free * 100.0 / total : 0;
            entry.UsedPercent = total > 0 ? (total - free) * 100.0 / total : 0;
            return entry;
        }

        private static string BaseName(string mountPoint)
        {
            string trimmed = (mountPoint ?? string.Empty).TrimEnd('/');
            int slash = trimmed.LastIndexOf('/');
            string name = slash >= 0 ? trimmed.Substring(slash + 1) : trimmed;
            return string.IsNullOrEmpty(name) ? "/" : name;
        }

        private static DriveType ClassifyType(MountRecord m, bool isHome)
        {
            string fs = m.FileSystem ?? string.Empty;
            if (NetworkFileSystems.Contains(fs) || fs.StartsWith("fuse.sshfs", StringComparison.OrdinalIgnoreCase)) return DriveType.Network;
            if (RemovableFileSystems.Contains(fs)) return DriveType.Removable;
            if (m.MountPoint.StartsWith("/run/media/", StringComparison.Ordinal) || m.MountPoint.StartsWith("/media/", StringComparison.Ordinal)) return DriveType.Removable;
            return DriveType.Fixed;
        }

        public static string DriveTypeLabel(DriveType type)
        {
            switch (type)
            {
                case DriveType.Fixed: return Loc.Get("Drive_TypeFixed");
                case DriveType.Removable: return Loc.Get("Drive_TypeRemovable");
                case DriveType.Network: return Loc.Get("Drive_TypeNetwork");
                case DriveType.Ram: return Loc.Get("Drive_TypeRam");
                default: return Loc.Get("Drive_TypeOther");
            }
        }

        /// <summary>Reads filesystem labels from /dev/disk/by-label symlinks (device path → label).</summary>
        private static Dictionary<string, string> ReadDiskLabels()
        {
            Dictionary<string, string> result = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                const string dir = "/dev/disk/by-label";
                if (!Directory.Exists(dir)) return result;
                foreach (string entry in Directory.EnumerateFileSystemEntries(dir))
                {
                    try
                    {
                        string label = Path.GetFileName(entry).Replace("\\x20", " ");
                        FileSystemInfo target = File.ResolveLinkTarget(entry, true);
                        if (target == null) continue;
                        result[target.FullName] = label;
                        result[entry] = label;
                    }
                    catch { }
                }
            }
            catch { }
            return result;
        }

        public static DriveEntry GetDriveForPath(IEnumerable<DriveEntry> drives, string path)
        {
            if (drives == null || string.IsNullOrWhiteSpace(path)) return null;
            string normalized, real;
            try
            {
                normalized = LinuxPath.NormalizeDirectory(path);
                real = LinuxPath.ResolveFinalPath(normalized);
            }
            catch { return null; }

            DriveEntry best = null;
            foreach (DriveEntry drive in drives)
            {
                if (drive == null || string.IsNullOrEmpty(drive.RootPath)) continue;
                if (!LinuxPath.IsSameOrInside(normalized, drive.RootPath) && !LinuxPath.IsSameOrInside(real, drive.RootPath)) continue;
                if (best == null || drive.RootPath.Length > best.RootPath.Length) best = drive;
            }
            if (best == null)
            {
                foreach (DriveEntry drive in drives)
                {
                    if (drive != null && LinuxPath.IsRoot(drive.RootPath)) { best = drive; break; }
                }
            }
            return best;
        }

        /// <summary>Folder on the drive where moved games are placed. Created on demand when possible.</summary>
        public static string GetTargetBase(DriveEntry drive, LinuxEnvironment env)
        {
            if (drive == null) return null;
            if (!string.IsNullOrEmpty(drive.TargetBase)) return drive.TargetBase;
            if (drive.IsHomeDrive)
            {
                drive.TargetBase = Path.Combine(env.HomeDir, "Games");
                return drive.TargetBase;
            }
            if (drive.IsNetwork)
            {
                drive.TargetBase = drive.RootPath;
                return drive.TargetBase;
            }

            string games = Path.Combine(drive.RootPath, "Games");
            if (Directory.Exists(games)) { drive.TargetBase = games; return games; }

            string agl = Path.Combine(drive.RootPath, "AnimeGamesLauncher");
            if (Directory.Exists(agl)) { drive.TargetBase = agl; return agl; }

            if (!string.IsNullOrWhiteSpace(env.UserName))
            {
                string userDir = Path.Combine(drive.RootPath, env.UserName);
                if (Directory.Exists(userDir)) { drive.TargetBase = userDir; return userDir; }
            }
            try
            {
                Directory.CreateDirectory(agl);
                drive.TargetBase = agl;
                return agl;
            }
            catch { }
            drive.TargetBase = games;
            return games;
        }

        /// <summary>Picks the local drive with the most free space that can hold the folder plus the margin.</summary>
        public static DriveEntry GetRecommendedDrive(IEnumerable<DriveEntry> drives, string sourceRoot, long folderBytes, long marginBytes)
        {
            if (drives == null) return null;
            string src = (sourceRoot ?? string.Empty).TrimEnd('/', '\\');
            return drives
                .Where(d => d != null && !d.IsNetwork)
                .Where(d => !string.Equals(d.RootPath.TrimEnd('/', '\\'), src, LinuxPath.Comparison))
                .Where(d => d.FreeBytes >= folderBytes + marginBytes)
                .OrderByDescending(d => d.FreeBytes)
                .FirstOrDefault();
        }

        public static long GetAvailableFreeSpace(string rootPath)
        {
            try { return new DriveInfo(rootPath).AvailableFreeSpace; }
            catch { return 0; }
        }
    }
}
