using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace AnimeGamesLauncher.Core
{
    public static class PathUtil
    {
        private const uint FileReadAttributes = 0x80;
        private const uint FileShareAll = 0x7;
        private const uint OpenExisting = 3;
        private const uint FileFlagBackupSemantics = 0x02000000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateFileW(string lpFileName, uint dwDesiredAccess, uint dwShareMode,
            IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandleW(IntPtr hFile, StringBuilder lpszFilePath, uint cchFilePath, uint dwFlags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        /// <summary>
        /// Resolves junctions / symbolic links to the real on-disk path of an existing folder.
        /// Falls back to the normalized path when the folder cannot be opened.
        /// </summary>
        public static string ResolveFinalPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return path;

            string normalized;
            try { normalized = NormalizeDirectory(path); }
            catch { return path; }

            string openPath = normalized;
            if (openPath.Length >= 248 && !openPath.StartsWith("\\\\?\\", StringComparison.Ordinal))
            {
                openPath = openPath.StartsWith("\\\\", StringComparison.Ordinal) ? "\\\\?\\UNC\\" + openPath.Substring(2) : "\\\\?\\" + openPath;
            }

            IntPtr handle = CreateFileW(openPath, FileReadAttributes, FileShareAll, IntPtr.Zero, OpenExisting, FileFlagBackupSemantics, IntPtr.Zero);
            if (handle == new IntPtr(-1) || handle == IntPtr.Zero) return normalized;

            try
            {
                StringBuilder buffer = new StringBuilder(512);
                uint length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
                if (length == 0) return normalized;
                if (length >= buffer.Capacity)
                {
                    buffer = new StringBuilder((int)length + 2);
                    length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, 0);
                    if (length == 0 || length >= buffer.Capacity) return normalized;
                }

                string result = buffer.ToString();
                if (result.StartsWith("\\\\?\\UNC\\", StringComparison.OrdinalIgnoreCase))
                {
                    result = "\\\\" + result.Substring(8);
                }
                else if (result.StartsWith("\\\\?\\", StringComparison.Ordinal))
                {
                    result = result.Substring(4);
                }
                return NormalizeDirectory(result);
            }
            catch
            {
                return normalized;
            }
            finally
            {
                CloseHandle(handle);
            }
        }

        /// <summary>
        /// Returns a full path without a trailing separator (except for a drive root such as "D:\").
        /// </summary>
        public static string NormalizeDirectory(string path)
        {
            if (path == null) throw new ArgumentNullException("path");
            string trimmed = path.Trim().Trim('"');
            if (trimmed.Length == 0) throw new ArgumentException("Laluan kosong.", "path");
            string full = Path.GetFullPath(trimmed);
            string root = Path.GetPathRoot(full);
            if (!string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            {
                full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            return full;
        }

        public static bool IsDriveRoot(string fullPath)
        {
            string full = NormalizeDirectory(fullPath);
            string root = Path.GetPathRoot(full);
            return string.Equals(full.TrimEnd('\\', '/'), root.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// True if child is the same path as parent, or is located inside parent.
        /// </summary>
        public static bool IsSameOrInside(string child, string parent)
        {
            string c = NormalizeDirectory(child);
            string p = NormalizeDirectory(parent);
            if (string.Equals(c, p, StringComparison.OrdinalIgnoreCase)) return true;
            string prefix = p.EndsWith("\\", StringComparison.Ordinal) ? p : p + "\\";
            return c.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 0) bytes = 0;
            string[] units = { "B", "KB", "MB", "GB", "TB" };
            double value = bytes;
            int unit = 0;
            while (value >= 1024 && unit < units.Length - 1)
            {
                value /= 1024;
                unit++;
            }
            string format;
            if (unit == 0) format = "0";
            else if (value >= 100) format = "0";
            else if (value >= 10) format = "0.0";
            else format = "0.00";
            return value.ToString(format, CultureInfo.InvariantCulture) + " " + units[unit];
        }

        public static string FormatCount(int count)
        {
            return count.ToString("N0", CultureInfo.InvariantCulture);
        }

        public static string FormatDuration(TimeSpan duration)
        {
            if (duration.TotalSeconds < 1) return Loc.Get("Duration_LessThanSecond");
            if (duration.TotalSeconds < 60) return Loc.Format("Duration_Seconds", (int)Math.Ceiling(duration.TotalSeconds));
            if (duration.TotalMinutes < 60)
            {
                int minutes = (int)duration.TotalMinutes;
                int seconds = duration.Seconds;
                return seconds > 0 ? minutes + " min " + seconds + " s" : minutes + " min";
            }
            return Loc.Format("Duration_HoursMinutes", (int)duration.TotalHours, duration.Minutes);
        }

        public static string QuoteArgument(string value)
        {
            if (value == null) return "\"\"";
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }
    }
}
