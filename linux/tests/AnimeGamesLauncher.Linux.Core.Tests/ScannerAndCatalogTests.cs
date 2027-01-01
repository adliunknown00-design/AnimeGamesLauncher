using AnimeGamesLauncher.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AnimeGamesLauncher.Linux.Core.Tests
{
    internal static class ScannerAndCatalogTests
    {
        public static void Run()
        {
            T.Section("LinuxFolderScanner");

            T.Run("Scan counts files, folders and bytes recursively", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    tmp.Write("a.bin", new string('x', 100));
                    tmp.Write("sub/b.bin", new string('y', 250));
                    tmp.Write("sub/deep/c.bin", new string('z', 50));
                    Directory.CreateDirectory(tmp.Sub("empty"));
                    FolderStats stats = LinuxFolderScanner.Scan(tmp.Path);
                    T.Eq(3, stats.FileCount, "files");
                    T.Eq(4, stats.DirectoryCount, "dirs (root, sub, deep, empty)");
                    T.Eq(400L, stats.TotalBytes, "bytes");
                }
            });

            T.Run("Scan ignores hidden files? no: hidden dot files are counted like normal files", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    tmp.Write(".hidden", "abc");
                    tmp.Write("visible", "de");
                    FolderStats stats = LinuxFolderScanner.Scan(tmp.Path);
                    T.Eq(2, stats.FileCount);
                    T.Eq(5L, stats.TotalBytes);
                }
            });

            T.Run("Scan of missing folder throws DirectoryNotFoundException", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    T.Throws<DirectoryNotFoundException>(() => LinuxFolderScanner.Scan(tmp.Sub("nope")), "missing folder");
                }
            });

            T.Run("DeleteDirectorySafe removes nested content and the folder itself", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    tmp.Write("game/data.pak", "12345");
                    tmp.Write("game/sub/deep/file.txt", "abc");
                    string game = tmp.Sub("game");
                    LinuxFolderScanner.DeleteDirectorySafe(game);
                    T.False(Directory.Exists(game), "folder removed");
                    T.False(LinuxFolderScanner.EntryExists(game), "nothing left behind");
                }
            });

            T.Run("IsSymlink is false for ordinary folders and files; EntryExists detects both", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    tmp.Write("dir/file.txt", "x");
                    T.False(LinuxFolderScanner.IsSymlink(tmp.Sub("dir")), "dir not a link");
                    T.False(LinuxFolderScanner.IsSymlink(tmp.Sub("dir", "file.txt")), "file not a link");
                    T.True(LinuxFolderScanner.EntryExists(tmp.Sub("dir")), "dir exists");
                    T.True(LinuxFolderScanner.EntryExists(tmp.Sub("dir", "file.txt")), "file exists");
                    T.False(LinuxFolderScanner.EntryExists(tmp.Sub("dir", "missing.txt")), "missing does not exist");
                    T.False(LinuxFolderScanner.IsSymlink(tmp.Sub("missing")), "missing is not a link");
                }
            });

            T.Section("LinuxGameCatalog / definitions");

            T.Run("Eight games with the same ids and metadata as Windows", () =>
            {
                T.Eq(8, LinuxGameCatalog.Games.Count, "game count");
                string[] expected = { "genshin", "starrail", "zzz", "petitplanet", "nte", "wutheringwaves", "silverpalace", "endfield" };
                T.Eq(string.Join(",", expected), string.Join(",", LinuxGameCatalog.Games.Select(g => g.Id)));
                foreach (GameDefinition def in LinuxGameCatalog.Games)
                {
                    T.False(string.IsNullOrWhiteSpace(def.Title), def.Id + " title");
                    T.True(def.CandidateFolders.Length > 0, def.Id + " folders");
                    T.True(def.MarkerFiles.Length > 0, def.Id + " markers");
                    foreach (string folder in def.CandidateFolders)
                    {
                        T.False(folder.Contains("\\"), def.Id + " folder must use forward slashes: " + folder);
                    }
                }
                T.Eq("Buka HoYoPlay", LinuxGameCatalog.Find("genshin").LauncherLabel);
                T.Eq("Open HoYoPlay", LinuxGameCatalog.Find("genshin").LauncherLabelEn);
                T.Eq("Open Gryphline Launcher", LinuxGameCatalog.Find("endfield").LauncherLabelEn);
            });

            T.Run("Every Lx_ key used by the shared launcher texts exists", () =>
            {
                string[] keys =
                {
                    "Lx_Card_LinkText", "Lx_Card_LinkTip", "Lx_Card_LinkBadge", "Lx_Card_Command", "Lx_Card_CommandTip",
                    "Lx_Card_CommandSetTip", "Lx_Drive_System", "Lx_Drive_DetailFormat", "Lx_Drive_ModelFormat",
                    "Lx_Header_LauncherModeTip", "Lx_Footer_NotePrefix", "Lx_Footer_NoteJunction", "Lx_Footer_NoteSuffix",
                    "Lx_Move_Subtitle", "Lx_Move_ExistingLinks", "Lx_Move_LinkNetwork", "Lx_Move_LinkLocal", "Lx_Move_KeepLink",
                    "Lx_Move_PlanLinkKept", "Lx_Move_PlanNoLink", "Lx_Move_HintNoLinkSuffix", "Lx_Move_GameInsideLink",
                    "Lx_Progress_PathLink", "Lx_Progress_PathNoLink", "Lx_Result_LinkCreated", "Lx_Result_NoLink",
                    "Lx_Result_StepLink", "Lx_Result_StepNoLink", "Lx_Command_Kicker", "Lx_Command_Title", "Lx_Command_Help",
                    "Lx_Command_Placeholder", "Lx_Command_AutoLabel", "Lx_Command_AutoSteam", "Lx_Command_AutoLauncherWine",
                    "Lx_Command_AutoWine", "Lx_Command_AutoSteamDirect", "Lx_Command_AutoNone", "Lx_Command_Clear",
                    "Lx_Command_Save", "Lx_PathDialog_Title", "Lx_PathDialog_Help", "Lx_PathDialog_Use", "Lx_PathDialog_Browse",
                    "Lx_Msg_NoLaunchMethod", "Lx_Reason_NoSteam", "Lx_Reason_NoWine", "Lx_Reason_NoExe", "Lx_Reason_NoLauncher",
                    "Lx_Engine_CopyFailed", "Lx_Engine_LinkFailedRestored", "Lx_Engine_LinkFailedKept", "Lx_Engine_SuccessLink",
                    "Lx_Engine_CreatingLinkMessage", "Lx_Engine_NetworkTarget", "Lx_Engine_DestIsRoot", "Lx_Engine_SourceIsLink",
                    "Lx_Engine_LinkNotEmpty", "Lx_Launch_NoFolder", "Lx_Launch_StillRunning",
                    "Result_NoEngineResult", "Result_NoFailureMessage"
                };
                string original = Loc.Language;
                try
                {
                    foreach (string key in keys)
                    {
                        Loc.SetLanguage(Loc.Malay);
                        string ms = Loc.Get(key);
                        Loc.SetLanguage(Loc.English);
                        string en = Loc.Get(key);
                        T.False(string.IsNullOrEmpty(ms) || ms == key, "missing Malay text for " + key);
                        T.False(string.IsNullOrEmpty(en) || en == key, "missing English text for " + key);
                        T.False(ms.Contains("\uFFFD") || en.Contains("\uFFFD"), "replacement character in " + key);
                        bool platformNeutral = key.EndsWith("Format", StringComparison.Ordinal) || key.StartsWith("Lx_Command_Auto", StringComparison.Ordinal);
                        if (!platformNeutral) T.False(ms == en, "Malay and English should differ for " + key);
                    }
                }
                finally
                {
                    Loc.SetLanguage(original);
                }
            });

            T.Section("LinuxGameCatalog / Steam files");

            T.Run("ReadSteamLibraries parses libraryfolders.vdf (new path entries, escaped backslashes)", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    string steam = tmp.Sub("Steam");
                    string lib1 = tmp.Sub("SteamLibrary");
                    string lib2 = tmp.Sub("Library Two");
                    Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
                    Directory.CreateDirectory(Path.Combine(lib1, "steamapps"));
                    Directory.CreateDirectory(Path.Combine(lib2, "steamapps"));
                    string vdf =
                        "\"libraryfolders\"\n{\n" +
                        "\t\"0\"\n\t{\n\t\t\"path\"\t\t\"" + steam.Replace("\\", "\\\\") + "\"\n\t\t\"apps\"\n\t\t{\n\t\t\t\"228980\"\t\t\"1\"\n\t\t}\n\t}\n" +
                        "\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + lib1.Replace("\\", "\\\\") + "\"\n\t}\n" +
                        "\t\"2\"\n\t{\n\t\t\"path\"\t\t\"" + lib2.Replace("\\", "\\\\") + "\"\n\t}\n" +
                        "\t\"3\"\n\t{\n\t\t\"path\"\t\t\"/does/not/exist/SteamLibrary\"\n\t}\n" +
                        "}\n";
                    File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"), vdf);
                    List<string> libs = LinuxGameCatalog.ReadSteamLibraries(steam);
                    T.Eq(3, libs.Count, "base + 2 existing libraries; missing library skipped");
                    T.Eq(steam, libs[0]);
                    T.Eq(lib1, libs[1]);
                    T.Eq(lib2, libs[2]);
                }
            });

            T.Run("ReadSteamLibraries keeps working without a vdf file", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    string steam = tmp.Sub("Steam");
                    Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
                    List<string> libs = LinuxGameCatalog.ReadSteamLibraries(steam);
                    T.Eq(1, libs.Count);
                    T.Eq(steam, libs[0]);
                }
            });

            T.Run("TryParseManifest reads appid and installdir", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    string acf = tmp.Write("appmanifest_3513350.acf",
                        "\"AppState\"\n{\n\t\"appid\"\t\t\"3513350\"\n\t\"Universe\"\t\t\"1\"\n\t\"name\"\t\t\"Wuthering Waves\"\n\t\"installdir\"\t\t\"Wuthering Waves Game\"\n\t\"StateFlags\"\t\t\"4\"\n}\n");
                    string id, dir;
                    T.True(LinuxGameCatalog.TryParseManifest(acf, out id, out dir), "manifest parsed");
                    T.Eq("3513350", id);
                    T.Eq("Wuthering Waves Game", dir);

                    string bad = tmp.Write("appmanifest_bad.acf", "\"AppState\" { }");
                    T.False(LinuxGameCatalog.TryParseManifest(bad, out id, out dir), "empty manifest rejected");
                    T.False(LinuxGameCatalog.TryParseManifest(tmp.Sub("missing.acf"), out id, out dir), "missing manifest rejected");
                }
            });

            T.Section("LinuxGameCatalog / detection");

            T.Run("Detects HoYoPlay games, a Steam library game and Wine launcher on a real folder tree", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    string home = tmp.Sub("home");
                    Directory.CreateDirectory(home);
                    tmp.Write("home/Genshin Impact game/GenshinImpact.exe", "MZ");
                    tmp.Write("home/Games/Star Rail Games/StarRail.exe", "MZ");
                    tmp.Write("home/.wine/drive_c/Program Files/HoYoPlay/launcher.exe", "MZ");

                    string steam = tmp.Sub("steam");
                    string lib = tmp.Sub("SteamLibrary");
                    Directory.CreateDirectory(Path.Combine(steam, "steamapps"));
                    Directory.CreateDirectory(Path.Combine(lib, "steamapps"));
                    File.WriteAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"),
                        "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"" + steam.Replace("\\", "\\\\") + "\"\n\t}\n" +
                        "\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + lib.Replace("\\", "\\\\") + "\"\n\t}\n}\n");
                    File.WriteAllText(Path.Combine(lib, "steamapps", "appmanifest_3513350.acf"),
                        "\"AppState\"\n{\n\t\"appid\"\t\t\"3513350\"\n\t\"installdir\"\t\t\"Wuthering Waves Game\"\n}\n");
                    tmp.Write("SteamLibrary/steamapps/common/Wuthering Waves Game/Wuthering Waves.exe", "MZ");
                    tmp.Write("SteamLibrary/steamapps/common/Wuthering Waves Game/launcher.exe", "MZ");

                    // Put the Steam base inside the fake home so BuildContext finds it.
                    tmp.Write("home/.local/share/Steam/steamapps/libraryfolders.vdf",
                        "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"" + steam.Replace("\\", "\\\\") + "\"\n\t}\n" +
                        "\t\"1\"\n\t{\n\t\t\"path\"\t\t\"" + lib.Replace("\\", "\\\\") + "\"\n\t}\n}\n");

                    LinuxEnvironment env = new LinuxEnvironment { HomeDir = home, ConfigDir = tmp.Sub("cfg"), UserName = "adli" };
                    List<DriveEntry> drives = new List<DriveEntry>
                    {
                        new DriveEntry { RootPath = tmp.Path, Name = "Data", DriveType = DriveType.Fixed }
                    };
                    LinuxSearchContext ctx = LinuxGameCatalog.BuildContext(env, drives);
                    T.False(ctx.IsPreview, "not preview");
                    // home Steam base, the "steam" library from the vdf and the extra library from the vdf.
                    T.Eq(3, ctx.SteamAppsDirs.Count, "steamapps folders found");

                    DetectedGame genshin = LinuxGameCatalog.Detect(LinuxGameCatalog.Find("genshin"), ctx, null);
                    T.True(genshin.IsInstalled, "genshin found");
                    T.Eq(Path.Combine(home, "Genshin Impact game"), genshin.InstallPath);
                    T.Eq(Path.Combine(home, "Genshin Impact game", "GenshinImpact.exe"), genshin.ExePath);
                    T.Eq(Path.Combine(home, ".wine", "drive_c", "Program Files", "HoYoPlay", "launcher.exe"), genshin.LauncherPath, "HoYoPlay launcher in wine prefix");
                    T.Eq(tmp.Path, genshin.DriveRoot);
                    T.Eq("Data", genshin.DriveName);

                    DetectedGame starrail = LinuxGameCatalog.Detect(LinuxGameCatalog.Find("starrail"), ctx, null);
                    T.True(starrail.IsInstalled, "star rail found under ~/Games");
                    T.Eq(Path.Combine(home, "Games", "Star Rail Games"), starrail.InstallPath);
                    T.Eq(Path.Combine(home, "Games", "Star Rail Games", "StarRail.exe"), starrail.ExePath);

                    DetectedGame wuwa = LinuxGameCatalog.Detect(LinuxGameCatalog.Find("wutheringwaves"), ctx, null);
                    T.True(wuwa.IsInstalled, "wuthering waves found in Steam library");
                    T.Eq(Path.Combine(lib, "steamapps", "common", "Wuthering Waves Game"), wuwa.InstallPath);
                    T.Eq("3513350", wuwa.SteamAppId, "steam app id");
                    T.Eq(Path.Combine(lib, "steamapps", "common", "Wuthering Waves Game", "launcher.exe"), wuwa.LauncherPath);

                    DetectedGame zzz = LinuxGameCatalog.Detect(LinuxGameCatalog.Find("zzz"), ctx, null);
                    T.False(zzz.IsInstalled, "zzz not installed");
                }
            });

            T.Run("Custom folder is detected even outside the search roots and flagged as custom", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    string home = tmp.Sub("home");
                    Directory.CreateDirectory(home);
                    string custom = tmp.Sub("RandomPlace", "My NTE");
                    tmp.Write("RandomPlace/My NTE/NTEGlobalLauncher.exe", "MZ");
                    tmp.Write("RandomPlace/My NTE/Client/WindowsNoEditor/HT/Binaries/Win64/HTGame.exe", "MZ");

                    LinuxEnvironment env = new LinuxEnvironment { HomeDir = home, ConfigDir = tmp.Sub("cfg") };
                    LinuxSearchContext ctx = LinuxGameCatalog.BuildContext(env, new List<DriveEntry>());
                    DetectedGame nte = LinuxGameCatalog.Detect(LinuxGameCatalog.Find("nte"), ctx, custom);
                    T.True(nte.IsInstalled, "custom NTE found");
                    T.True(nte.IsCustomPath, "flagged custom");
                    T.Eq(custom, nte.InstallPath);
                    T.Eq(Path.Combine(custom, "NTEGlobalLauncher.exe"), nte.LauncherPath);
                    T.Eq(Path.Combine(custom, "Client", "WindowsNoEditor", "HT", "Binaries", "Win64", "HTGame.exe"), nte.ExePath);

                    // A custom folder without any marker is rejected, and no standard folder exists.
                    DetectedGame none = LinuxGameCatalog.Detect(LinuxGameCatalog.Find("nte"), ctx, tmp.Sub("RandomPlace"));
                    T.False(none.IsInstalled, "folder without marker is not accepted");
                }
            });

            T.Run("IsValidGameFolder and ResolveGameFolder validate a typed path", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    tmp.Write("Silver Palace/SilverPalaceClient.exe", "MZ");
                    string empty = tmp.Sub("Empty Folder");
                    Directory.CreateDirectory(empty);
                    GameDefinition def = LinuxGameCatalog.Find("silverpalace");
                    string marker;
                    T.True(LinuxGameCatalog.IsValidGameFolder(def, tmp.Sub("Silver Palace"), out marker), "folder with marker is valid");
                    T.Eq("SilverPalaceClient.exe", marker);
                    T.False(LinuxGameCatalog.IsValidGameFolder(def, empty, out marker), "folder without marker is not valid");
                    // The nested marker template makes the parent of "Silver Palace" a valid game folder too.
                    T.True(LinuxGameCatalog.IsValidGameFolder(def, tmp.Path, out marker), "nested marker accepted");

                    bool isLink;
                    string linkPath;
                    string resolved = LinuxGameCatalog.ResolveGameFolder(tmp.Sub("Silver Palace"), out isLink, out linkPath);
                    T.Eq(tmp.Sub("Silver Palace"), resolved);
                    T.False(isLink, "plain folder is not a link");
                }
            });

            T.Run("LauncherExe next to a nested marker is found (silver palace)", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    string home = tmp.Sub("home");
                    Directory.CreateDirectory(home);
                    tmp.Write("home/SilverPalaceGamesGlobal/Silver Palace/SilverPalaceClient.exe", "MZ");
                    tmp.Write("home/SilverPalaceGamesGlobal/Silver Palace/Launcher.exe", "MZ");
                    LinuxEnvironment env = new LinuxEnvironment { HomeDir = home, ConfigDir = tmp.Sub("cfg") };
                    LinuxSearchContext ctx = LinuxGameCatalog.BuildContext(env, new List<DriveEntry>());
                    DetectedGame sp = LinuxGameCatalog.Detect(LinuxGameCatalog.Find("silverpalace"), ctx, null);
                    T.True(sp.IsInstalled, "silver palace found");
                    T.Eq(Path.Combine(home, "SilverPalaceGamesGlobal", "Silver Palace", "SilverPalaceClient.exe"), sp.ExePath);
                    T.Eq(Path.Combine(home, "SilverPalaceGamesGlobal", "Silver Palace", "Launcher.exe"), sp.LauncherPath);
                }
            });

            T.Section("PreviewData");

            T.Run("Preview games match the fabricated drives", () =>
            {
                LinuxEnvironment env = LinuxEnvironment.CreateDefault();
                env.IsPreview = true;
                List<DriveEntry> drives = LinuxDrives.GetDrives(env);
                LinuxSearchContext ctx = PreviewData.BuildContext(env, drives);
                T.True(ctx.IsPreview, "preview context");

                DetectedGame genshin = PreviewData.Detect(LinuxGameCatalog.Find("genshin"), ctx, null);
                T.True(genshin.IsInstalled && genshin.IsPreview, "genshin preview installed");
                T.Eq("/mnt/games", genshin.DriveRoot);
                T.Eq("/mnt/games", genshin.DriveName);
                T.Eq(PreviewData.WineLauncher, genshin.LauncherPath);
                T.Eq("/mnt/games/Genshin Impact game/GenshinImpact.exe", genshin.ExePath);

                DetectedGame starrail = PreviewData.Detect(LinuxGameCatalog.Find("starrail"), ctx, null);
                T.True(starrail.IsInstalled, "star rail preview");
                T.Eq("/", starrail.DriveRoot, "home drive root is /");
                T.True(starrail.LinkPaths.Contains("/mnt/games/Star Rail Games"), "star rail has an old link");

                DetectedGame zzz = PreviewData.Detect(LinuxGameCatalog.Find("zzz"), ctx, null);
                T.Eq("/run/media/adli/TOSHIBA", zzz.DriveRoot, "zzz is on the USB drive");

                DetectedGame wuwa = PreviewData.Detect(LinuxGameCatalog.Find("wutheringwaves"), ctx, null);
                T.Eq("3513350", wuwa.SteamAppId);
                T.Eq("/", wuwa.DriveRoot);

                DetectedGame nte = PreviewData.Detect(LinuxGameCatalog.Find("nte"), ctx, null);
                T.Eq("/mnt/games", nte.DriveRoot);
                T.Eq("/mnt/games/Neverness To Everness/NTEGlobalLauncher.exe", nte.LauncherPath);

                T.False(PreviewData.Detect(LinuxGameCatalog.Find("endfield"), ctx, null).IsInstalled, "endfield not installed in preview");
                T.False(PreviewData.Detect(LinuxGameCatalog.Find("petitplanet"), ctx, null).IsInstalled, "petit planet not installed in preview");
                T.False(PreviewData.Detect(LinuxGameCatalog.Find("silverpalace"), ctx, null).IsInstalled, "silver palace not installed in preview");

                DetectedGame custom = PreviewData.Detect(LinuxGameCatalog.Find("endfield"), ctx, "/mnt/games/EndField Game");
                T.True(custom.IsInstalled && custom.IsCustomPath, "custom path makes endfield appear");
                T.Eq("/mnt/games", custom.DriveRoot);
            });
        }
    }
}
