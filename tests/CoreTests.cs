using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AnimeGamesLauncher.Core;

namespace AnimeGamesLauncher.Tests
{
    internal sealed class SynchronousProgress : IProgress<MoveProgress>
    {
        public readonly List<MoveProgress> Events = new List<MoveProgress>();
        public Action<MoveProgress> OnReport;

        public void Report(MoveProgress value)
        {
            lock (Events) { Events.Add(value); }
            if (OnReport != null) OnReport(value);
        }
    }

    internal static class Program
    {
        private static int _passed;
        private static int _failed;
        private static string _testRootE;
        private static string _testRootD;
        private static readonly GameMoveService Service = new GameMoveService();

        private static int Main(string[] args)
        {
            string id = Guid.NewGuid().ToString("N").Substring(0, 8);
            _testRootE = Path.Combine("E:\\", "AGLTest_" + id);
            _testRootD = Path.Combine("D:\\", "AGLTest_" + id);

            try
            {
                Directory.CreateDirectory(_testRootE);
                Directory.CreateDirectory(_testRootD);

                Run("Formatting helpers", TestFormatting);
                Run("Drive listing", TestDrives);
                Run("Move with junction", () => TestMove(true));
                Run("Move without junction", () => TestMove(false));
                Run("Validation errors", TestValidation);
                Run("Cancel keeps source intact", TestCancel);
                Run("Junction source is rejected", TestJunctionSourceRejected);
                Run("Empty folder move", TestEmptyFolder);
                Run("Catalog definitions", TestCatalogDefinitions);
                Run("Catalog detection (synthetic drives)", TestCatalogDetection);
                Run("Move repoints older junction", TestRepointLink);
                ProbeLiveCatalog();
            }
            catch (Exception ex)
            {
                Console.WriteLine("UNEXPECTED TEST HARNESS ERROR: " + ex);
                _failed++;
            }
            finally
            {
                CleanupRoot(_testRootE);
                CleanupRoot(_testRootD);
            }

            Console.WriteLine();
            Console.WriteLine("RESULT: " + _passed + " passed, " + _failed + " failed");
            return _failed == 0 ? 0 : 1;
        }

        private static void CleanupRoot(string root)
        {
            try
            {
                if (Directory.Exists(root)) FolderScanner.DeleteDirectorySafe(root);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Cleanup warning for " + root + ": " + ex.Message);
            }
        }

        private static void Run(string name, Action test)
        {
            try
            {
                test();
                _passed++;
                Console.WriteLine("PASS  " + name);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("FAIL  " + name + " -> " + ex.Message);
                Console.WriteLine(ex.StackTrace);
            }
        }

