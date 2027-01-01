using AnimeGamesLauncher.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AnimeGamesLauncher.Linux.Core.Tests
{
    internal static class LauncherTests
    {
        private static LinuxSearchContext PreviewContext()
        {
            LinuxEnvironment env = LinuxEnvironment.CreateDefault();
            env.IsPreview = true;
            return PreviewData.BuildContext(env, LinuxDrives.GetDrives(env));
        }

        private static DetectedGame Game(string id)
        {
            return PreviewData.Detect(LinuxGameCatalog.Find(id), PreviewContext(), null);
        }

        private static LinuxLaunchContext Both(string steam = "steam", string wine = "wine")
        {
            return new LinuxLaunchContext { SteamCommand = steam, WineCommand = wine };
        }

        public static void Run()
        {
            T.Section("LinuxLauncher / plans");

            T.Run("No context or missing game gives an empty plan", () =>
            {
                LaunchPlan none = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("genshin"), Game("genshin"), null, true, null);
                T.True(none.IsNone, "null context");
                LaunchPlan notInstalled = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("endfield"), Game("endfield"), Both(), true, null);
                T.True(notInstalled.IsNone, "not installed");
                LaunchPlan nullGame = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("genshin"), null, Both(), true, null);
                T.True(nullGame.IsNone, "null game");
            });

            T.Run("Genshin: launcher mode prefers Wine + HoYoPlay launcher with its prefix", () =>
            {
                LinuxLaunchContext ctx = Both();
                DetectedGame game = Game("genshin");
                LaunchPlan plan = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("genshin"), game, ctx, true, null);
                T.Eq(LaunchKind.WineLauncher, plan.Kind);
                T.Eq("env WINEPREFIX='/home/adli/.wine' wine '" + PreviewData.WineLauncher + "'", plan.Command);
                T.Eq("Wine + launcher: launcher.exe", plan.Summary);
                T.Eq("/home/adli/.wine/drive_c/Program Files/HoYoPlay", plan.WorkingDirectory);
                T.Eq(PreviewData.WineLauncher, plan.ExePath);
                T.Eq(game.InstallPath, plan.Folder);
            });

            T.Run("Genshin: direct mode runs the game exe with Wine, no fake prefix outside drive_c", () =>
            {
                LaunchPlan plan = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("genshin"), Game("genshin"), Both(), false, null);
                T.Eq(LaunchKind.WineExe, plan.Kind);
                T.Eq("wine '/mnt/games/Genshin Impact game/GenshinImpact.exe'", plan.Command);
                T.Eq("Wine + exe: GenshinImpact.exe", plan.Summary);
                T.Eq("/mnt/games/Genshin Impact game", plan.WorkingDirectory);
            });

            T.Run("Secondary button mirrors Windows: direct in launcher mode, launcher in direct mode", () =>
            {
                DetectedGame game = Game("genshin");
                LinuxLaunchContext ctx = Both();
                LaunchPlan primaryLauncher = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("genshin"), game, ctx, true, null);
                LaunchPlan secondaryLauncher = LinuxLauncher.BuildSecondary(LinuxGameCatalog.Find("genshin"), game, ctx, true, null, primaryLauncher);
                T.Eq(LaunchKind.WineExe, secondaryLauncher.Kind);
                T.False(secondaryLauncher.SameCommand(primaryLauncher), "secondary differs from primary");

                LaunchPlan primaryDirect = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("genshin"), game, ctx, false, null);
                LaunchPlan secondaryDirect = LinuxLauncher.BuildSecondary(LinuxGameCatalog.Find("genshin"), game, ctx, false, null, primaryDirect);
                T.Eq(LaunchKind.WineLauncher, secondaryDirect.Kind);
            });

            T.Run("Steam game: Steam plan wins; direct mode also uses Steam Proton and hides the secondary", () =>
            {
                DetectedGame game = Game("wutheringwaves");
                LinuxLaunchContext ctx = Both();
                LaunchPlan launcher = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("wutheringwaves"), game, ctx, true, null);
                T.Eq(LaunchKind.Steam, launcher.Kind);
                T.Eq("steam steam://rungameid/3513350", launcher.Command);
                T.Eq("Steam (appid 3513350)", launcher.Summary);

                LaunchPlan direct = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("wutheringwaves"), game, ctx, false, null);
                T.Eq(LaunchKind.Steam, direct.Kind);
                T.Eq("steam steam://rungameid/3513350", direct.Command);
                T.Eq("Steam Proton (appid 3513350)", direct.Summary);
                T.True(direct.SameCommand(launcher), "same steam command");

                T.True(LinuxLauncher.BuildSecondary(LinuxGameCatalog.Find("wutheringwaves"), game, ctx, true, null, launcher).IsNone, "no secondary in launcher mode");
                T.True(LinuxLauncher.BuildSecondary(LinuxGameCatalog.Find("wutheringwaves"), game, ctx, false, null, direct).IsNone, "no secondary in direct mode");
            });

            T.Run("Flatpak Steam command is used when Steam only exists as a Flatpak", () =>
            {
                LinuxLaunchContext ctx = new LinuxLaunchContext { SteamCommand = "flatpak run com.valvesoftware.Steam", WineCommand = null };
                LaunchPlan plan = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("wutheringwaves"), Game("wutheringwaves"), ctx, true, null);
                T.Eq(LaunchKind.Steam, plan.Kind);
                T.Eq("flatpak run com.valvesoftware.Steam steam://rungameid/3513350", plan.Command);
            });

            T.Run("Steam-only machine: Steam game works, Wine-only game has no plan", () =>
            {
                LinuxLaunchContext ctx = new LinuxLaunchContext { SteamCommand = "steam", WineCommand = null };
                T.Eq(LaunchKind.Steam, LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("wutheringwaves"), Game("wutheringwaves"), ctx, true, null).Kind);
                T.True(LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("genshin"), Game("genshin"), ctx, true, null).IsNone, "genshin needs wine");
            });

            T.Run("Wine-only machine: Steam game falls back to Wine exe", () =>
            {
                LinuxLaunchContext ctx = new LinuxLaunchContext { SteamCommand = null, WineCommand = "wine64" };
                LaunchPlan plan = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("wutheringwaves"), Game("wutheringwaves"), ctx, true, null);
                T.Eq(LaunchKind.WineExe, plan.Kind);
                T.Eq("wine64 '/home/adli/.local/share/Steam/steamapps/common/Wuthering Waves Game/Wuthering Waves.exe'", plan.Command);
            });

            T.Run("Wine launcher plan for NTE, Steam preferred when both a Steam id and launcher exist", () =>
            {
                LinuxLaunchContext ctx = Both();
                LaunchPlan nte = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("nte"), Game("nte"), ctx, true, null);
                T.Eq(LaunchKind.WineLauncher, nte.Kind);
                T.Eq("wine '/mnt/games/Neverness To Everness/NTEGlobalLauncher.exe'", nte.Command);
                T.Eq("Wine + launcher: NTEGlobalLauncher.exe", nte.Summary);

                DetectedGame steamWithLauncher = Game("wutheringwaves");
                steamWithLauncher.LauncherPath = "/mnt/games/Wuthering Waves Game/launcher.exe";
                LaunchPlan steam = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("wutheringwaves"), steamWithLauncher, ctx, true, null);
                T.Eq(LaunchKind.Steam, steam.Kind);
                LaunchPlan fallback = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("wutheringwaves"), steamWithLauncher, new LinuxLaunchContext { WineCommand = "wine" }, true, null);
                T.Eq(LaunchKind.WineLauncher, fallback.Kind);
            });

            T.Run("Custom command replaces placeholders and is shell-quoted; automatic plan ignores it", () =>
            {
                DetectedGame genshin = Game("genshin");
                string custom = "gamescope -W 2560 -H 1440 -- \"%exe%\" %folder% %launcher%";
                LaunchPlan plan = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("genshin"), genshin, Both(), true, custom);
                T.Eq(LaunchKind.Custom, plan.Kind);
                T.Eq("gamescope -W 2560 -H 1440 -- '/mnt/games/Genshin Impact game/GenshinImpact.exe' '/mnt/games/Genshin Impact game' '/home/adli/.wine/drive_c/Program Files/HoYoPlay/launcher.exe'", plan.Command);
                T.Eq(custom, plan.Summary);
                T.Eq(genshin.InstallPath, plan.WorkingDirectory);

                LaunchPlan auto = LinuxLauncher.BuildAutomatic(LinuxGameCatalog.Find("genshin"), genshin, Both(), true);
                T.Eq(LaunchKind.WineLauncher, auto.Kind);

                // Custom command identical to the automatic one: the secondary button is hidden.
                LaunchPlan same = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("genshin"), genshin, Both(), false,
                    "wine '/mnt/games/Genshin Impact game/GenshinImpact.exe'");
                T.Eq(LaunchKind.Custom, same.Kind);
                T.True(LinuxLauncher.BuildSecondary(LinuxGameCatalog.Find("genshin"), genshin, Both(), false,
                    "wine '/mnt/games/Genshin Impact game/GenshinImpact.exe'", same).IsNone, "secondary hidden when duplicate");

                LaunchPlan other = LinuxLauncher.BuildSecondary(LinuxGameCatalog.Find("genshin"), genshin, Both(), true, custom, plan);
                T.Eq(LaunchKind.WineLauncher, other.Kind);
            });

            T.Run("SubstituteCustom handles quotes, apostrophes and missing values", () =>
            {
                DetectedGame game = new DetectedGame();
                game.IsInstalled = true;
                game.InstallPath = "/mnt/games/It's Here";
                game.ExePath = null;
                string result = LinuxLauncher.SubstituteCustom("run \"%folder%\" %exe% --x=%folder%", game);
                T.Eq("run '/mnt/games/It'\\''s Here' '' --x='/mnt/games/It'\\''s Here'", result);
                T.Eq("", LinuxLauncher.SubstituteCustom("", game));
            });

            T.Run("WinePrefixFor extracts the prefix from a drive_c path", () =>
            {
                T.Eq("/home/adli/.wine", LinuxLauncher.WinePrefixFor("/home/adli/.wine/drive_c/Program Files/HoYoPlay/launcher.exe"));
                T.Eq("/home/adli/Games/Heroic/Prefixes/Genshin", LinuxLauncher.WinePrefixFor("/home/adli/Games/Heroic/Prefixes/Genshin/drive_c/Genshin Impact game/GenshinImpact.exe"));
                T.True(LinuxLauncher.WinePrefixFor("/mnt/games/Genshin Impact game/GenshinImpact.exe") == null, "no drive_c -> no prefix");
                T.True(LinuxLauncher.WinePrefixFor(null) == null, "null path");
            });

            T.Run("NoPlanReasons lists the missing pieces in English and Malay", () =>
            {
                string ms = Loc.Language;
                try
                {
                    Loc.SetLanguage(Loc.Malay);
                    string reasons = LinuxLauncher.NoPlanReasons(LinuxGameCatalog.Find("genshin"), Game("genshin"), new LinuxLaunchContext());
                    T.Contains("Steam tidak dijumpai", reasons);
                    T.Contains("Wine/Proton tidak dijumpai", reasons);

                    Loc.SetLanguage(Loc.English);
                    string english = LinuxLauncher.NoPlanReasons(LinuxGameCatalog.Find("genshin"), Game("genshin"), new LinuxLaunchContext());
                    T.Contains("Steam was not found", english);
                    T.Contains("Wine/Proton not found", english);
                }
                finally
                {
                    Loc.SetLanguage(ms);
                }
            });

            T.Section("LinuxLauncher / context + execution");

            T.Run("FindInPath finds helpers in the given search directories", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    string bin = tmp.Sub("bin");
                    Directory.CreateDirectory(bin);
                    File.WriteAllText(Path.Combine(bin, "steam"), "#!/bin/sh\n");
                    string found = LinuxLaunchContext.FindInPath("steam", new[] { tmp.Sub("missing"), bin });
                    T.Eq(Path.Combine(bin, "steam"), found);
                    T.True(LinuxLaunchContext.FindInPath("flatpak", new[] { bin }) == null, "flatpak not found");
                    T.True(LinuxLaunchContext.FindInPath("steam", new[] { (string)null, "" }) == null, "empty dirs ignored");
                }
            });

            T.Run("Detect picks steam + wine, or wine64, or flatpak Steam, or nothing", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    string bin = tmp.Sub("bin");
                    Directory.CreateDirectory(bin);
                    string home = tmp.Sub("home");
                    Directory.CreateDirectory(home);
                    LinuxEnvironment env = new LinuxEnvironment { HomeDir = home, ConfigDir = tmp.Sub("cfg") };

                    LinuxLaunchContext none = LinuxLaunchContext.Detect(env, new[] { bin });
                    T.False(none.HasSteam || none.HasWine, "nothing installed");

                    File.WriteAllText(Path.Combine(bin, "steam"), "x");
                    File.WriteAllText(Path.Combine(bin, "wine64"), "x");
                    LinuxLaunchContext basic = LinuxLaunchContext.Detect(env, new[] { bin });
                    T.Eq("steam", basic.SteamCommand);
                    T.Eq("wine64", basic.WineCommand);
                    T.False(basic.IsPreview, "real detection");

                    File.Delete(Path.Combine(bin, "steam"));
                    File.WriteAllText(Path.Combine(bin, "flatpak"), "x");
                    LinuxLaunchContext noFlatpakApp = LinuxLaunchContext.Detect(env, new[] { bin });
                    T.False(noFlatpakApp.HasSteam, "steam not installed as native or flatpak");

                    Directory.CreateDirectory(Path.Combine(home, ".var", "app", "com.valvesoftware.Steam"));
                    LinuxLaunchContext flatpak = LinuxLaunchContext.Detect(env, new[] { bin });
                    T.Eq("flatpak run com.valvesoftware.Steam", flatpak.SteamCommand);
                    T.Eq("wine64", flatpak.WineCommand);
                }
            });

            T.Run("Preview context pretends Steam and Wine exist", () =>
            {
                LinuxEnvironment env = LinuxEnvironment.CreateDefault();
                env.IsPreview = true;
                LinuxLaunchContext ctx = LinuxLaunchContext.Detect(env, new[] { "/definitely/not/here" });
                T.True(ctx.IsPreview, "preview");
                T.Eq("steam", ctx.SteamCommand);
                T.Eq("wine", ctx.WineCommand);
            });

            T.Run("Launch never runs commands on Windows preview and reports the plan command", () =>
            {
                LaunchPlan plan = LinuxLauncher.BuildPrimary(LinuxGameCatalog.Find("genshin"), Game("genshin"), Both(), true, null);
                LaunchOutcome outcome = LinuxLauncher.Launch(plan, null);
                T.False(outcome.Started, "not started in preview");
                T.True(outcome.PreviewSkipped, "preview skipped");
                T.Eq(plan.Command, outcome.Command);
                T.True(outcome.Error == null, "no error");

                LaunchOutcome empty = LinuxLauncher.Launch(new LaunchPlan(), null);
                T.False(empty.Started, "empty plan not started");
                T.True(!string.IsNullOrEmpty(empty.Error), "error message for empty plan");
            });

            T.Run("OpenFolder rejects a missing folder without launching anything", () =>
            {
                string error;
                T.False(LinuxLauncher.OpenFolder("/definitely/not/here", out error), "missing folder");
                T.Eq("/definitely/not/here", error);
                using (TempDir tmp = new TempDir())
                {
                    T.True(LinuxLauncher.OpenFolder(tmp.Path, out error), "existing folder (no-op in preview)");
                    T.True(error == null, "no error");
                }
            });
        }
    }
}
