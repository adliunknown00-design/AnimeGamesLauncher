using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Moves a game folder to another drive safely:
    /// validate -> copy with Robocopy -> verify -> delete source -> optional junction.
    /// The source folder is never modified before the copy has been verified.
    /// </summary>
    public sealed class GameMoveService
    {
        public const long DefaultMarginBytes = 256L * 1024 * 1024;

        public MoveValidationResult Validate(GameMoveOptions options, FolderStats knownStats = null)
        {
            MoveValidationResult result = new MoveValidationResult();
            if (options == null)
            {
                result.Message = "Pilihan pemindahan tidak sah.";
                return result;
            }
            if (string.IsNullOrWhiteSpace(options.SourcePath))
            {
                result.Message = "Pilih folder game dahulu.";
                return result;
            }
            if (string.IsNullOrWhiteSpace(options.DestinationPath))
            {
                result.Message = "Pilih drive tujuan dahulu.";
                return result;
            }

            string source;
            try { source = PathUtil.NormalizeDirectory(options.SourcePath); }
            catch (Exception ex)
            {
                result.Message = "Laluan folder game tidak sah: " + ex.Message;
                return result;
            }

            if (!Directory.Exists(source))
            {
                result.Message = "Folder game tidak dijumpai: " + source;
                return result;
            }
            if (FolderScanner.IsReparsePoint(source))
            {
                result.Message = "Folder yang dipilih ialah pautan (junction / symbolic link). Pilih folder game yang sebenar.";
                return result;
            }
            if (PathUtil.IsDriveRoot(source))
            {
                result.Message = "Anda tidak boleh memindahkan keseluruhan drive. Pilih folder game sahaja.";
                return result;
            }

            string destination;
            try { destination = PathUtil.NormalizeDirectory(options.DestinationPath); }
            catch (Exception ex)
            {
                result.Message = "Laluan tujuan tidak sah: " + ex.Message;
                return result;
            }

            if (PathUtil.IsDriveRoot(destination))
            {
                result.Message = "Lokasi tujuan mestilah folder khusus (contoh: D:\\Wuthering Waves), bukan keseluruhan drive.";
                return result;
            }

            string sourceRoot = Path.GetPathRoot(source);
            string destRoot = Path.GetPathRoot(destination);
            result.NormalizedSourcePath = source;
            result.NormalizedDestinationPath = destination;
            result.DestinationRoot = destRoot;

            if (PathUtil.IsSameOrInside(destination, source))
            {
                result.Message = "Lokasi tujuan tidak boleh berada di dalam folder game.";
                return result;
            }
            if (PathUtil.IsSameOrInside(source, destination))
            {
                result.Message = "Folder game tidak boleh mengandungi lokasi tujuan.";
                return result;
            }
            if (string.Equals(sourceRoot, destRoot, StringComparison.OrdinalIgnoreCase))
            {
                result.Message = "Folder ini sudah berada di drive " + sourceRoot.TrimEnd('\\') + ". Pilih drive lain.";
                return result;
            }
            if (Directory.Exists(destination))
            {
                result.Message = "Lokasi tujuan sudah wujud: " + destination + ". Pilih nama folder lain.";
                return result;
            }
            if (File.Exists(destination))
            {
                result.Message = "Sudah ada fail dengan nama yang sama di lokasi tujuan: " + destination;
                return result;
            }

            DriveInfo destDrive;
            try
            {
                destDrive = new DriveInfo(destRoot);
                if (!destDrive.IsReady)
                {
                    result.Message = "Drive " + destRoot.TrimEnd('\\') + " tidak sedia.";
                    return result;
                }
            }
            catch (Exception ex)
            {
                result.Message = "Drive tujuan tidak dapat diakses: " + ex.Message;
                return result;
            }

            if (options.CreateJunction && destDrive.DriveType == DriveType.Network)
            {
                result.Message = "Junction tidak disokong untuk drive rangkaian. Matikan pilihan junction atau pilih drive setempat.";
                return result;
            }

            FolderStats stats = knownStats ?? FolderScanner.Scan(source);
            result.SourceStats = stats;

            IList<string> running = new List<string>();
            AddRunningProcesses(source, running);
            if (options.AdditionalWatchPaths != null)
            {
                foreach (string extra in options.AdditionalWatchPaths)
                {
                    if (string.IsNullOrWhiteSpace(extra)) continue;
                    string extraPath;
                    try { extraPath = PathUtil.NormalizeDirectory(extra); }
                    catch { continue; }
                    if (string.Equals(extraPath, source, StringComparison.OrdinalIgnoreCase)) continue;
                    AddRunningProcesses(extraPath, running);
                }
            }
            result.RunningProcesses = running;
            if (running.Count > 0)
            {
                result.Message = "Tutup aplikasi yang masih menggunakan folder ini dahulu: " + string.Join(", ", running.Take(4)) +
                                 (running.Count > 4 ? " dan " + (running.Count - 4) + " lagi" : string.Empty) + ".";
                return result;
            }

            long margin = Math.Max(0, options.MarginBytes);
            long free;
            try { free = destDrive.AvailableFreeSpace; }
            catch (Exception ex)
            {
                result.Message = "Ruang kosong drive tujuan tidak dapat dibaca: " + ex.Message;
                return result;
            }

            result.DestinationFreeBytes = free;
            long required = stats.TotalBytes + margin;
            if (free < required)
            {
                result.Message = "Ruang tidak cukup di " + destRoot.TrimEnd('\\') + ". Perlu " + PathUtil.FormatBytes(required) +
                                 " (termasuk ruang simpanan " + PathUtil.FormatBytes(margin) + "), ruang kosong hanya " +
                                 PathUtil.FormatBytes(free) + ".";
                return result;
            }

            result.FreeBytesAfterMove = free - stats.TotalBytes;
            result.IsValid = true;
            result.Message = string.Empty;
            return result;
        }

        private static void AddRunningProcesses(string folder, IList<string> running)
        {
            foreach (string name in FindRunningProcesses(folder))
            {
                if (!running.Contains(name)) running.Add(name);
            }
        }

        /// <summary>
        /// Lists processes whose executable is inside the given folder.
        /// Processes that cannot be inspected (access denied) are ignored.
        /// </summary>
        public static IList<string> FindRunningProcesses(string folder)
        {
            List<string> found = new List<string>();
            string root;
            try { root = PathUtil.NormalizeDirectory(folder); }
            catch { return found; }

            Process[] processes;
            try { processes = Process.GetProcesses(); }
            catch { return found; }

            foreach (Process process in processes)
            {
                try
                {
                    string executable = process.MainModule.FileName;
                    if (!string.IsNullOrEmpty(executable) && PathUtil.IsSameOrInside(executable, root))
                    {
                        string label = process.ProcessName + ".exe";
                        string display = label + " (PID " + process.Id + ")";
                        if (!found.Any(x => x.StartsWith(label + " ", StringComparison.OrdinalIgnoreCase)))
                        {
                            found.Add(display);
                        }
                    }
                }
                catch
                {
                    // The process exited or belongs to another user / is protected.
                }
                finally
                {
                    process.Dispose();
                }
            }
            return found;
        }

        public Task<MoveResult> MoveAsync(GameMoveOptions options, IProgress<MoveProgress> progress, CancellationToken cancellationToken)
        {
            return Task.Run(() => MoveCore(options, progress, cancellationToken), cancellationToken);
        }

        private MoveResult MoveCore(GameMoveOptions options, IProgress<MoveProgress> progress, CancellationToken cancellationToken)
        {
            Stopwatch totalWatch = Stopwatch.StartNew();
            Report(progress, MovePhase.Preparing, 0, 0, 1, 0, 1, 0, null, "Menyemak folder dan ruang kosong...");

            MoveValidationResult validation = Validate(options);
            if (!validation.IsValid)
            {
                throw new GameMoveException(validation.Message);
            }

            string source = validation.NormalizedSourcePath;
            string destination = validation.NormalizedDestinationPath;
            FolderStats sourceStats = validation.SourceStats;
            string logFile = Path.Combine(Path.GetTempPath(), "AGL_" + Guid.NewGuid().ToString("N") + ".log");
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

                int exitCode = RunRobocopy(source, destination, logFile, sourceStats, progress, cancellationToken, totalWatch);

                if (exitCode >= 8)
                {
                    throw new GameMoveException("Robocopy gagal menyalin fail (kod " + exitCode + ")." + ReadRobocopyTail(logFile));
                }

                cancellationToken.ThrowIfCancellationRequested();

                // Verify the copy before touching the original.
                Report(progress, MovePhase.Verifying, 99, sourceStats.TotalBytes, sourceStats.FileCount, sourceStats.TotalBytes,
                       sourceStats.FileCount, 0, null, "Mengesahkan salinan...");

                FolderStats destStats = FolderScanner.Scan(destination);
                if (destStats.TotalBytes != sourceStats.TotalBytes || destStats.FileCount != sourceStats.FileCount ||
                    destStats.DirectoryCount != sourceStats.DirectoryCount)
                {
                    throw new GameMoveException("Pengesahan gagal: salinan tidak sama dengan folder asal (" +
                        PathUtil.FormatBytes(destStats.TotalBytes) + " / " + PathUtil.FormatCount(destStats.FileCount) + " fail di tujuan, sepatutnya " +
                        PathUtil.FormatBytes(sourceStats.TotalBytes) + " / " + PathUtil.FormatCount(sourceStats.FileCount) + " fail). Folder asal tidak diubah.");
                }

                cancellationToken.ThrowIfCancellationRequested();

                string warning = null;
                bool junctionCreated = false;

                if (options.CreateJunction)
                {
                    Report(progress, MovePhase.Finalizing, 99.5, sourceStats.TotalBytes, sourceStats.FileCount, sourceStats.TotalBytes,
                           sourceStats.FileCount, 0, null, "Membuat junction di lokasi asal...");

                    sourceTouched = true;
                    string parentDir = Path.GetDirectoryName(source);
                    string backup = Path.Combine(parentDir, Path.GetFileName(source) + ".gm-old-" + Guid.NewGuid().ToString("N").Substring(0, 6));

                    try
                    {
                        Directory.Move(source, backup);
                    }
                    catch (Exception ex)
                    {
                        sourceTouched = false;
                        throw new GameMoveException("Tidak dapat menamakan semula folder asal (mungkin ada fail sedang digunakan): " + ex.Message);
                    }

                    try
                    {
                        CreateJunction(source, destination);
                        junctionCreated = true;
                    }
                    catch (Exception ex)
                    {
                        bool restored = false;
                        try
                        {
                            if (!Directory.Exists(source) && Directory.Exists(backup))
                            {
                                Directory.Move(backup, source);
                                restored = true;
                            }
                        }
                        catch { }

                        if (restored)
                        {
                            sourceTouched = false;
                            throw new GameMoveException("Gagal membuat junction: " + ex.Message + " Folder asal dikembalikan dan salinan di tujuan dibuang.");
                        }
                        throw new GameMoveException("Gagal membuat junction: " + ex.Message + " Folder asal masih di " + backup +
                                                    " dan salinan lengkap ada di " + destination + ".");
                    }

                    try
                    {
                        FolderScanner.DeleteDirectorySafe(backup);
                    }
                    catch (Exception ex)
                    {
                        warning = "Pemindahan berjaya, tetapi folder lama di " + backup + " tidak dapat dipadam sepenuhnya: " + ex.Message;
                    }
                }
                else
                {
                    Report(progress, MovePhase.Finalizing, 99.5, sourceStats.TotalBytes, sourceStats.FileCount, sourceStats.TotalBytes,
                           sourceStats.FileCount, 0, null, "Memadam folder asal...");
                    sourceTouched = true;
                    try
                    {
                        FolderScanner.DeleteDirectorySafe(source);
                    }
                    catch (Exception ex)
                    {
                        throw new GameMoveException("Semua fail telah disalin dan disahkan di " + destination +
                                                    ", tetapi folder asal tidak dapat dipadam sepenuhnya: " + ex.Message +
                                                    " Salinan di tujuan dikekalkan; padam baki folder asal secara manual.");
                    }
                }

                // Keep any older junctions (paths a game launcher still points to) in sync with the new location.
                if (options.RepointLinkPaths != null)
                {
                    foreach (string linkPath in options.RepointLinkPaths)
                    {
                        HandleRepointLink(linkPath, source, destination, options.CreateJunction, ref warning);
                    }
                }

                totalWatch.Stop();
                Report(progress, MovePhase.Done, 100, sourceStats.TotalBytes, sourceStats.FileCount, sourceStats.TotalBytes,
                       sourceStats.FileCount, 0, TimeSpan.Zero, "Selesai");

                MoveResult result = new MoveResult();
                result.Success = true;
                result.SourcePath = source;
                result.DestinationPath = destination;
                result.TotalBytes = sourceStats.TotalBytes;
                result.TotalFiles = sourceStats.FileCount;
                result.Elapsed = totalWatch.Elapsed;
                result.JunctionCreated = junctionCreated;
                result.Warning = warning;
                result.Message = junctionCreated
                    ? "Folder berjaya dipindahkan dan junction dibuat di lokasi asal."
                    : "Folder berjaya dipindahkan.";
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
                Report(progress, MovePhase.Cancelled, 0, 0, sourceStats.FileCount, sourceStats.TotalBytes, sourceStats.FileCount, 0, null, "Dibatalkan");

                MoveResult cancelled = new MoveResult();
                cancelled.Cancelled = true;
                cancelled.SourcePath = source;
                cancelled.DestinationPath = destination;
                cancelled.TotalBytes = sourceStats.TotalBytes;
                cancelled.TotalFiles = sourceStats.FileCount;
                cancelled.Elapsed = totalWatch.Elapsed;
                cancelled.Message = "Pemindahan dibatalkan. Folder asal tidak diubah.";
                if (destinationCreated && Directory.Exists(destination))
                {
                    cancelled.Message += " Salinan separa di lokasi tujuan tidak dapat dipadam sepenuhnya: " + destination +
                                         (cleanupError != null ? " (" + cleanupError + ")" : string.Empty);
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
            finally
            {
                try { if (File.Exists(logFile)) File.Delete(logFile); }
                catch { }
            }
        }

        private static int RunRobocopy(string source, string destination, string logFile, FolderStats stats,
            IProgress<MoveProgress> progress, CancellationToken cancellationToken, Stopwatch totalWatch)
        {
            string arguments = string.Format(CultureInfo.InvariantCulture,
                "{0} {1} /E /COPY:DAT /DCOPY:DAT /XJ /R:2 /W:2 /MT:16 /NP /NDL /NJH /NJS /BYTES /FP /NC /NS /UNILOG:{2}",
                PathUtil.QuoteArgument(source), PathUtil.QuoteArgument(destination), PathUtil.QuoteArgument(logFile));

            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = Path.Combine(Environment.SystemDirectory, "robocopy.exe");
            startInfo.Arguments = arguments;
            startInfo.UseShellExecute = false;
            startInfo.CreateNoWindow = true;
            startInfo.WindowStyle = ProcessWindowStyle.Hidden;

            using (Process process = new Process())
            {
                process.StartInfo = startInfo;
                try { process.Start(); }
                catch (Exception ex)
                {
                    throw new GameMoveException("Robocopy tidak dapat dijalankan: " + ex.Message, ex);
                }

                Stopwatch copyWatch = Stopwatch.StartNew();
                TimeSpan lastSampleTime = TimeSpan.Zero;
                long lastSampleBytes = 0;
                double speed = 0;
                int lastFiles = 0;

                try
                {
                    while (!process.WaitForExit(350))
                    {
                        if (cancellationToken.IsCancellationRequested)
                        {
                            try { if (!process.HasExited) process.Kill(); } catch { }
                            try { process.WaitForExit(5000); } catch { }
                            throw new OperationCanceledException(cancellationToken);
                        }

                        TimeSpan now = copyWatch.Elapsed;
                        FolderStats current;
                        try { current = FolderScanner.Scan(destination); }
                        catch { current = new FolderStats(); lastFiles = Math.Max(lastFiles, current.FileCount); }

                        double elapsed = Math.Max(0.001, (now - lastSampleTime).TotalSeconds);
                        long delta = Math.Max(0, current.TotalBytes - lastSampleBytes);
                        double instant = delta / elapsed;
                        speed = speed <= 0 ? instant : speed * 0.65 + instant * 0.35;
                        lastSampleTime = now;
                        lastSampleBytes = Math.Max(lastSampleBytes, current.TotalBytes);
                        lastFiles = Math.Max(lastFiles, current.FileCount);

                        double percent;
                        long copiedForProgress;
                        if (stats.TotalBytes <= 0)
                        {
                            percent = 50;
                            copiedForProgress = 0;
                        }
                        else
                        {
                            copiedForProgress = Math.Min(stats.TotalBytes, current.TotalBytes);
                            percent = Math.Min(98.5, copiedForProgress * 100.0 / stats.TotalBytes);
                        }

                        TimeSpan? eta = null;
                        if (speed > 1024 && stats.TotalBytes > 0)
                        {
                            double remaining = Math.Max(0, stats.TotalBytes - copiedForProgress);
                            eta = TimeSpan.FromSeconds(remaining / speed);
                        }

                        string message = "Menyalin fail... " + PathUtil.FormatCount(Math.Min(lastFiles, stats.FileCount)) + " / " +
                                         PathUtil.FormatCount(stats.FileCount) + " fail";
                        Report(progress, MovePhase.Copying, percent, copiedForProgress, Math.Min(lastFiles, stats.FileCount), stats.TotalBytes,
                               stats.FileCount, speed, eta, message);

                        if (cancellationToken.IsCancellationRequested)
                        {
                            try { if (!process.HasExited) process.Kill(); } catch { }
                            try { process.WaitForExit(5000); } catch { }
                            throw new OperationCanceledException(cancellationToken);
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception)
                {
                    try { if (!process.HasExited) process.Kill(); } catch { }
                    throw;
                }

                int exitCode = process.ExitCode;
                Report(progress, MovePhase.Copying, 98.5,
                       stats.TotalBytes, stats.FileCount, stats.TotalBytes, stats.FileCount,
                       stats.TotalBytes > 0 && copyWatch.Elapsed.TotalSeconds > 0 ? stats.TotalBytes / copyWatch.Elapsed.TotalSeconds : 0,
                       null, "Menyalin fail... selesai");
                return exitCode;
            }
        }

        /// <summary>
        /// Robocopy may release file handles a moment after exiting, so retry cleanup a few times.
        /// Returns null on success, or the last error message.
        /// </summary>
        private static string TryDeleteDirectoryWithRetries(string path)
        {
            string error = null;
            for (int attempt = 0; attempt < 15; attempt++)
            {
                try
                {
                    if (!Directory.Exists(path)) return null;
                    FolderScanner.DeleteDirectorySafe(path);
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

        private static void AppendWarning(ref string warning, string message)
        {
            if (string.IsNullOrEmpty(warning)) warning = message;
            else warning = warning + " " + message;
        }

        /// <summary>
        /// After the real folder has moved, make sure an older junction path still points at the new
        /// destination. When junctions are turned off, the stale junction is removed instead.
        /// </summary>
        private static void HandleRepointLink(string linkPath, string source, string destination, bool createJunction, ref string warning)
        {
            if (string.IsNullOrWhiteSpace(linkPath)) return;

            string link;
            try { link = PathUtil.NormalizeDirectory(linkPath); }
            catch { return; }
            if (string.Equals(link, source, StringComparison.OrdinalIgnoreCase)) return;

            bool directoryExists = Directory.Exists(link);
            bool fileExists = File.Exists(link);
            if (!directoryExists && !fileExists) return;

            FileAttributes attrs;
            try { attrs = File.GetAttributes(link); }
            catch (Exception ex)
            {
                AppendWarning(ref warning, "Pautan lama di " + link + " tidak dapat diperiksa: " + ex.Message);
                return;
            }

            bool isDirectoryLink = (attrs & FileAttributes.ReparsePoint) != 0 && (attrs & FileAttributes.Directory) != 0;
            if (!isDirectoryLink)
            {
                // A real file or folder exists there; never touch it.
                return;
            }

            if (!createJunction)
            {
                try { Directory.Delete(link, false); }
                catch (Exception ex) { AppendWarning(ref warning, "Pautan lama di " + link + " tidak dapat dibuang: " + ex.Message); }
                return;
            }

            try
            {
                Directory.Delete(link, false);
                CreateJunction(link, destination);
            }
            catch (Exception ex)
            {
                AppendWarning(ref warning, "Pautan lama di " + link + " tidak dapat dikemas kini ke lokasi baharu: " + ex.Message);
            }
        }

        private static void CreateJunction(string linkPath, string targetPath)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = "cmd.exe";
            startInfo.Arguments = "/c mklink /J " + PathUtil.QuoteArgument(linkPath) + " " + PathUtil.QuoteArgument(targetPath);
            startInfo.UseShellExecute = false;
            startInfo.CreateNoWindow = true;
            startInfo.RedirectStandardOutput = true;
            startInfo.RedirectStandardError = true;

            using (Process process = Process.Start(startInfo))
            {
                string stdout = process.StandardOutput.ReadToEnd();
                string stderr = process.StandardError.ReadToEnd();
                process.WaitForExit();
                if (process.ExitCode != 0 || !Directory.Exists(linkPath) || !FolderScanner.IsReparsePoint(linkPath))
                {
                    string detail = (stdout + " " + stderr).Trim();
                    if (detail.Length > 200) detail = detail.Substring(0, 200);
                    throw new GameMoveException("mklink /J gagal (kod " + process.ExitCode + ")" +
                                                (string.IsNullOrEmpty(detail) ? "." : ": " + detail));
                }
            }
        }

        private static string ReadRobocopyTail(string logFile)
        {
            try
            {
                if (!File.Exists(logFile)) return string.Empty;
                List<string> lines = File.ReadAllLines(logFile, Encoding.Unicode)
                    .Select(l => l.Trim())
                    .Where(l => l.Length > 0)
                    .ToList();
                if (lines.Count == 0) return string.Empty;
                string tail = string.Join(" | ", lines.Skip(Math.Max(0, lines.Count - 4)));
                if (tail.Length > 400) tail = tail.Substring(0, 400) + "...";
                return " Butiran: " + tail;
            }
            catch
            {
                return string.Empty;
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
