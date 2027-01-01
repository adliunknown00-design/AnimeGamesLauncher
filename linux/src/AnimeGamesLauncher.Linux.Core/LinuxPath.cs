using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Path, formatting and shell helpers for the Linux edition.
    /// All paths are handled the POSIX way ("/mnt/games/...").
    /// </summary>
    public static class LinuxPath
    {
        public static bool IsLinux { get { return OperatingSystem.IsLinux(); } }

        /// <summary>Path comparison is case-sensitive on Linux, case-insensitive when previewed on Windows.</summary>
        public static StringComparison Comparison
        {
            get { return OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal; }
        }

        public static StringComparer Comparer
        {
            get { return OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal; }
        }

        public static string GetHome()
        {
            string home = Environment.GetEnvironmentVariable("HOME");
            if (string.IsNullOrWhiteSpace(home)) home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return home ?? string.Empty;
        }

        public static bool EqualsPath(string a, string b)
        {
            if (a == null || b == null) return false;
            return string.Equals(a, b, Comparison);
        }

        /// <summary>Full path without a trailing separator (except for a root such as "/").</summary>
        public static string NormalizeDirectory(string path)
        {
            if (path == null) throw new ArgumentNullException("path");
            string trimmed = path.Trim().Trim('"');
            if (trimmed.Length == 0) throw new ArgumentException("Empty path.", "path");

            if (trimmed == "~") trimmed = GetHome();
            else if (trimmed.StartsWith("~/", StringComparison.Ordinal) || trimmed.StartsWith("~\\", StringComparison.Ordinal))
                trimmed = Path.Combine(GetHome(), trimmed.Substring(2));

            string full = Path.GetFullPath(trimmed);
            string root = Path.GetPathRoot(full) ?? string.Empty;
            if (!string.Equals(full, root, Comparison) && full.Length > root.Length)
            {
                full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (full.Length == 0) full = root;
            }
            return full;
        }

        public static bool IsRoot(string fullPath)
        {
            string full = NormalizeDirectory(fullPath);
            string root = Path.GetPathRoot(full) ?? string.Empty;
            string a = full.TrimEnd('/', '\\');
            string b = root.TrimEnd('/', '\\');
            return string.Equals(a, b, Comparison);
        }

        /// <summary>True when child is the same path as parent, or is located inside parent.</summary>
        public static bool IsSameOrInside(string child, string parent)
        {
            string c, p;
            try { c = NormalizeDirectory(child); p = NormalizeDirectory(parent); }
            catch { return false; }
            if (string.Equals(c, p, Comparison)) return true;
            string prefix = p.EndsWith("/", StringComparison.Ordinal) || p.EndsWith("\\", StringComparison.Ordinal) ? p : p + Path.DirectorySeparatorChar;
            return c.StartsWith(prefix, Comparison);
        }

        /// <summary>
        /// Resolves symbolic links in every component of the path (like realpath), so the returned
        /// path is the real on-disk folder. Falls back to the normalized path if anything fails or
        /// when the path does not exist. On Windows (preview/tests) the path is only normalized.
        /// </summary>
        public static string ResolveFinalPath(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return path;
            string normalized;
            try { normalized = NormalizeDirectory(path); }
            catch { return path; }
            if (!IsLinux) return normalized;

            try
            {
                for (int guard = 0; guard < 40; guard++)
                {
                    string[] parts = normalized.Split('/', StringSplitOptions.RemoveEmptyEntries);
                    string current = "/";
                    bool changed = false;
                    for (int i = 0; i < parts.Length; i++)
                    {
                        string next = current == "/" ? "/" + parts[i] : current + "/" + parts[i];
                        string target = ReadLink(next);
                        if (target == null)
                        {
                            current = next;
                            continue;
                        }
                        if (!target.StartsWith("/", StringComparison.Ordinal))
                        {
                            target = current == "/" ? "/" + target : current + "/" + target;
                        }
                        string rest = i + 1 < parts.Length ? string.Join("/", parts, i + 1, parts.Length - i - 1) : string.Empty;
                        string combined = rest.Length > 0 ? target.TrimEnd('/') + "/" + rest : target;
                        normalized = NormalizeDirectory(combined);
                        changed = true;
                        break;
                    }
                    if (!changed) return normalized;
                }
            }
            catch { }
            return normalized;
        }

        internal static string ReadLink(string path)
        {
            try
            {
                // LinkTarget returns null when the path is not a symbolic link (or does not exist).
                string target = new DirectoryInfo(path).LinkTarget;
                if (!string.IsNullOrEmpty(target)) return target;
            }
            catch { }
            try
            {
                string target = new FileInfo(path).LinkTarget;
                if (!string.IsNullOrEmpty(target)) return target;
            }
            catch { }
            return null;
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

        /// <summary>Quotes a value for /bin/sh (single quotes, embedded quotes escaped).</summary>
        public static string QuoteShell(string value)
        {
            if (value == null) value = string.Empty;
            return "'" + value.Replace("'", "'\\''") + "'";
        }

        public static string Combine(string root, string relative)
        {
            return Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
        }

        /// <summary>
        /// Directory part of a path. Paths starting with "/" are handled with POSIX rules even when
        /// running on Windows (preview data), so "/mnt/games/x.exe" never becomes "\mnt\games".
        /// </summary>
        public static string GetDirectoryName(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            if (path[0] != '/') return Path.GetDirectoryName(path);
            string trimmed = path.TrimEnd('/');
            if (trimmed.Length == 0) return "/";
            int idx = trimmed.LastIndexOf('/');
            if (idx < 0) return string.Empty;
            return idx == 0 ? "/" : trimmed.Substring(0, idx);
        }

        /// <summary>Last name of a POSIX or native path.</summary>
        public static string GetFileName(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            if (path[0] != '/') return Path.GetFileName(path);
            string trimmed = path.TrimEnd('/');
            if (trimmed.Length == 0) return string.Empty;
            int idx = trimmed.LastIndexOf('/');
            return idx < 0 ? trimmed : trimmed.Substring(idx + 1);
        }
    }
}
