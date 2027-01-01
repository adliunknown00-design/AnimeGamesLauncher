using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Moves a game folder to another drive safely on Linux:
    /// validate → copy (managed file copy) → verify → rename source → symbolic link → optional clean-up.
    /// The source folder is never modified before the copy has been verified completely.
    /// Symbolic links replace the old NTFS junctions; existing links pointing at the game are repointed.
    /// </summary>
    public sealed class LinuxMoveService
    {
        public const long DefaultMarginBytes = 256L * 1024 * 1024;

        private const int CopyBufferSize = 1024 * 1024;
        private const int SkipCheckEveryChunks = 8;
        private static readonly TimeSpan ProgressInterval = TimeSpan.FromMilliseconds(150);

        private readonly LinuxEnvironment _env;
        private readonly Func<IList<DriveEntry>> _drivesProvider;

        public LinuxMoveService(LinuxEnvironment env, Func<IList<DriveEntry>> drivesProvider)
        {
            _env = env;
            _drivesProvider = drivesProvider ?? (() => new List<DriveEntry>());
            IsLink = LinuxFolderScanner.IsSymlink;
            CreateLink = DefaultCreateLink;
            DeleteLink = DefaultDeleteLink;
        }

        /// <summary>Link primitives. Replaceable so tests can simulate symbolic links on Windows.</summary>
        public Func<string, bool> IsLink { get; set; }
        /// <summary>Creates a directory symbolic link; returns null on success or the error message.</summary>
        public Func<string, string, string> CreateLink { get; set; }
        public Action<string> DeleteLink { get; set; }

        public static string DefaultCreateLink(string linkPath, string targetPath)
        {
            try
            {
                Directory.CreateSymbolicLink(linkPath, targetPath);
                if (!LinuxFolderScanner.IsSymlink(linkPath)) return "symbolic link was not created";
                string actual = new DirectoryInfo(linkPath).LinkTarget;
                if (string.IsNullOrEmpty(actual)) return "symbolic link has no target";
                return null;
            }
            catch (Exception ex)
            {
                return ex.Message;
            }
        }

        public static void DefaultDeleteLink(string linkPath)
        {
            LinuxFolderScanner.DeleteLink(linkPath);
        }

        private IList<DriveEntry> GetDrives()
        {
            try { return _drivesProvider() ?? new List<DriveEntry>(); }
            catch { return new List<DriveEntry>(); }
        }

        // ==================================================================
        // Validation
        // ==================================================================

        public MoveValidationResult Validate(GameMoveOptions options, FolderStats knownStats = null)
        {
            MoveValidationResult result = new MoveValidationResult();
            if (options == null)
            {
                result.Message = Loc.Get("Engine_InvalidOptions");
                return result;
            }
            if (string.IsNullOrWhiteSpace(options.SourcePath))
            {
                result.Message = Loc.Get("Engine_ChooseGameFolder");
                return result;
            }
            if (string.IsNullOrWhiteSpace(options.DestinationPath))
            {
                result.Message = Loc.Get("Engine_ChooseTargetDrive");
                return result;
            }

            string source;
            try { source = LinuxPath.NormalizeDirectory(options.SourcePath); }
            catch (Exception ex)
            {
                result.Message = Loc.Format("Engine_InvalidSourcePath", ex.Message);
                return result;
            }
            if (!Directory.Exists(source))
            {
                result.Message = Loc.Format("Engine_SourceNotFound", source);
                return result;
            }
            if (IsLink(source))
            {
                result.Message = Loc.Get("Lx_Engine_SourceIsLink");
                return result;
            }

            IList<DriveEntry> drives = GetDrives();
            DriveEntry sourceDrive = LinuxDrives.GetDriveForPath(drives, source);
            if (LinuxPath.IsRoot(source) || IsDriveRoot(source, drives))
            {
                result.Message = Loc.Get("Engine_SourceIsDrive");
                return result;
            }

            string destination;
            try { destination = LinuxPath.NormalizeDirectory(options.DestinationPath); }
            catch (Exception ex)
            {
                result.Message = Loc.Format("Engine_InvalidDestPath", ex.Message);
                return result;
            }
            if (LinuxPath.IsRoot(destination) || IsDriveRoot(destination, drives))
            {
                result.Message = Loc.Get("Lx_Engine_DestIsRoot");
                return result;
            }

            result.NormalizedSourcePath = source;
            result.NormalizedDestinationPath = destination;

            DriveEntry destDrive = LinuxDrives.GetDriveForPath(drives, destination);
            if (destDrive == null)
            {
                string root = Path.GetPathRoot(destination) ?? "/";
                destDrive = new DriveEntry();
                destDrive.RootPath = root;
                destDrive.Name = root;
                destDrive.DriveType = DriveType.Fixed;
                destDrive.IsHomeDrive = false;
            }
            result.DestinationRoot = destDrive.RootPath;

            if (LinuxPath.IsSameOrInside(destination, source))
            {
                result.Message = Loc.Get("Engine_DestInsideSource");
                return result;
            }
            if (LinuxPath.IsSameOrInside(source, destination))
            {
                result.Message = Loc.Get("Engine_SourceContainsDest");
                return result;
            }

            string sourceRoot = sourceDrive != null ? sourceDrive.RootPath : (Path.GetPathRoot(source) ?? "/");
            if (LinuxPath.EqualsPath(sourceRoot, destDrive.RootPath))
            {
                result.Message = Loc.Format("Engine_SameDrive", sourceDrive != null ? sourceDrive.Name : sourceRoot);
                return result;
            }
            if (Directory.Exists(destination))
            {
                result.Message = Loc.Format("Engine_DestExists", destination);
                return result;
            }
            if (LinuxFolderScanner.EntryExists(destination))
            {
                result.Message = Loc.Format("Engine_FileExists", destination);
                return result;
            }
            if (destDrive.IsNetwork)
            {
                result.Message = Loc.Get("Lx_Engine_NetworkTarget");
                return result;
            }

            FolderStats stats = knownStats ?? LinuxFolderScanner.Scan(source);
            result.SourceStats = stats;

            IList<string> running = new List<string>();
            AddRunningProcesses(source, running);
            if (options.AdditionalWatchPaths != null)
            {
                foreach (string extra in options.AdditionalWatchPaths)
                {
                    if (string.IsNullOrWhiteSpace(extra)) continue;
                    string extraPath;
                    try { extraPath = LinuxPath.NormalizeDirectory(extra); }
                    catch { continue; }
                    if (LinuxPath.EqualsPath(extraPath, source)) continue;
                    AddRunningProcesses(extraPath, running);
                }
            }
            result.RunningProcesses = running;
            if (running.Count > 0)
            {
                string more = running.Count > 4 ? Loc.Format("Engine_AndMore", running.Count - 4) : string.Empty;
                result.Message = Loc.Format("Engine_RunningApps", string.Join(", ", running.Take(4)), more);
                return result;
            }

            long margin = Math.Max(0, options.MarginBytes);
            long free;
            if (destDrive.FreeBytes > 0)
            {
                free = destDrive.FreeBytes;
            }
            else
            {
                try { free = new DriveInfo(destDrive.RootPath).AvailableFreeSpace; }
                catch (Exception ex)
                {
                    result.Message = Loc.Format("Engine_FreeSpaceUnreadable", ex.Message);
                    return result;
                }
            }

            result.DestinationFreeBytes = free;
            long required = stats.TotalBytes + margin;
            if (free < required)
            {
                result.Message = Loc.Format("Engine_NotEnoughSpace", destDrive.Name, LinuxPath.FormatBytes(required),
                                            LinuxPath.FormatBytes(margin), LinuxPath.FormatBytes(free));
                return result;
            }

            result.FreeBytesAfterMove = free - stats.TotalBytes;
            result.IsValid = true;
            result.Message = string.Empty;
            return result;
        }

        private static bool IsDriveRoot(string path, IList<DriveEntry> drives)
        {
            if (drives == null) return false;
            foreach (DriveEntry drive in drives)
            {
                if (drive == null || string.IsNullOrEmpty(drive.RootPath)) continue;
                if (LinuxPath.EqualsPath(path, drive.RootPath)) return true;
            }
            return false;
        }

        private static void AddRunningProcesses(string folder, IList<string> running)
        {
            foreach (string name in LinuxProcesses.FindRunningProcesses(folder))
            {
                if (!running.Contains(name)) running.Add(name);
            }
        }

        // ==================================================================
        // Moving
        // ==================================================================

        public Task<MoveResult> MoveAsync(GameMoveOptions options, IProgress<MoveProgress> progress, CancellationToken cancellationToken)
        {
            // The token is observed inside MoveCore so a cancelled move still returns a normal
            // MoveResult (Cancelled = true) with the partial copy cleaned up.
            return Task.Run(() => MoveCore(options, progress, cancellationToken));
        }

        private MoveResult MoveCore(GameMoveOptions options, IProgress<MoveProgress> progress, CancellationToken cancellationToken)
        {
            Stopwatch totalWatch = Stopwatch.StartNew();
            Report(progress, MovePhase.Preparing, 0, 0, 1, 0, 1, 0, null, Loc.Get("Engine_CheckingMessage"));

            MoveValidationResult validation = Validate(options);
            if (!validation.IsValid)
            {
                throw new GameMoveException(validation.Message);
            }

            string source = validation.NormalizedSourcePath;
            string destination = validation.NormalizedDestinationPath;
            FolderStats sourceStats = validation.SourceStats;
            bool destinationCreated = false;
            bool sourceTouched = false;

            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                string parent = Path.GetDirectoryName(destination);
                if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent))
                {
                    Directory.CreateDirectory(parent);
                }
                Directory.CreateDirectory(destination);
                destinationCreated = true;

                CopyTree(source, destination, sourceStats, progress, cancellationToken, totalWatch);

                cancellationToken.ThrowIfCancellationRequested();

                // Verify the copy before touching the original.
                Report(progress, MovePhase.Verifying, 99, sourceStats.TotalBytes, sourceStats.FileCount, sourceStats.TotalBytes,
                       sourceStats.FileCount, 0, null, Loc.Get("Engine_VerifyingMessage"));

                FolderStats destStats = LinuxFolderScanner.Scan(destination);
                if (destStats.TotalBytes != sourceStats.TotalBytes || destStats.FileCount != sourceStats.FileCount ||
                    destStats.DirectoryCount != sourceStats.DirectoryCount)
                {
                    throw new GameMoveException(Loc.Format("Engine_VerifyFailed",
                        LinuxPath.FormatBytes(destStats.TotalBytes), LinuxPath.FormatCount(destStats.FileCount),
                        LinuxPath.FormatBytes(sourceStats.TotalBytes), LinuxPath.FormatCount(sourceStats.FileCount)));
                }

                cancellationToken.ThrowIfCancellationRequested();

                string warning = null;
                bool junctionCreated = false;

                if (options.CreateJunction)
                {
                    Report(progress, MovePhase.Finalizing, 99.5, sourceStats.TotalBytes, sourceStats.FileCount, sourceStats.TotalBytes,
                           sourceStats.FileCount, 0, null, Loc.Get("Lx_Engine_CreatingLinkMessage"));

                    sourceTouched = true;
                    string parentDir = Path.GetDirectoryName(source);
                    string backup = Path.Combine(parentDir, Path.GetFileName(source) + ".agl-old-" + Guid.NewGuid().ToString("N").Substring(0, 6));

                    try
                    {
                        Directory.Move(source, backup);
                    }
                    catch (Exception ex)
                    {
                        sourceTouched = false;
                        throw new GameMoveException(Loc.Format("Engine_RenameFailed", ex.Message));
                    }

                    string linkError = CreateLink(source, destination);
                    bool linkOk = linkError == null && IsLink(source);
                    if (!linkOk)
                    {
                        if (linkError == null) linkError = "symbolic link was not created";
                        if (IsLink(source))
                        {
                            try { DeleteLink(source); } catch { }
                        }
                        bool restored = false;
                        try
                        {
                            if (!LinuxFolderScanner.EntryExists(source) && Directory.Exists(backup))
                            {
                                Directory.Move(backup, source);
                                restored = true;
                            }
                        }
                        catch { }

                        if (restored)
                        {
                            sourceTouched = false;
                            throw new GameMoveException(Loc.Format("Lx_Engine_LinkFailedRestored", linkError));
                        }
                        throw new GameMoveException(Loc.Format("Lx_Engine_LinkFailedKept", linkError, backup, destination));
                    }
                    junctionCreated = true;

                    try
                    {
                        LinuxFolderScanner.DeleteDirectorySafe(backup);
                    }
                    catch (Exception ex)
                    {
                        warning = Loc.Format("Engine_OldFolderNotDeleted", backup, ex.Message);
                    }
                }
                else
                {
                    Report(progress, MovePhase.Finalizing, 99.5, sourceStats.TotalBytes, sourceStats.FileCount, sourceStats.TotalBytes,
                           sourceStats.FileCount, 0, null, Loc.Get("Engine_DeletingSourceMessage"));
                    sourceTouched = true;
                    try
                    {
                        LinuxFolderScanner.DeleteDirectorySafe(source);
                    }
                    catch (Exception ex)
                    {
                        throw new GameMoveException(Loc.Format("Engine_SourceNotDeleted", destination, ex.Message));
                    }
                }

                // Keep older links (paths that launchers and shortcuts still use) pointing at the new location.
                if (options.RepointLinkPaths != null)
                {
                    foreach (string linkPath in options.RepointLinkPaths)
                    {
                        HandleRepointLink(linkPath, source, destination, options.CreateJunction, ref warning);
                    }
                }

                totalWatch.Stop();
                Report(progress, MovePhase.Done, 100, sourceStats.TotalBytes, sourceStats.FileCount, sourceStats.TotalBytes,
                       sourceStats.FileCount, 0, TimeSpan.Zero, Loc.Get("Engine_DoneMessage"));

                MoveResult result = new MoveResult();
                result.Success = true;
                result.SourcePath = source;
                result.DestinationPath = destination;
                result.TotalBytes = sourceStats.TotalBytes;
                result.TotalFiles = sourceStats.FileCount;
                result.Elapsed = totalWatch.Elapsed;
                result.JunctionCreated = junctionCreated;
                result.Warning = warning;
                result.Message = Loc.Get(junctionCreated ? "Lx_Engine_SuccessLink" : "Engine_Success");
                return result;
            }
            catch (OperationCanceledException)
            {
                string cleanupError = null;
                if (destinationCreated && !sourceTouched)
                {
                    cleanupError = TryDeleteDirectoryWithRetries(destination);
                }
                totalWatch.Stop();
                Report(progress, MovePhase.Cancelled, 0, 0, sourceStats.FileCount, sourceStats.TotalBytes, sourceStats.FileCount, 0, null, Loc.Get("Engine_CancelledMessage"));

                MoveResult cancelled = new MoveResult();
                cancelled.Cancelled = true;
                cancelled.SourcePath = source;
                cancelled.DestinationPath = destination;
                cancelled.TotalBytes = sourceStats.TotalBytes;
                cancelled.TotalFiles = sourceStats.FileCount;
                cancelled.Elapsed = totalWatch.Elapsed;
                cancelled.Message = Loc.Get("Engine_Cancelled");
                if (destinationCreated && Directory.Exists(destination))
                {
                    cancelled.Message += Loc.Format("Engine_CancelledPartial", destination +
                                         (cleanupError != null ? " (" + cleanupError + ")" : string.Empty));
                }
                return cancelled;
            }
            catch
            {
                if (destinationCreated && !sourceTouched)
                {
                    TryDeleteDirectoryWithRetries(destination);
                    try
                    {
                        string parentDir = Path.GetDirectoryName(destination);
                        if (!string.IsNullOrEmpty(parentDir) && Directory.Exists(parentDir) && !Directory.EnumerateFileSystemEntries(parentDir).Any())
                        {
                            Directory.Delete(parentDir, false);
                        }
                    }
                    catch { }
                }
                throw;
            }
        }

        private void CopyTree(string source, string destination, FolderStats stats, IProgress<MoveProgress> progress,
            CancellationToken cancellationToken, Stopwatch totalWatch)
        {
            byte[] buffer = new byte[CopyBufferSize];
            Stack<KeyValuePair<string, string>> pending = new Stack<KeyValuePair<string, string>>();
            pending.Push(new KeyValuePair<string, string>(source, destination));

            List<KeyValuePair<string, string>> directoryMetadata = new List<KeyValuePair<string, string>>();
            long copiedBytes = 0;
            int filesCopied = 0;
            long lastSampleBytes = 0;
            double speed = 0;
            DateTime lastReport = DateTime.UtcNow;
            Stopwatch copyWatch = Stopwatch.StartNew();
            long totalBytes = stats.TotalBytes;
            int totalFiles = stats.FileCount;

            while (pending.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                KeyValuePair<string, string> pair = pending.Pop();
                string sourceDir = pair.Key;
                string destDir = pair.Value;
                Directory.CreateDirectory(destDir);
                directoryMetadata.Add(new KeyValuePair<string, string>(sourceDir, destDir));

                List<FileSystemInfo> entries;
                try { entries = new DirectoryInfo(sourceDir).EnumerateFileSystemInfos().ToList(); }
                catch (Exception ex) { throw new GameMoveException(Loc.Format("Lx_Engine_CopyFailed", sourceDir + ": " + ex.Message)); }

                foreach (FileSystemInfo entry in entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string destPath = Path.Combine(destDir, entry.Name);

                    string linkTarget = entry.LinkTarget;
                    if (linkTarget != null)
                    {
                        // Recreate symbolic links as links; their target is never copied or followed.
                        try
                        {
                            if (entry is DirectoryInfo) Directory.CreateSymbolicLink(destPath, linkTarget);
                            else File.CreateSymbolicLink(destPath, linkTarget);
                        }
                        catch (Exception ex)
                        {
                            throw new GameMoveException(Loc.Format("Lx_Engine_CopyFailed", entry.FullName + " -> " + destPath + ": " + ex.Message));
                        }
                        continue;
                    }

                    DirectoryInfo subDir = entry as DirectoryInfo;
                    if (subDir != null)
                    {
                        pending.Push(new KeyValuePair<string, string>(subDir.FullName, destPath));
                        continue;
                    }

                    FileInfo file = entry as FileInfo;
                    if (file == null) continue;

                    try
                    {
                        using (FileStream input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read, CopyBufferSize, FileOptions.SequentialScan))
                        using (FileStream output = new FileStream(destPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, CopyBufferSize, FileOptions.SequentialScan))
                        {
                            int chunks = 0;
                            int read;
                            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                output.Write(buffer, 0, read);
                                copiedBytes += read;
                                chunks++;
                                if ((chunks % SkipCheckEveryChunks) == 0)
                                {
                                    cancellationToken.ThrowIfCancellationRequested();
                                    DateTime now = DateTime.UtcNow;
                                    if (now - lastReport >= ProgressInterval)
                                    {
                                        ReportCopyProgress(progress, stats, copiedBytes, filesCopied, totalBytes, totalFiles, copyWatch, ref lastSampleBytes, ref speed, ref lastReport);
                                    }
                                }
                            }
                            output.Flush(true);
                        }
                        try { File.SetLastWriteTimeUtc(destPath, file.LastWriteTimeUtc); } catch { }
                        if (!OperatingSystem.IsWindows())
                        {
                            try { File.SetUnixFileMode(destPath, File.GetUnixFileMode(file.FullName)); } catch { }
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (GameMoveException) { throw; }
                    catch (Exception ex)
                    {
                        throw new GameMoveException(Loc.Format("Lx_Engine_CopyFailed", file.FullName + ": " + ex.Message));
                    }

                    filesCopied++;
                    DateTime after = DateTime.UtcNow;
                    if (after - lastReport >= ProgressInterval)
                    {
                        ReportCopyProgress(progress, stats, copiedBytes, filesCopied, totalBytes, totalFiles, copyWatch, ref lastSampleBytes, ref speed, ref lastReport);
                    }
                }
            }

            // Directory timestamps and permissions last (children were written into them first).
            for (int i = directoryMetadata.Count - 1; i >= 0; i--)
            {
                string srcDir = directoryMetadata[i].Key;
                string dstDir = directoryMetadata[i].Value;
                try { Directory.SetLastWriteTimeUtc(dstDir, Directory.GetLastWriteTimeUtc(srcDir)); } catch { }
                if (!OperatingSystem.IsWindows())
                {
                    try { File.SetUnixFileMode(dstDir, File.GetUnixFileMode(srcDir)); } catch { }
                }
            }

            ReportCopyProgress(progress, stats, copiedBytes, filesCopied, totalBytes, totalFiles, copyWatch, ref lastSampleBytes, ref speed, ref lastReport, true);
            Report(progress, MovePhase.Copying, 98.5, totalBytes, totalFiles, totalBytes, totalFiles,
                   copyWatch.Elapsed.TotalSeconds > 0 && totalBytes > 0 ? totalBytes / copyWatch.Elapsed.TotalSeconds : 0,
                   null, Loc.Get("Engine_CopyingDone"));
        }

        private static void ReportCopyProgress(IProgress<MoveProgress> progress, FolderStats stats, long copiedBytes, int filesCopied,
            long totalBytes, int totalFiles, Stopwatch copyWatch, ref long lastSampleBytes, ref double speed, ref DateTime lastReport, bool final = false)
        {
            DateTime now = DateTime.UtcNow;
            double elapsed = Math.Max(0.001, (now - lastReport).TotalSeconds);
            long delta = Math.Max(0, copiedBytes - lastSampleBytes);
            double instant = delta / elapsed;
            speed = speed <= 0 ? instant : speed * 0.65 + instant * 0.35;
            lastSampleBytes = copiedBytes;
            lastReport = now;

            double percent;
            if (totalBytes <= 0) percent = 98;
            else percent = Math.Min(98.5, copiedBytes * 100.0 / totalBytes);

            TimeSpan? eta = null;
            double smoothSpeed = copyWatch.Elapsed.TotalSeconds > 0.05 ? copiedBytes / copyWatch.Elapsed.TotalSeconds : speed;
            if (smoothSpeed > 1024 && totalBytes > 0 && !final)
            {
                double remaining = Math.Max(0, totalBytes - copiedBytes);
                eta = TimeSpan.FromSeconds(remaining / smoothSpeed);
            }
            string message = Loc.Format("Engine_Copying", LinuxPath.FormatCount(Math.Min(filesCopied, totalFiles)), LinuxPath.FormatCount(totalFiles));
            Report(progress, MovePhase.Copying, percent, Math.Min(copiedBytes, totalBytes), Math.Min(filesCopied, totalFiles),
                   totalBytes, totalFiles, final ? smoothSpeed : speed, eta, message);
        }

        private static string TryDeleteDirectoryWithRetries(string path)
        {
            string error = null;
            for (int attempt = 0; attempt < 15; attempt++)
            {
                try
                {
                    if (!LinuxFolderScanner.EntryExists(path)) return null;
                    LinuxFolderScanner.DeleteDirectorySafe(path);
                    return null;
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    Thread.Sleep(250);
                }
            }
            return error;
        }

        private void AppendWarning(ref string warning, string message)
        {
            if (string.IsNullOrEmpty(warning)) warning = message;
            else warning = warning + " " + message;
        }

        /// <summary>
        /// After the real folder has moved, make sure an older link still points at the new destination.
        /// When links are turned off, the stale link is removed instead. Real folders/files are never touched.
        /// </summary>
        private void HandleRepointLink(string linkPath, string source, string destination, bool createLink, ref string warning)
        {
            if (string.IsNullOrWhiteSpace(linkPath)) return;

            string link;
            try { link = LinuxPath.NormalizeDirectory(linkPath); }
            catch { return; }
            if (LinuxPath.EqualsPath(link, source)) return;

            bool exists = LinuxFolderScanner.EntryExists(link);
            if (!exists) return;

            bool isLink;
            try { isLink = IsLink(link); }
            catch (Exception ex)
            {
                AppendWarning(ref warning, Loc.Format("Engine_LinkCheckWarning", link, ex.Message));
                return;
            }
            if (!isLink)
            {
                // A real file or folder exists there; never touch it.
                return;
            }

            if (!createLink)
            {
                try { DeleteLink(link); }
                catch (Exception ex) { AppendWarning(ref warning, Loc.Format("Engine_LinkDeleteWarning", link, ex.Message)); }
                return;
            }

            try
            {
                DeleteLink(link);
                string error = CreateLink(link, destination);
                if (error != null) AppendWarning(ref warning, Loc.Format("Engine_LinkUpdateWarning", link, error));
            }
            catch (Exception ex)
            {
                AppendWarning(ref warning, Loc.Format("Engine_LinkUpdateWarning", link, ex.Message));
            }
        }

        private static void Report(IProgress<MoveProgress> progress, MovePhase phase, double percent, long copiedBytes, int filesCopied,
            long totalBytes, int totalFiles, double bytesPerSecond, TimeSpan? eta, string message)
        {
            if (progress == null) return;
            MoveProgress p = new MoveProgress();
            p.Phase = phase;
            p.Percent = Math.Max(0, Math.Min(100, percent));
            p.CopiedBytes = copiedBytes;
            p.FilesCopied = filesCopied;
            p.TotalBytes = totalBytes;
            p.TotalFiles = totalFiles;
            p.BytesPerSecond = bytesPerSecond;
            p.Eta = eta;
            p.Message = message;
            progress.Report(p);
        }
    }
}
