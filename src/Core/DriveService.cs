using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AnimeGamesLauncher.Core
{
    public static class DriveService
    {
        public static List<DriveEntry> GetDrives()
        {
            List<DriveEntry> result = new List<DriveEntry>();
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady) continue;
                    if (drive.DriveType == DriveType.CDRom || drive.DriveType == DriveType.NoRootDirectory) continue;

                    long total = drive.TotalSize;
                    long free = drive.TotalFreeSpace;
                    string label;
                    try { label = drive.VolumeLabel; }
                    catch { label = string.Empty; }
                    if (string.IsNullOrWhiteSpace(label))
                    {
                        label = drive.DriveType == DriveType.Fixed ? "Cakera Tempatan" : "Tanpa Label";
                    }

                    DriveEntry entry = new DriveEntry();
                    entry.Name = drive.Name.Substring(0, 2).ToUpperInvariant();
                    entry.RootPath = drive.RootDirectory.FullName;
                    entry.VolumeLabel = label.Trim();
                    try { entry.FileSystem = drive.DriveFormat; } catch { entry.FileSystem = string.Empty; }
                    entry.DriveType = drive.DriveType;
                    entry.TypeLabel = TypeLabel(drive.DriveType);
                    entry.TotalBytes = total;
                    entry.FreeBytes = free;
                    entry.FreePercent = total > 0 ? free * 100.0 / total : 0;
                    entry.UsedPercent = total > 0 ? (total - free) * 100.0 / total : 0;
                    result.Add(entry);
                }
                catch
                {
                    // Skip drives that cannot be queried (for example an empty card reader).
                }
            }
            return result.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public static string TypeLabel(DriveType type)
        {
            switch (type)
            {
                case DriveType.Fixed: return "Pemacu tetap";
                case DriveType.Removable: return "Pemacu boleh alih";
                case DriveType.Network: return "Drive rangkaian";
                case DriveType.Ram: return "Cakera RAM";
                default: return "Pemacu";
            }
        }

        /// <summary>
        /// Picks the local drive with the most free space that can hold the folder plus the safety margin.
        /// </summary>
        public static DriveEntry GetRecommendedDrive(IEnumerable<DriveEntry> drives, string sourceRoot, long folderBytes, long marginBytes)
        {
            if (drives == null) return null;
            string src = (sourceRoot ?? string.Empty).TrimEnd('\\');
            return drives
                .Where(d => !string.Equals(d.RootPath.TrimEnd('\\'), src, StringComparison.OrdinalIgnoreCase))
                .Where(d => !d.IsNetwork)
                .Where(d => d.FreeBytes >= folderBytes + marginBytes)
                .OrderByDescending(d => d.FreeBytes)
                .FirstOrDefault();
        }

        public static long GetAvailableFreeSpace(string rootPath)
        {
            DriveInfo drive = new DriveInfo(Path.GetPathRoot(rootPath));
            return drive.AvailableFreeSpace;
        }
    }
}