        private static void Assert(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        private static void TestFormatting()
        {
            Assert(PathUtil.FormatBytes(0) == "0 B", "0 bytes");
            Assert(PathUtil.FormatBytes(1023) == "1,023 B" || PathUtil.FormatBytes(1023) == "1023 B", "1023 bytes: " + PathUtil.FormatBytes(1023));
            Assert(PathUtil.FormatBytes(1024) == "1.00 KB", "1 KB: " + PathUtil.FormatBytes(1024));
            Assert(PathUtil.FormatBytes(1536 * 1024) == "1.50 MB", "1.5 MB: " + PathUtil.FormatBytes(1536 * 1024));
            Assert(PathUtil.FormatBytes(5L * 1024 * 1024 * 1024) == "5.00 GB", "5 GB: " + PathUtil.FormatBytes(5L * 1024 * 1024 * 1024));
            Assert(PathUtil.FormatBytes(250L * 1024 * 1024 * 1024) == "250 GB", "250 GB: " + PathUtil.FormatBytes(250L * 1024 * 1024 * 1024));
            Assert(PathUtil.IsSameOrInside("D:\\Games\\A\\file.exe", "D:\\Games\\A"), "inside");
            Assert(!PathUtil.IsSameOrInside("D:\\Games\\AB\\x", "D:\\Games\\A"), "prefix trap");
            Assert(PathUtil.IsSameOrInside("D:\\Games\\A\\", "d:\\games\\a"), "case/trailing slash");
            Assert(PathUtil.IsDriveRoot("D:\\"), "root D");
            Assert(!PathUtil.IsDriveRoot("D:\\Games"), "not root");
            Assert(PathUtil.NormalizeDirectory(" D:\\Games\\A\\ ") == "D:\\Games\\A", "normalize trailing");
            Assert(PathUtil.NormalizeDirectory("D:\\") == "D:\\", "normalize root");
            Console.WriteLine("      format: " + PathUtil.FormatBytes(134L * 1024 * 1024 + 900 * 1024) + ", " + PathUtil.FormatDuration(TimeSpan.FromSeconds(95)));
        }

        private static void TestDrives()
        {
            List<DriveEntry> drives = DriveService.GetDrives();
            Assert(drives.Count >= 2, "expected at least 2 ready drives");
            DriveEntry d = drives.FirstOrDefault(x => x.Name == "D:");
            DriveEntry e = drives.FirstOrDefault(x => x.Name == "E:");
            Assert(d != null && e != null, "expected D: and E:");
            Assert(d.FreeBytes > 0 && d.FreeBytes <= d.TotalBytes, "free bytes sane");
            Assert(d.UsedPercent >= 0 && d.UsedPercent <= 100, "used percent sane");
            Assert(d.TypeLabel.Length > 0, "type label");
            DriveEntry rec = DriveService.GetRecommendedDrive(drives, "D:\\", 1024, 0);
            Assert(rec != null && rec.Name != "D:", "recommended drive must not be source drive");
            Assert(rec.Name == "E:", "expected E: as biggest non-D drive, got " + (rec == null ? "null" : rec.Name));
            Assert(DriveService.GetRecommendedDrive(drives, "D:\\", long.MaxValue / 4, 0) == null, "no drive fits absurd size");
            Console.WriteLine("      drives: " + string.Join(" | ", drives.Select(x => x.Name + " " + x.TypeLabel + " " + PathUtil.FormatBytes(x.FreeBytes) + " free")));
        }

        private static string CreateSampleTree(string root, long largeBytes)
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(Path.Combine(root, "Binaries", "Win64"));
            Directory.CreateDirectory(Path.Combine(root, "Content", "Data"));
            Directory.CreateDirectory(Path.Combine(root, "EmptyFolder"));

            File.WriteAllText(Path.Combine(root, "launcher.exe"), "MZ fake executable", Encoding.UTF8);
            File.WriteAllText(Path.Combine(root, "Binaries", "Win64", "game.dll"), new string('A', 4096), Encoding.UTF8);
            File.WriteAllText(Path.Combine(root, "Content", "Data", "fail unicode Ã¼ Ã± æ—¥æœ¬èªž.txt"), "kandungan ujian", Encoding.UTF8);

            string hidden = Path.Combine(root, "Content", "hidden.dat");
            File.WriteAllBytes(hidden, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
            File.SetAttributes(hidden, FileAttributes.Hidden);

            string readOnly = Path.Combine(root, "readonly.cfg");
            File.WriteAllText(readOnly, "baca sahaja");
            File.SetAttributes(readOnly, FileAttributes.ReadOnly);

            if (largeBytes > 0)
            {
                string big = Path.Combine(root, "Content", "Data", "big.pak");
                using (FileStream fs = new FileStream(big, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    byte[] block = new byte[1024 * 1024];
                    new Random(12345).NextBytes(block);
                    long written = 0;
                    while (written < largeBytes)
                    {
                        int size = (int)Math.Min(block.Length, largeBytes - written);
                        fs.Write(block, 0, size);
                        written += size;
                    }
                }
            }
            return root;
        }

        private static Dictionary<string, string> HashTree(string root)
        {
            Dictionary<string, string> map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (SHA256 sha = SHA256.Create())
            {
                foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    string relative = file.Substring(root.Length).TrimStart('\\');
                    using (FileStream fs = File.OpenRead(file))
                    {
                        byte[] hash = sha.ComputeHash(fs);
                        map[relative] = BitConverter.ToString(hash);
                    }
                }
            }
            return map;
        }

        private static void AssertHashTreesEqual(Dictionary<string, string> expected, Dictionary<string, string> actual)
        {
            Assert(expected.Count == actual.Count, "file count mismatch " + expected.Count + " vs " + actual.Count);
            foreach (KeyValuePair<string, string> pair in expected)
            {
                Assert(actual.ContainsKey(pair.Key), "missing file " + pair.Key);
                Assert(actual[pair.Key] == pair.Value, "hash mismatch " + pair.Key);
            }
        }

        private static void TestMove(bool junction)
        {
            string tag = junction ? "WithJunction" : "NoJunction";
            string src = CreateSampleTree(Path.Combine(_testRootE, "Game Source " + tag), 0);
            string dst = Path.Combine(_testRootD, "Moved " + tag);
            Dictionary<string, string> expected = HashTree(src);

            GameMoveOptions options = new GameMoveOptions();
            options.SourcePath = src;
            options.DestinationPath = dst;
            options.CreateJunction = junction;

            MoveValidationResult validation = Service.Validate(options);
            Assert(validation.IsValid, "validation should pass: " + validation.Message);
            Assert(validation.SourceStats.FileCount == 5, "expected 5 files, got " + validation.SourceStats.FileCount);
            Assert(validation.SourceStats.DirectoryCount == 6, "expected 6 dirs, got " + validation.SourceStats.DirectoryCount);

            SynchronousProgress progress = new SynchronousProgress();
            MoveResult result = Service.MoveAsync(options, progress, CancellationToken.None).GetAwaiter().GetResult();
            Assert(result.Success && !result.Cancelled, "move should succeed");
            Assert(result.JunctionCreated == junction, "junction flag mismatch");
            Assert(result.TotalFiles == 5, "result file count");
            Assert(result.Warning == null, "unexpected warning: " + result.Warning);
            Assert(Directory.Exists(dst), "destination missing");
            AssertHashTreesEqual(expected, HashTree(dst));
            Assert((File.GetAttributes(Path.Combine(dst, "Content", "hidden.dat")) & FileAttributes.Hidden) != 0, "hidden attribute preserved");
            Assert((File.GetAttributes(Path.Combine(dst, "readonly.cfg")) & FileAttributes.ReadOnly) != 0, "read-only attribute preserved");
            Assert(Directory.Exists(Path.Combine(dst, "EmptyFolder")), "empty folder copied");

            if (junction)
            {
                Assert(Directory.Exists(src), "junction path should exist");
                Assert(FolderScanner.IsReparsePoint(src), "source should now be a junction");
                Assert(File.ReadAllText(Path.Combine(src, "launcher.exe")) == "MZ fake executable", "junction should resolve to moved files");
                Assert(!Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(src)).Any(x => x.IndexOf(".gm-old-", StringComparison.OrdinalIgnoreCase) >= 0), "backup folder should be removed");
            }
            else
            {
                Assert(!Directory.Exists(src), "source should be removed");
            }

            Assert(progress.Events.Count > 0, "no progress reported");
            MoveProgress last = progress.Events[progress.Events.Count - 1];
            Assert(last.Phase == MovePhase.Done && Math.Abs(last.Percent - 100) < 0.001, "final progress should be Done 100%, got " + last.Phase + " " + last.Percent);
            Assert(progress.Events.Any(e => e.Phase == MovePhase.Verifying), "missing verifying phase");
            Assert(progress.Events.Any(e => e.Phase == MovePhase.Finalizing), "missing finalizing phase");
            Assert(progress.Events.Any(e => e.Phase == MovePhase.Copying), "missing copying phase");
            Console.WriteLine("      " + PathUtil.FormatBytes(result.TotalBytes) + " in " + result.Elapsed.TotalMilliseconds.ToString("0") + " ms, " + progress.Events.Count + " progress events");

            CleanupRoot(_testRootE);
            CleanupRoot(_testRootD);
        }

