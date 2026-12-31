using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Waits until a launched program and every process it started (children, grandchildren, ...)
    /// have exited. Official launchers are usually bootstrappers: launcher.exe starts HYP.exe or
    /// Games.exe and exits at once, so watching only the started process would restore the window
    /// while the launcher (or the game started from it) is still open.
    /// </summary>
    public static class ProcessFamily
    {
        private const uint Th32csSnapProcess = 0x00000002;
        private const int PollMs = 500;
        private const int DeadParentGraceMs = 2500;
        private const int EmptyGraceMs = 2500;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        private sealed class ProcEntry
        {
            public int Pid;
            public int ParentPid;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        /// <summary>
        /// Blocks until the process family rooted at <paramref name="rootPid"/> is gone or the token is cancelled.
        /// </summary>
        public static void WaitForFamilyExit(int rootPid, DateTime launchedUtc, CancellationToken token)
        {
            if (rootPid <= 0) return;

            // Process ids currently part of the family -> approximate creation time (UTC).
            Dictionary<int, DateTime> alive = new Dictionary<int, DateTime>();
            // Family members that just disappeared. Kept for a short grace period so a child created
            // right before its parent exited is still linked to the family (and not missed).
            Dictionary<int, DateTime> deadSince = new Dictionary<int, DateTime>();
            HashSet<int> family = new HashSet<int>();

            alive[rootPid] = SafeStartTimeUtc(rootPid) ?? launchedUtc;
            family.Add(rootPid);
            DateTime? emptySince = null;

            while (true)
            {
                if (token.IsCancellationRequested) return;

                List<ProcEntry> snapshot = Snapshot();
                HashSet<int> present = new HashSet<int>();
                foreach (ProcEntry entry in snapshot) present.Add(entry.Pid);

                // 1. Drop family members that exited (or whose pid was reused by another process).
                List<int> gone = new List<int>();
                foreach (KeyValuePair<int, DateTime> pair in alive)
                {
                    if (!present.Contains(pair.Key))
                    {
                        gone.Add(pair.Key);
                        continue;
                    }
                    DateTime? started = SafeStartTimeUtc(pair.Key);
                    if (started.HasValue && Math.Abs((started.Value - pair.Value).TotalSeconds) > 2.0) gone.Add(pair.Key);
                }
                foreach (int pid in gone)
                {
                    alive.Remove(pid);
                    deadSince[pid] = DateTime.UtcNow;
                }

                // 2. Forget long-dead parents.
                DateTime now = DateTime.UtcNow;
                List<int> expired = new List<int>();
                foreach (KeyValuePair<int, DateTime> pair in deadSince)
                {
                    if ((now - pair.Value).TotalMilliseconds > DeadParentGraceMs) expired.Add(pair.Key);
                }
                foreach (int pid in expired) deadSince.Remove(pid);

                // 3. Attach new children of any alive or recently-dead family member (repeat for grandchildren).
                bool added = true;
                while (added)
                {
                    added = false;
                    foreach (ProcEntry entry in snapshot)
                    {
                        if (family.Contains(entry.Pid)) continue;
                        bool parentInFamily = alive.ContainsKey(entry.ParentPid) || deadSince.ContainsKey(entry.ParentPid);
                        if (!parentInFamily) continue;

                        // Ignore a pre-existing unrelated process that merely shares a recycled parent pid.
                        DateTime? started = SafeStartTimeUtc(entry.Pid);
                        if (started.HasValue && started.Value < launchedUtc.AddSeconds(-5)) continue;

                        family.Add(entry.Pid);
                        if (present.Contains(entry.Pid))
                        {
                            alive[entry.Pid] = started ?? now;
                            deadSince.Remove(entry.Pid);
                        }
                        added = true;
                    }
                }

                // 4. Finish once nothing in the family is alive and no late child can appear any more.
                if (alive.Count == 0)
                {
                    if (deadSince.Count == 0) return;
                    if (!emptySince.HasValue) emptySince = now;
                    if ((now - emptySince.Value).TotalMilliseconds > EmptyGraceMs) return;
                }
                else
                {
                    emptySince = null;
                }

                if (token.WaitHandle.WaitOne(PollMs)) return;
            }
        }

        private static DateTime? SafeStartTimeUtc(int pid)
        {
            try
            {
                using (Process process = Process.GetProcessById(pid))
                {
                    return process.StartTime.ToUniversalTime();
                }
            }
            catch
            {
                return null;
            }
        }

        private static List<ProcEntry> Snapshot()
        {
            List<ProcEntry> list = new List<ProcEntry>();
            IntPtr snapshot = CreateToolhelp32Snapshot(Th32csSnapProcess, 0);
            if (snapshot == IntPtr.Zero || snapshot == new IntPtr(-1)) return list;
            try
            {
                PROCESSENTRY32 entry = new PROCESSENTRY32();
                entry.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
                if (Process32FirstW(snapshot, ref entry))
                {
                    do
                    {
                        list.Add(new ProcEntry { Pid = (int)entry.th32ProcessID, ParentPid = (int)entry.th32ParentProcessID });
                    }
                    while (Process32NextW(snapshot, ref entry));
                }
            }
            finally
            {
                CloseHandle(snapshot);
            }
            return list;
        }
    }
}
