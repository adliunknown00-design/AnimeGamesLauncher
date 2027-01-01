using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Folder statistics and safe deletion for Linux. Symbolic links are never followed:
    /// they are not counted as folder content and deleting a folder removes the links themselves.
    /// </summary>
    public static class LinuxFolderScanner
    {
        /// <summary>True when the path itself is a symbolic link (works for broken links too).</summary>
        public static bool IsSymlink(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                if (new DirectoryInfo(path).LinkTarget != null) return true;
            }
            catch { }
            try { return new FileInfo(path).LinkTarget != null; }
            catch { return false; }
        }

        /// <summary>True when something (file, directory, or even a broken symlink) exists at the path.</summary>
        public static bool EntryExists(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            if (File.Exists(path) || Directory.Exists(path)) return true;
            return IsSymlink(path);
        }

        /// <summary>
        /// Counts files, directories and total bytes under a folder.
        /// Symbolic links (and anything else that is not a regular file or folder) are skipped.
        /// </summary>
        public static FolderStats Scan(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Path is empty.", "path");
            DirectoryInfo root = new DirectoryInfo(path);
            if (!root.Exists) throw new DirectoryNotFoundException("Folder not found: " + path);

            FolderStats stats = new FolderStats();
            Stack<DirectoryInfo> pending = new Stack<DirectoryInfo>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                DirectoryInfo dir = pending.Pop();
                stats.DirectoryCount++;

                IEnumerable<FileSystemInfo> entries;
                try { entries = dir.EnumerateFileSystemInfos().ToList(); }
                catch (UnauthorizedAccessException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                catch (IOException) { continue; }

                foreach (FileSystemInfo entry in entries)
                {
                    if (entry.LinkTarget != null) continue; // never follow or count symbolic links

                    DirectoryInfo sub = entry as DirectoryInfo;
                    if (sub != null)
                    {
                        pending.Push(sub);
                        continue;
                    }
                    FileInfo file = entry as FileInfo;
                    if (file != null)
                    {
                        try
                        {
                            stats.TotalBytes += file.Length;
                            stats.FileCount++;
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            }
            return stats;
        }

        /// <summary>
        /// Recursively deletes a directory without following symbolic links.
        /// If the path itself is a link, only the link is removed.
        /// </summary>
        public static void DeleteDirectorySafe(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return;
            DirectoryInfo root = new DirectoryInfo(path);
            if (IsSymlink(path))
            {
                DeleteLink(path);
                return;
            }
            if (!root.Exists) return;

            foreach (FileSystemInfo entry in root.EnumerateFileSystemInfos().ToList())
            {
                if (entry.LinkTarget != null)
                {
                    DeleteLink(entry.FullName);
                    continue;
                }
                DirectoryInfo sub = entry as DirectoryInfo;
                if (sub != null)
                {
                    DeleteDirectorySafe(sub.FullName);
                    continue;
                }
                try { MakeWritable(entry); } catch { }
                File.Delete(entry.FullName);
            }
            try { MakeWritable(root); } catch { }
            Directory.Delete(path, false);
        }

        /// <summary>Deletes the symbolic link itself (never its target).</summary>
        public static void DeleteLink(string path)
        {
            if (Directory.Exists(path) && !IsSymlink(path))
            {
                throw new IOException("Not a symbolic link: " + path);
            }
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, false);
                else File.Delete(path);
            }
            catch (UnauthorizedAccessException)
            {
                File.Delete(path);
            }
        }

        public static void TryDeleteDirectory(string path)
        {
            try { DeleteDirectorySafe(path); } catch { }
        }

        private static void MakeWritable(FileSystemInfo info)
        {
            if (OperatingSystem.IsWindows()) return;
            try
            {
                UnixFileMode mode = File.GetUnixFileMode(info.FullName);
                UnixFileMode wanted = mode | UnixFileMode.UserWrite | UnixFileMode.UserRead | UnixFileMode.UserExecute;
                if (wanted != mode) File.SetUnixFileMode(info.FullName, wanted);
            }
            catch { }
        }
    }
}