        private static void TestValidation()
        {
            string src = CreateSampleTree(Path.Combine(_testRootE, "ValidationSource"), 0);

            GameMoveOptions o = new GameMoveOptions { SourcePath = src, DestinationPath = Path.Combine("E:\\", "AGLTest_same_" + Guid.NewGuid().ToString("N")) };
            MoveValidationResult r = Service.Validate(o);
            Assert(!r.IsValid && r.Message.Contains("sudah berada di drive"), "same drive should fail: " + r.Message);

            string existing = Path.Combine(_testRootD, "AlreadyExists");
            Directory.CreateDirectory(existing);
            o = new GameMoveOptions { SourcePath = src, DestinationPath = existing };
            r = Service.Validate(o);
            Assert(!r.IsValid && r.Message.Contains("sudah wujud"), "existing destination should fail: " + r.Message);

            o = new GameMoveOptions { SourcePath = src, DestinationPath = Path.Combine(src, "Nested") };
            r = Service.Validate(o);
            Assert(!r.IsValid && r.Message.Contains("tidak boleh berada di dalam"), "destination inside source should fail: " + r.Message);

            o = new GameMoveOptions { SourcePath = src, DestinationPath = "D:\\" };
            r = Service.Validate(o);
            Assert(!r.IsValid && r.Message.Contains("bukan keseluruhan drive"), "drive root destination should fail: " + r.Message);

            o = new GameMoveOptions { SourcePath = "E:\\", DestinationPath = Path.Combine(_testRootD, "X") };
            r = Service.Validate(o);
            Assert(!r.IsValid && r.Message.Contains("keseluruhan drive"), "drive root source should fail: " + r.Message);

            o = new GameMoveOptions { SourcePath = Path.Combine(_testRootE, "MissingFolder"), DestinationPath = Path.Combine(_testRootD, "X") };
            r = Service.Validate(o);
            Assert(!r.IsValid && r.Message.Contains("tidak dijumpai"), "missing source should fail: " + r.Message);

            o = new GameMoveOptions { SourcePath = src, DestinationPath = Path.Combine(_testRootD, "TooBig") };
            r = Service.Validate(o, new FolderStats { TotalBytes = long.MaxValue / 2, FileCount = 1, DirectoryCount = 1 });
            Assert(!r.IsValid && r.Message.Contains("Ruang tidak cukup"), "insufficient space should fail: " + r.Message);

            o = new GameMoveOptions { SourcePath = src, DestinationPath = "" };
            r = Service.Validate(o);
            Assert(!r.IsValid && r.Message.Contains("drive tujuan"), "empty destination should fail: " + r.Message);

            o = new GameMoveOptions { SourcePath = "", DestinationPath = Path.Combine(_testRootD, "X") };
            r = Service.Validate(o);
            Assert(!r.IsValid && r.Message.Contains("folder game"), "empty source should fail: " + r.Message);

            o = new GameMoveOptions { SourcePath = src, DestinationPath = _testRootD + "\\Bad|Name" };
            r = Service.Validate(o);
            Assert(!r.IsValid, "invalid characters should fail");

            bool threw = false;
            try { Service.MoveAsync(new GameMoveOptions { SourcePath = src, DestinationPath = _testRootD + "\\Bad|Name" }, null, CancellationToken.None).GetAwaiter().GetResult(); }
            catch (GameMoveException) { threw = true; }
            Assert(threw, "invalid move should throw GameMoveException");

            CleanupRoot(_testRootE);
            CleanupRoot(_testRootD);
        }

