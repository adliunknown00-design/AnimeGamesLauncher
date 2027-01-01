using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Detects whether a game folder is currently in use by any process.
    /// On Linux this inspects /proc: the executable link, the current directory and the command line
    /// (Wine/Proton keep the Windows executable path in the command line, and Steam games may run
    /// under a variety of helpers, so all three are checked).
    /// </summary>
    public static class LinuxProcesses
    {
        private sealed class ProcInfo
        {
            public int Pid;
            public string Comm;
            public List<string> Paths = new List<string>();
        }

        public static IList<string> FindRunningProcesses(string folder)
        {
            List<string> names = new List<string>();
            string root = null;
            try { root = LinuxPath.NormalizeDirectory(folder); }
            catch { return names; }
            string real = LinuxPath.ResolveFinalPath(root);
            List<string> roots = new List<string> { root };
            if (!LinuxPath.EqualsPath(real, root)) roots.Add(real);

            foreach (ProcInfo proc in EnumerateProcesses())
            {
                if (!MatchesAny(proc, roots)) continue;
                string label = string.IsNullOrEmpty(proc.Comm) ? "process" : proc.Comm;
                if (!names.Any(n => n.StartsWith(label + " (", StringComparison.OrdinalIgnoreCase)))
                {
                    names.Add(label + " (PID " + proc.Pid + ")");
                }
            }
            return names;
        }

        /// <summary>Returns the subset of roots that have at least one process running inside them.</summary>
        public static HashSet<string> FindRunningRoots(IEnumerable<string> roots)
        {
            HashSet<string> result = new HashSet<string>(LinuxPath.Comparer);
            List<string> candidates = new List<string>();
            List<string> expanded = new List<string>();
            foreach (string root in roots ?? Enumerable.Empty<string>())
            {
                if (string.IsNullOrWhiteSpace(root)) continue;
                string normalized;
                try { normalized = LinuxPath.NormalizeDirectory(root); }
                catch { continue; }
                candidates.Add(normalized);
                string real = LinuxPath.ResolveFinalPath(normalized);
                if (!LinuxPath.EqualsPath(real, normalized)) expanded.Add(real);
            }
            if (candidates.Count == 0) return result;

            foreach (ProcInfo proc in EnumerateProcesses())
            {
                foreach (string root in candidates)
                {
                    if (result.Contains(root)) continue;
                    bool match = MatchesAny(proc, new List<string> { root });
                    if (!match)
                    {
                        string real = LinuxPath.ResolveFinalPath(root);
                        if (!LinuxPath.EqualsPath(real, root)) match = MatchesAny(proc, new List<string> { real });
                    }
                    if (match) result.Add(root);
                }
            }
            return result;
        }

        public static bool IsAnyRunning(IEnumerable<string> folders)
        {
            return FindRunningRoots(folders).Count > 0;
        }

        private static bool MatchesAny(ProcInfo proc, List<string> roots)
        {
            foreach (string raw in proc.Paths)
            {
                if (string.IsNullOrEmpty(raw)) continue;
                foreach (string root in roots)
                {
                    if (LinuxPath.IsSameOrInside(raw, root)) return true;
                }
            }
            return false;
        }

        private static List<ProcInfo> EnumerateProcesses()
        {
            List<ProcInfo> list = new List<ProcInfo>();
            if (!OperatingSystem.IsLinux())
            {
                // Windows preview / tests: the managed API is enough.
                try
                {
                    foreach (Process process in Process.GetProcesses())
                    {
                        try
                        {
                            ProcInfo info = new ProcInfo();
                            info.Pid = process.Id;
                            info.Comm = process.ProcessName;
                            string exe = process.MainModule != null ? process.MainModule.FileName : null;
                            if (!string.IsNullOrEmpty(exe)) info.Paths.Add(exe);
                            list.Add(info);
                        }
                        catch { }
                        finally { process.Dispose(); }
                    }
                }
                catch { }
                return list;
            }

            int self = Environment.ProcessId;
            IEnumerable<string> dirs;
            try { dirs = Directory.EnumerateDirectories("/proc"); }
            catch { return list; }

            foreach (string dir in dirs)
            {
                string name = Path.GetFileName(dir);
                int pid;
                if (!int.TryParse(name, out pid) || pid == self) continue;

                ProcInfo info = new ProcInfo();
                info.Pid = pid;
                try { info.Comm = File.ReadAllText(Path.Combine(dir, "comm")).Trim(); }
                catch { info.Comm = "process"; }

                string exe = ReadLinkText(Path.Combine(dir, "exe"));
                if (!string.IsNullOrEmpty(exe))
                {
                    exe = StripDeletedSuffix(exe);
                    info.Paths.Add(exe);
                }
                string cwd = ReadLinkText(Path.Combine(dir, "cwd"));
                if (!string.IsNullOrEmpty(cwd)) info.Paths.Add(cwd);

                string cmdline = null;
                try { cmdline = File.ReadAllText(Path.Combine(dir, "cmdline")); }
                catch { }
                if (!string.IsNullOrEmpty(cmdline))
                {
                    // Wine stores the Windows path as Z:\home\user\... in the command line.
                    string unixCmdline = cmdline.Replace("Z:\\", "/").Replace("Z:/", "/").Replace('\\', '/');
                    foreach (string token in cmdline.Split('\0'))
                    {
                        if (token.Length == 0) continue;
                        string candidate = token;
                        int eq = candidate.IndexOf('=');
                        if (eq > 0 && candidate[0] != '/') candidate = candidate.Substring(eq + 1);
                        if (candidate.StartsWith("/", StringComparison.Ordinal)) info.Paths.Add(TrimDeleted(candidate));
                    }
                    foreach (string token in unixCmdline.Split('\0'))
                    {
                        string candidate = token;
                        int eq = candidate.IndexOf('=');
                        if (eq > 0 && candidate[0] != '/') candidate = candidate.Substring(eq + 1);
                        if (candidate.StartsWith("/", StringComparison.Ordinal)) info.Paths.Add(TrimDeleted(candidate));
                    }
                }

                // Wine/Proton load the Windows executable into the wine process; the mapped file is
                // visible in /proc/<pid>/maps even when the command line only carries a C:\ path.
                bool wineLike = (info.Comm ?? string.Empty).IndexOf("wine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                (exe ?? string.Empty).IndexOf("wine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                (exe ?? string.Empty).IndexOf("proton", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                (cmdline ?? string.Empty).IndexOf("wine", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                (cmdline ?? string.Empty).IndexOf("proton", StringComparison.OrdinalIgnoreCase) >= 0;
                if (wineLike)
                {
                    try
                    {
                        foreach (string line in File.ReadLines(Path.Combine(dir, "maps")))
                        {
                            int slash = line.IndexOf('/');
                            if (slash < 0) continue;
                            string mapped = line.Substring(slash).TrimEnd();
                            if (!mapped.StartsWith("/", StringComparison.Ordinal)) continue;
                            if (IsSystemLibraryPath(mapped)) continue;
                            if (!info.Paths.Contains(mapped)) info.Paths.Add(mapped);
                        }
                    }
                    catch { }
                }
                list.Add(info);
            }
            return list;
        }

        private static bool IsSystemLibraryPath(string path)
        {
            string[] prefixes = { "/usr/", "/lib/", "/lib64/", "/lib32/", "/nix/", "/proc/", "/sys/", "/dev/", "/etc/", "/run/current-system/", "/snap/", "/var/lib/flatpak/", "/app/" };
            foreach (string prefix in prefixes)
            {
                if (path.StartsWith(prefix, StringComparison.Ordinal)) return true;
            }
            return false;
        }

        private static string TrimDeleted(string path)
        {
            int idx = path.IndexOf(" (deleted)", StringComparison.Ordinal);
            return idx > 0 ? path.Substring(0, idx) : path;
        }

        private static string StripDeletedSuffix(string path)
        {
            return TrimDeleted(path);
        }

        private static string ReadLinkText(string path)
        {
            try
            {
                FileSystemInfo target = File.ResolveLinkTarget(path, false);
                return target != null ? target.FullName : null;
            }
            catch { return null; }
        }
    }
}
