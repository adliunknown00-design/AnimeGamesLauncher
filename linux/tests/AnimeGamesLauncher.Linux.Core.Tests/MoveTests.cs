using AnimeGamesLauncher.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AnimeGamesLauncher.Linux.Core.Tests
{
    internal static class MoveTests
    {
        private const long Gb = 1024L * 1024 * 1024;

        private sealed class Fixture : IDisposable
        {
            public TempDir Tmp = new TempDir("agl-move-");
            public string DriveA;
            public string DriveB;
            public string DriveN;
            public string Source;
            public List<DriveEntry> Drives = new List<DriveEntry>();
            public DriveEntry EntryA, EntryB, EntryN;

            public Fixture()
            {
                DriveA = Tmp.Sub("driveA");
                DriveB = Tmp.Sub("driveB");
                DriveN = Tmp.Sub("driveN");
                Directory.CreateDirectory(DriveA);
                Directory.CreateDirectory(DriveB);
                Directory.CreateDirectory(DriveN);
                EntryA = new DriveEntry { RootPath = DriveA, Name = "Drive A", DriveType = DriveType.Fixed, TotalBytes = 100 * Gb, FreeBytes = 10 * Gb };
                EntryB = new DriveEntry { RootPath = DriveB, Name = "Drive B", DriveType = DriveType.Fixed, TotalBytes = 100 * Gb, FreeBytes = 50 * Gb };
                EntryN = new DriveEntry { RootPath = DriveN, Name = "NAS", DriveType = DriveType.Network, TotalBytes = 500 * Gb, FreeBytes = 400 * Gb };
                Drives.Add(EntryA);
                Drives.Add(EntryB);
                Drives.Add(EntryN);

                Source = Tmp.Sub("driveA", "Games", "Test Game");
                Tmp.Write("driveA/Games/Test Game/Game.exe", "MZ-executable");
                Tmp.Write("driveA/Games/Test Game/data/level1.pak", new string('a', 2048));
                Tmp.Write("driveA/Games/Test Game/data/level2.pak", new string('b', 4096));
                Tmp.Write("driveA/Games/Test Game/bin/engine.dll", new string('c', 512));
            }

            public LinuxEnvironment Env()
            {
                return new LinuxEnvironment { HomeDir = Tmp.Sub("home"), ConfigDir = Tmp.Sub("cfg"), UserName = "tester" };
            }

            public LinuxMoveService Service()
            {
                return new LinuxMoveService(Env(), () => Drives);
            }

            public string Dest(string name = "Moved Game")
            {
                return Tmp.Sub("driveB", "Games", name);
            }

            public void Dispose()
            {
                Tmp.Dispose();
            }
        }

        public static void Run()
        {
            T.Section("LinuxMoveService / validation");

            T.Run("Valid move passes validation with stats and free-space maths", () =>
            {
                using (Fixture f = new Fixture())
                {
                    LinuxMoveService svc = f.Service();
                    GameMoveOptions opt = new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.Dest(), CreateJunction = false, MarginBytes = 1024 * 1024 };
                    MoveValidationResult v = svc.Validate(opt);
                    T.True(v.IsValid, "valid: " + v.Message);
                    T.Eq(string.Empty, v.Message ?? string.Empty);
                    T.Eq(4, v.SourceStats.FileCount);
                    T.Eq(2048L + 4096 + 512 + 13, v.SourceStats.TotalBytes);
                    T.Eq(f.DriveB, v.DestinationRoot);
                    T.Eq(50 * Gb, v.DestinationFreeBytes);
                    T.Eq(50 * Gb - v.SourceStats.TotalBytes, v.FreeBytesAfterMove);
                }
            });

            T.Run("Same drive is rejected", () =>
            {
                using (Fixture f = new Fixture())
                {
                    MoveValidationResult v = f.Service().Validate(new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.Tmp.Sub("driveA", "Other", "Game") });
                    T.False(v.IsValid, "should be invalid");
                    T.Contains("Drive A", v.Message);
                }
            });

            T.Run("Destination inside source, or source inside destination, is rejected", () =>
            {
                using (Fixture f = new Fixture())
                {
                    LinuxMoveService svc = f.Service();
                    MoveValidationResult inside = svc.Validate(new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.Tmp.Sub("driveA", "Games", "Test Game", "sub") });
                    T.False(inside.IsValid, "dest inside source");
                    T.Eq(Loc.Get("Engine_DestInsideSource"), inside.Message);

                    // Parent of the source on the same drive is also "same drive", so build a source on B
                    // and a destination that contains it on B as well -> source inside destination.
                    string destMother = f.Tmp.Sub("driveB", "Games");
                    MoveValidationResult parent = svc.Validate(new GameMoveOptions { SourcePath = f.Dest("Nested"), DestinationPath = destMother });
                    // Source does not exist yet: it must complain about the missing source first.
                    T.False(parent.IsValid, "missing source invalid");

                    Directory.CreateDirectory(f.Tmp.Sub("driveB", "Games", "Nested"));
                    File.WriteAllText(f.Tmp.Sub("driveB", "Games", "Nested", "Game.exe"), "MZ");
                    MoveValidationResult contain = svc.Validate(new GameMoveOptions { SourcePath = f.Dest("Nested"), DestinationPath = destMother });
                    T.False(contain.IsValid, "source inside destination");
                    T.Eq(Loc.Get("Engine_SourceContainsDest"), contain.Message);
                }
            });

            T.Run("Existing destination, file at destination and source problems are reported", () =>
            {
                using (Fixture f = new Fixture())
                {
                    LinuxMoveService svc = f.Service();
                    Directory.CreateDirectory(f.Dest("Taken"));
                    MoveValidationResult exists = svc.Validate(new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.Dest("Taken") });
                    T.False(exists.IsValid, "existing dest");
                    T.Contains("Taken", exists.Message);

                    string fileDest = f.Tmp.Sub("driveB", "Games", "afile");
                    Directory.CreateDirectory(Path.GetDirectoryName(fileDest));
                    File.WriteAllText(fileDest, "x");
                    MoveValidationResult file = svc.Validate(new GameMoveOptions { SourcePath = f.Source, DestinationPath = fileDest });
                    T.False(file.IsValid, "file exists at dest");
                    T.Eq(Loc.Format("Engine_FileExists", fileDest), file.Message);

                    MoveValidationResult missing = svc.Validate(new GameMoveOptions { SourcePath = f.Tmp.Sub("driveA", "Nope"), DestinationPath = f.Dest() });
                    T.False(missing.IsValid, "missing source");
                    T.Contains("Nope", missing.Message);

                    MoveValidationResult empty = svc.Validate(new GameMoveOptions { SourcePath = f.Source, DestinationPath = "  " });
                    T.False(empty.IsValid, "empty dest");
                    T.Eq(Loc.Get("Engine_ChooseTargetDrive"), empty.Message);

                    MoveValidationResult nullOpts = svc.Validate(null);
                    T.False(nullOpts.IsValid, "null options");

                    MoveValidationResult driveRoot = svc.Validate(new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.DriveB });
                    T.False(driveRoot.IsValid, "whole drive as dest");
                    T.Eq(Loc.Get("Lx_Engine_DestIsRoot"), driveRoot.Message);

                    MoveValidationResult driveRootSrc = svc.Validate(new GameMoveOptions { SourcePath = f.DriveA, DestinationPath = f.Dest() });
                    T.False(driveRootSrc.IsValid, "whole drive as source");
                    T.Eq(Loc.Get("Engine_SourceIsDrive"), driveRootSrc.Message);
                }
            });

            T.Run("Network destination is refused", () =>
            {
                using (Fixture f = new Fixture())
                {
                    MoveValidationResult v = f.Service().Validate(new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.Tmp.Sub("driveN", "Games", "Test Game") });
                    T.False(v.IsValid, "network dest invalid");
                    T.Eq(Loc.Get("Lx_Engine_NetworkTarget"), v.Message);
                }
            });

            T.Run("Not enough free space is reported with sizes", () =>
            {
                using (Fixture f = new Fixture())
                {
                    f.EntryB.FreeBytes = 1024; // 1 KB, folder needs ~6.5 KB + margin
                    MoveValidationResult v = f.Service().Validate(new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.Dest(), MarginBytes = 10 * 1024 });
                    T.False(v.IsValid, "no space");
                    T.Contains("Drive B", v.Message);
                    T.Contains("1.00 KB", v.Message);
                }
            });

            T.Section("LinuxMoveService / moving");

            T.Run("Move without link copies, verifies, deletes the source and reports progress", () =>
            {
                using (Fixture f = new Fixture())
                {
                    LinuxMoveService svc = f.Service();
                    DateTime sourceExeMtime = File.GetLastWriteTimeUtc(Path.Combine(f.Source, "Game.exe"));
                    DateTime sourcePakMtime = File.GetLastWriteTimeUtc(Path.Combine(f.Source, "data", "level2.pak"));
                    GameMoveOptions opt = new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.Dest(), CreateJunction = false };
                    SyncProgress progress = new SyncProgress();
                    MoveResult result = svc.MoveAsync(opt, progress, CancellationToken.None).GetAwaiter().GetResult();

                    T.True(result.Success, "success");
                    T.False(result.Cancelled, "not cancelled");
                    T.False(result.JunctionCreated, "no link");
                    T.Eq(f.Source, result.SourcePath);
                    T.Eq(f.Dest(), result.DestinationPath);
                    T.Eq(4, result.TotalFiles);
                    T.Eq(2048L + 4096 + 512 + 13, result.TotalBytes);
                    T.Eq(Loc.Get("Engine_Success"), result.Message);
                    T.True(result.Warning == null, "no warning: " + result.Warning);

                    T.False(Directory.Exists(f.Source), "source folder removed");
                    T.False(File.Exists(f.Tmp.Sub("driveA", "Games", "Test Game", "Game.exe")), "source file gone");
                    T.True(File.Exists(Path.Combine(f.Dest(), "Game.exe")), "exe copied");
                    T.Eq("MZ-executable", File.ReadAllText(Path.Combine(f.Dest(), "Game.exe")));
                    T.Eq(new string('b', 4096), File.ReadAllText(Path.Combine(f.Dest(), "data", "level2.pak")));
                    T.Eq(new string('c', 512), File.ReadAllText(Path.Combine(f.Dest(), "bin", "engine.dll")));

                    // destination file timestamps preserved
                    T.Eq(sourceExeMtime, File.GetLastWriteTimeUtc(Path.Combine(f.Dest(), "Game.exe")), "exe mtime preserved");
                    T.Eq(sourcePakMtime, File.GetLastWriteTimeUtc(Path.Combine(f.Dest(), "data", "level2.pak")), "pak mtime preserved");

                    List<MoveProgress> reports = progress.Reports;
                    T.True(reports.Count > 0, "progress reported");
                    T.True(reports.Any(r => r.Phase == MovePhase.Copying), "copying phase reported");
                    T.True(reports.Any(r => r.Phase == MovePhase.Verifying), "verifying phase reported");
                    T.True(reports.Any(r => r.Phase == MovePhase.Finalizing), "finalizing phase reported");
                    T.True(reports.Any(r => r.Phase == MovePhase.Done && Math.Abs(r.Percent - 100) < 0.001), "done 100%");
                    T.True(reports.Any(r => r.TotalFiles == 4 && r.TotalBytes == 2048L + 4096 + 512 + 13), "totals in progress");
                    T.Eq(MovePhase.Done, reports.Last().Phase, "last report is Done");
                    T.True(reports.Zip(reports.Skip(1), (a, b) => b.Percent >= a.Percent - 0.001).All(x => x), "percent never decreases");
                }
            });

            T.Run("Move with link: copy is verified, old folder replaced by hook link, backup deleted", () =>
            {
                using (Fixture f = new Fixture())
                {
                    LinuxMoveService svc = f.Service();
                    Dictionary<string, string> links = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    Func<string, string> norm = p => LinuxPath.NormalizeDirectory(p);
                    svc.IsLink = p => links.ContainsKey(norm(p)) || LinuxFolderScanner.IsSymlink(p);
                    svc.CreateLink = (link, target) => { links[norm(link)] = target; return null; };
                    svc.DeleteLink = p => links.Remove(norm(p));

                    GameMoveOptions opt = new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.Dest(), CreateJunction = true };
                    MoveResult result = svc.MoveAsync(opt, null, CancellationToken.None).GetAwaiter().GetResult();

                    T.True(result.Success, "success");
                    T.True(result.JunctionCreated, "link created");
                    T.Eq(Loc.Get("Lx_Engine_SuccessLink"), result.Message);
                    T.True(result.Warning == null, "no warning: " + result.Warning);
                    T.True(links.ContainsKey(norm(f.Source)), "link recorded at old location");
                    T.Eq(f.Dest(), links[norm(f.Source)], "link points at new destination");
                    T.False(Directory.Exists(f.Source), "old folder not present as real folder");
                    T.True(File.Exists(Path.Combine(f.Dest(), "data", "level1.pak")), "file at destination");
                    string[] leftovers = Directory.GetFileSystemEntries(Path.GetDirectoryName(f.Source));
                    T.Eq(0, leftovers.Length, "old folder and its backup were removed (link is simulated by the hook)");
                }
            });

            T.Run("Link failure restores the original folder and removes the copy", () =>
            {
                using (Fixture f = new Fixture())
                {
                    LinuxMoveService svc = f.Service();
                    svc.IsLink = p => LinuxFolderScanner.IsSymlink(p);
                    svc.CreateLink = (link, target) => "simulated refusal";

                    GameMoveOptions opt = new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.Dest(), CreateJunction = true };
                    GameMoveException ex = T.Throws<GameMoveException>(
                        () => svc.MoveAsync(opt, null, CancellationToken.None).GetAwaiter().GetResult(), "link failure");
                    T.Contains("simulated refusal", ex.Message);
                    T.True(File.Exists(Path.Combine(f.Source, "Game.exe")), "original exe restored");
                    T.True(File.Exists(Path.Combine(f.Source, "data", "level2.pak")), "original data restored");
                    T.False(Directory.Exists(f.Dest()), "partial destination cleaned up");
                    string destGames = f.Tmp.Sub("driveB", "Games");
                    T.True(!Directory.Exists(destGames) || Directory.GetDirectories(destGames).Length == 0, "no leftover folders on dest drive");
                    string[] leftovers = Directory.GetFileSystemEntries(Path.GetDirectoryName(f.Source));
                    T.Eq("Test Game", string.Join(",", leftovers.Select(Path.GetFileName).ToArray()), "backup renamed back, none left");
                }
            });

            T.Run("Pre-cancelled token returns a cancelled result and leaves the source untouched", () =>
            {
                using (Fixture f = new Fixture())
                {
                    LinuxMoveService svc = f.Service();
                    CancellationTokenSource cts = new CancellationTokenSource();
                    cts.Cancel();
                    GameMoveOptions opt = new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.Dest(), CreateJunction = true };
                    MoveResult result = svc.MoveAsync(opt, null, cts.Token).GetAwaiter().GetResult();
                    T.True(result.Cancelled, "cancelled");
                    T.False(result.Success, "not success");
                    T.Eq(Loc.Get("Engine_Cancelled"), result.Message);
                    T.True(File.Exists(Path.Combine(f.Source, "Game.exe")), "source intact");
                    T.False(Directory.Exists(f.Dest()), "destination not created");
                }
            });

            T.Run("Cancel during copy deletes the partial destination and keeps the source", () =>
            {
                using (Fixture f = new Fixture())
                {
                    // A few more files so the copy lasts long enough to be interrupted.
                    for (int i = 0; i < 40; i++)
                    {
                        f.Tmp.Write("driveA/Games/Test Game/many/file" + i + ".bin", new string('x', 1024));
                    }
                    LinuxMoveService svc = f.Service();
                    CancellationTokenSource cts = new CancellationTokenSource();
                    SyncProgress progress = new SyncProgress();
                    progress.OnReport = p =>
                    {
                        if (p.Phase == MovePhase.Copying) cts.Cancel();
                    };
                    GameMoveOptions opt = new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.Dest(), CreateJunction = true };
                    MoveResult result = svc.MoveAsync(opt, progress, cts.Token).GetAwaiter().GetResult();
                    T.True(result.Cancelled, "cancelled");
                    T.False(result.Success, "not success");
                    T.Eq(f.Source, result.SourcePath);
                    T.True(File.Exists(Path.Combine(f.Source, "Game.exe")), "source intact");
                    T.True(File.Exists(Path.Combine(f.Source, "many", "file39.bin")), "all source files intact");
                    T.False(Directory.Exists(f.Dest()), "partial destination removed");
                    T.True(progress.Reports.Any(p => p.Phase == MovePhase.Cancelled), "cancelled phase reported");
                    T.Contains(Loc.Get("Engine_Cancelled"), result.Message);
                }
            });

            T.Run("Link check hook: if the source is reported as a link, validation refuses it", () =>
            {
                using (Fixture f = new Fixture())
                {
                    LinuxMoveService svc = f.Service();
                    svc.IsLink = p => LinuxPath.EqualsPath(p, f.Source);
                    MoveValidationResult v = svc.Validate(new GameMoveOptions { SourcePath = f.Source, DestinationPath = f.Dest() });
                    T.False(v.IsValid, "link source invalid");
                    T.Eq(Loc.Get("Lx_Engine_SourceIsLink"), v.Message);
                }
            });

            T.Run("Stale repoint paths that are not links are left alone", () =>
            {
                using (Fixture f = new Fixture())
                {
                    // A real folder at an "old link" path must never be modified.
                    string pretendOld = f.Tmp.Sub("driveA", "Old Place", "Test Game");
                    f.Tmp.Write("driveA/Old Place/Test Game/precious.txt", "keep me");
                    LinuxMoveService svc = f.Service();
                    svc.IsLink = p => LinuxFolderScanner.IsSymlink(p);
                    var opt = new GameMoveOptions
                    {
                        SourcePath = f.Source,
                        DestinationPath = f.Dest(),
                        CreateJunction = false,
                        RepointLinkPaths = new List<string> { pretendOld, f.Tmp.Sub("driveA", "Missing", "Link") }
                    };
                    MoveResult result = svc.MoveAsync(opt, null, CancellationToken.None).GetAwaiter().GetResult();
                    T.True(result.Success, "move succeeded");
                    T.True(File.Exists(Path.Combine(pretendOld, "precious.txt")), "unrelated real folder untouched");
                }
            });
        }
    }
}