        private static void TestCancel()
        {
            long size = 1024L * 1024 * 1024; // 1 GB
            string src = CreateSampleTree(Path.Combine(_testRootE, "CancelSource"), size);
            string dst = Path.Combine(_testRootD, "CancelDest");
            CancellationTokenSource cts = new CancellationTokenSource();
            SynchronousProgress progress = new SynchronousProgress();
            bool cancelRequested = false;
            progress.OnReport = p =>
            {
                if (!cancelRequested && p.Phase == MovePhase.Copying)
                {
                    cancelRequested = true;
                    cts.Cancel();
                }
            };

            GameMoveOptions options = new GameMoveOptions { SourcePath = src, DestinationPath = dst, CreateJunction = true };
            MoveResult result = Service.MoveAsync(options, progress, cts.Token).GetAwaiter().GetResult();
            Assert(result.Cancelled && !result.Success, "move should be cancelled");
            Assert(File.Exists(Path.Combine(src, "Content", "Data", "big.pak")), "source big file must remain");
            Assert(new FileInfo(Path.Combine(src, "Content", "Data", "big.pak")).Length == size, "source big file intact");
            string leftover = Directory.Exists(dst) ? string.Join(", ", Directory.EnumerateFileSystemEntries(dst, "*", SearchOption.AllDirectories)) : "(none)";
            Assert(!Directory.Exists(dst), "partial destination should be cleaned: " + leftover + " | " + result.Message);
            Assert(!FolderScanner.IsReparsePoint(src), "source must not be a junction");
            Console.WriteLine("      cancelled after " + progress.Events.Count + " progress events; source intact, destination cleaned");

            CleanupRoot(_testRootE);
            CleanupRoot(_testRootD);
        }

