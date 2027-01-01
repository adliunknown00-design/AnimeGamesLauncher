using System;
using System.Collections.Generic;
using System.IO;

namespace AnimeGamesLauncher.Core
{
    public static class FolderScanner
    {
        /// <summary>
        /// Counts files, directories and total bytes under a folder.
        /// Reparse points (junctions / symbolic links) are not followed.
        /// </summary>
        public static FolderStats Scan(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException(Loc.Get("Scanner_EmptyPath"), "path");
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException(Loc.Format("Scanner_FolderNotFound", path));

            FolderStats stats = new FolderStats();
            Stack<string> pending = new Stack<string>();
            pending.Push(Path.GetFullPath(path));

            while (pending.Count > 0)
            {
                string dir = pending.Pop();
                stats.DirectoryCount++;

                List<string> entries;
                try
                {
                    entries = new List<string>(Directory.EnumerateFileSystemEntries(dir));
                }
                catch (UnauthorizedAccessException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                catch (IOException) { continue; }

                foreach (string entry in entries)
                {
                    FileAttributes attributes;
                    try { attributes = File.GetAttributes(entry); }
                    catch (IOException) { continue; }
                    catch (UnauthorizedAccessException) { continue; }

                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        // Do not traverse junctions or symbolic links.
                        continue;
                    }

                    if ((attributes & FileAttributes.Directory) != 0)
                    {
                        pending.Push(entry);
                    }
                    else
                    {
                        try
                        {
                            FileInfo info = new FileInfo(entry);
                            stats.TotalBytes += info.Length;
                            stats.FileCount++;
                        }
                        catch (IOException) { }
                        catch (UnauthorizedAccessException) { }
                    }
                }
            }
            return stats;
        }

        public static bool IsReparsePoint(string path)
        {
            try
            {
                FileAttributes attrs = File.GetAttributes(path);
                return (attrs & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Recursively deletes a directory without following junctions or symbolic links.
        /// </summary>
        public static void DeleteDirectorySafe(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;

            FileAttributes rootAttrs = File.GetAttributes(path);
            if ((rootAttrs & FileAttributes.ReparsePoint) != 0)
            {
                Directory.Delete(path, false);
                return;
            }

            foreach (string entry in Directory.EnumerateFileSystemEntries(path))
            {
                FileAttributes attrs = File.GetAttributes(entry);
                if ((attrs & FileAttributes.ReparsePoint) != 0)
                {
                    if ((attrs & FileAttributes.Directory) != 0) Directory.Delete(entry, false);
                    else File.Delete(entry);
                    continue;
                }

                if ((attrs & FileAttributes.Directory) != 0)
                {
                    DeleteDirectorySafe(entry);
                }
                else
                {
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(entry, attrs & ~FileAttributes.ReadOnly);
                    }
                    File.Delete(entry);
                }
            }

            FileAttributes finalAttrs = File.GetAttributes(path);
            if ((finalAttrs & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(path, finalAttrs & ~FileAttributes.ReadOnly);
            }
            Directory.Delete(path, false);
        }

        public static void TryDeleteDirectory(string path)
        {
            try { DeleteDirectorySafe(path); }
            catch { }
        }
    }
}