        private static void TestJunctionSourceRejected()
        {
            string real = CreateSampleTree(Path.Combine(_testRootE, "RealGame"), 0);
            string moved = Path.Combine("D:\\", "AGLTest_target_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(moved);
            string link = Path.Combine(_testRootE, "LinkedGame");
            Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + real + "\"")
            { UseShellExecute = false, CreateNoWindow = true }).WaitForExit();
            Assert(FolderScanner.IsReparsePoint(link), "setup junction failed");

            MoveValidationResult r = Service.Validate(new GameMoveOptions { SourcePath = link, DestinationPath = moved });
            Assert(!r.IsValid && r.Message.Contains("pautan"), "junction source should be rejected: " + r.Message);
            Assert(Directory.Exists(Path.Combine(link, "Binaries")), "junction target untouched");

            CleanupRoot(_testRootE);
            CleanupRoot(_testRootD);
        }

        private static void TestEmptyFolder()
        {
            string src = Path.Combine(_testRootE, "EmptyGame");
            string dst = Path.Combine(_testRootD, "EmptyGameMoved");
            Directory.CreateDirectory(src);
            SynchronousProgress progress = new SynchronousProgress();
            MoveResult result = Service.MoveAsync(new GameMoveOptions { SourcePath = src, DestinationPath = dst, CreateJunction = false }, progress, CancellationToken.None).GetAwaiter().GetResult();
            Assert(result.Success && Directory.Exists(dst) && !Directory.Exists(src), "empty folder should move");
            Assert(progress.Events.Last().Phase == MovePhase.Done, "empty move should finish with Done");
            CleanupRoot(_testRootE);
            CleanupRoot(_testRootD);
        }

        // ------------------------------------------------------------------
        // Game catalog
        // ------------------------------------------------------------------

        private static DriveEntry SyntheticDrive(string root)
        {
            DriveEntry drive = new DriveEntry();
            drive.Name = root.Substring(0, 2).ToUpperInvariant();
            drive.RootPath = root;
            drive.DriveType = DriveType.Fixed;
            drive.TypeLabel = "Pemacu tetap";
            return drive;
        }

        private static void Touch(string path)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "x");
        }

        private static void MakeJunction(string link, string target)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(link));
            ProcessStartInfo info = new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (Process p = Process.Start(info))
            {
                p.WaitForExit();
            }
        }

        private static void AssertPath(string actual, string expected, string label)
        {
            Assert(actual != null && string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase),
                label + ": expected " + expected + ", got " + (actual ?? "(null)"));
        }

        private static void TestCatalogDefinitions()
        {
            Assert(GameCatalog.Games.Count == 8, "expected 8 games, got " + GameCatalog.Games.Count);
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (GameDefinition d in GameCatalog.Games)
            {
                Assert(!string.IsNullOrEmpty(d.Id) && !string.IsNullOrEmpty(d.Title), "id/title required");
                Assert(ids.Add(d.Id), "duplicate id " + d.Id);
                Assert(d.CandidateFolders != null && d.CandidateFolders.Length > 0, d.Id + " folders");
                Assert(d.MarkerFiles != null && d.MarkerFiles.Length > 0, d.Id + " markers");
                Assert(!string.IsNullOrEmpty(d.PlayExe), d.Id + " play exe");
                Assert(!string.IsNullOrEmpty(d.Color1) && !string.IsNullOrEmpty(d.Color2), d.Id + " colours");
            }
            string[] expected = { "genshin", "starrail", "zzz", "petitplanet", "nte", "wutheringwaves", "silverpalace", "endfield" };
            foreach (string id in expected) Assert(GameCatalog.Find(id) != null, "missing game " + id);
        }

        private static void TestCatalogDetection()
        {
            string rootA = Path.Combine(_testRootE, "CatalogDriveA");
            string rootB = Path.Combine(_testRootD, "CatalogDriveB");
            foreach (string d in new[] { rootA, rootB })
            {
                if (Directory.Exists(d)) FolderScanner.DeleteDirectorySafe(d);
                Directory.CreateDirectory(d);
            }

            Touch(Path.Combine(rootA, "Games", "ZenlessZoneZero Game", "ZenlessZoneZero.exe"));
            Touch(Path.Combine(rootA, "Star Rail Games", "StarRail.exe"));
            Touch(Path.Combine(rootA, "Neverness To Everness", "NTEGlobalLauncher.exe"));
            Touch(Path.Combine(rootA, "Neverness To Everness", "Client", "WindowsNoEditor", "HT", "Binaries", "Win64", "HTGame.exe"));
            Touch(Path.Combine(rootA, "SilverPalaceGamesGlobal", "Silver Palace", "SilverPalaceClient.exe"));
            Touch(Path.Combine(rootA, "Games", "SilverPalaceLauncherGlobal", "Launcher.exe"));
            Touch(Path.Combine(rootB, "EndField Game", "Endfield.exe"));
            Touch(Path.Combine(rootB, "GRYPHLINK", "Launcher.exe"));
            Touch(Path.Combine(rootB, "KuroGames Launcher", "launcher.exe"));
            Touch(Path.Combine(rootB, "Program Files", "HoYoPlay", "launcher.exe"));
            // Launcher data only: must never count as an installed game.
            Touch(Path.Combine(rootB, "Games", "Wuthering Waves Game", "launcherDownload", "placeholder.bin"));

            List<DriveEntry> drives = new List<DriveEntry> { SyntheticDrive(rootA), SyntheticDrive(rootB) };

            DetectedGame starrail = GameCatalog.Detect(GameCatalog.Find("starrail"), drives, null);
            Assert(starrail.IsInstalled, "starrail detected");
            AssertPath(starrail.InstallPath, Path.Combine(rootA, "Star Rail Games"), "starrail path");
            Assert(starrail.ExePath != null && File.Exists(starrail.ExePath), "starrail exe");
            AssertPath(starrail.LauncherPath, Path.Combine(rootB, "Program Files", "HoYoPlay", "launcher.exe"), "starrail launcher");

            DetectedGame zzz = GameCatalog.Detect(GameCatalog.Find("zzz"), drives, null);
            Assert(zzz.IsInstalled, "zzz detected");
            AssertPath(zzz.InstallPath, Path.Combine(rootA, "Games", "ZenlessZoneZero Game"), "zzz path");

            DetectedGame pet = GameCatalog.Detect(GameCatalog.Find("petitplanet"), drives, null);
            Assert(!pet.IsInstalled, "petit planet should not be installed");
            AssertPath(pet.LauncherPath, Path.Combine(rootB, "Program Files", "HoYoPlay", "launcher.exe"), "petit planet launcher");

            DetectedGame genshin = GameCatalog.Detect(GameCatalog.Find("genshin"), drives, null);
            Assert(!genshin.IsInstalled, "genshin should not be installed");

            DetectedGame nte = GameCatalog.Detect(GameCatalog.Find("nte"), drives, null);
            Assert(nte.IsInstalled, "nte detected");
            AssertPath(nte.InstallPath, Path.Combine(rootA, "Neverness To Everness"), "nte path");
            AssertPath(nte.ExePath, Path.Combine(rootA, "Neverness To Everness", "Client", "WindowsNoEditor", "HT", "Binaries", "Win64", "HTGame.exe"), "nte play exe");
            AssertPath(nte.LauncherPath, Path.Combine(rootA, "Neverness To Everness", "NTEGlobalLauncher.exe"), "nte launcher");

            DetectedGame ww = GameCatalog.Detect(GameCatalog.Find("wutheringwaves"), drives, null);
            Assert(!ww.IsInstalled, "wuthering waves must not be detected from launcherDownload only");
            AssertPath(ww.LauncherPath, Path.Combine(rootB, "KuroGames Launcher", "launcher.exe"), "wuthering waves launcher");

            DetectedGame sp = GameCatalog.Detect(GameCatalog.Find("silverpalace"), drives, null);
            Assert(sp.IsInstalled, "silver palace detected");
            AssertPath(sp.InstallPath, Path.Combine(rootA, "SilverPalaceGamesGlobal"), "silver palace path");
            Assert(sp.ExePath != null && sp.ExePath.EndsWith("SilverPalaceClient.exe", StringComparison.OrdinalIgnoreCase), "silver palace exe: " + sp.ExePath);
            AssertPath(sp.LauncherPath, Path.Combine(rootA, "Games", "SilverPalaceLauncherGlobal", "Launcher.exe"), "silver palace launcher");

            DetectedGame ef = GameCatalog.Detect(GameCatalog.Find("endfield"), drives, null);
            Assert(ef.IsInstalled, "endfield detected");
            AssertPath(ef.InstallPath, Path.Combine(rootB, "EndField Game"), "endfield path");
            AssertPath(ef.LauncherPath, Path.Combine(rootB, "GRYPHLINK", "Launcher.exe"), "endfield launcher");

            // A manually chosen folder takes priority over the default locations.
            Touch(Path.Combine(rootB, "CustomPlace", "Endfield.exe"));
            DetectedGame efCustom = GameCatalog.Detect(GameCatalog.Find("endfield"), drives, Path.Combine(rootB, "CustomPlace"));
            Assert(efCustom.IsInstalled && efCustom.IsCustomPath, "custom path should win");
            AssertPath(efCustom.InstallPath, Path.Combine(rootB, "CustomPlace"), "custom path");

            string marker;
            Assert(!GameCatalog.IsValidGameFolder(GameCatalog.Find("endfield"), Path.Combine(rootB, "GRYPHLINK"), out marker), "launcher folder is not a game folder");
            Assert(GameCatalog.IsValidGameFolder(GameCatalog.Find("endfield"), Path.Combine(rootB, "EndField Game"), out marker), "game folder valid");
            Assert(GameCatalog.IsValidGameFolder(GameCatalog.Find("silverpalace"), Path.Combine(rootA, "SilverPalaceGamesGlobal"), out marker), "silver palace root valid");
            Assert(!GameCatalog.IsValidGameFolder(GameCatalog.Find("silverpalace"), Path.Combine(rootA, "Games", "SilverPalaceLauncherGlobal"), out marker), "silver palace launcher is not the game");

            CleanupRoot(_testRootE);
            CleanupRoot(_testRootD);
        }

        private static void TestRepointLink()
        {
            string rootA = Path.Combine(_testRootE, "RepointA");
            string rootB = Path.Combine(_testRootD, "RepointB");
            foreach (string d in new[] { rootA, rootB })
            {
                if (Directory.Exists(d)) FolderScanner.DeleteDirectorySafe(d);
                Directory.CreateDirectory(d);
            }
            string real = Path.Combine(rootA, "Star Rail Games");
            CreateSampleTree(real, 0);
            Touch(Path.Combine(real, "StarRail.exe"));
            string oldLink = Path.Combine(rootB, "Star Rail Games");
            MakeJunction(oldLink, real);
            Assert(FolderScanner.IsReparsePoint(oldLink), "setup junction failed");

            List<DriveEntry> drives = new List<DriveEntry> { SyntheticDrive(rootA), SyntheticDrive(rootB) };
            DetectedGame before = GameCatalog.Detect(GameCatalog.Find("starrail"), drives, null);
            Assert(before.IsInstalled, "detected before move");
            AssertPath(before.InstallPath, real, "real path before move");
            Assert(before.LinkPaths.Count == 1, "expected one link, got " + string.Join(",", before.LinkPaths));
            AssertPath(before.LinkPaths[0], oldLink, "link before move");

            string destination = Path.Combine(rootB, "MovedStarRail");
            GameMoveOptions options = new GameMoveOptions();
            options.SourcePath = before.InstallPath;
            options.DestinationPath = destination;
            options.CreateJunction = true;
            foreach (string link in before.LinkPaths)
            {
                options.RepointLinkPaths.Add(link);
                options.AdditionalWatchPaths.Add(link);
            }
            MoveResult result = Service.MoveAsync(options, new SynchronousProgress(), CancellationToken.None).GetAwaiter().GetResult();
            Assert(result.Success && result.JunctionCreated, "move ok: " + result.Message + " " + result.Warning);
            Assert(Directory.Exists(real) && FolderScanner.IsReparsePoint(real), "source recreated as junction");
            Assert(FolderScanner.IsReparsePoint(oldLink), "older link still a junction");
            AssertPath(PathUtil.ResolveFinalPath(real), destination, "new junction target");
            AssertPath(PathUtil.ResolveFinalPath(oldLink), destination, "old link target");
            Assert(File.Exists(Path.Combine(oldLink, "launcher.exe")), "old link resolves to moved files");
            Assert(!Directory.EnumerateFileSystemEntries(rootA).Any(x => x.IndexOf(".gm-old-", StringComparison.OrdinalIgnoreCase) >= 0), "no backup left");

            DetectedGame after = GameCatalog.Detect(GameCatalog.Find("starrail"), drives, null);
            Assert(after.IsInstalled, "detected after move");
            AssertPath(after.InstallPath, destination, "real path after move");
            Assert(after.LinkPaths.Count == 2, "both junctions reported, got " + string.Join(",", after.LinkPaths));

            CleanupRoot(_testRootE);
            CleanupRoot(_testRootD);
        }

        private static void ProbeLiveCatalog()
        {
            Console.WriteLine();
            Console.WriteLine("LIVE DETECTION ON THIS PC (informational)");
            List<DriveEntry> drives = DriveService.GetDrives();
            foreach (GameDefinition d in GameCatalog.Games)
            {
                DetectedGame g = GameCatalog.Detect(d, drives, null);
                string line = "  " + d.Title.PadRight(24);
                if (g.IsInstalled)
                {
                    line += "INSTALLED  " + g.InstallPath;
                    if (g.LinkPaths.Count > 0) line += "  [links: " + string.Join(", ", g.LinkPaths) + "]";
                    line += "  exe=" + (g.ExePath ?? "(none)");
                }
                else
                {
                    line += "not installed";
                }
                line += "  launcher=" + (g.LauncherPath ?? "(none)");
                Console.WriteLine(line);
            }
        }
    }
}
