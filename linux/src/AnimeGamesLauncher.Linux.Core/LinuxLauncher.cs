using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace AnimeGamesLauncher.Core
{
    public enum LaunchKind
    {
        None,
        Custom,
        Steam,
        WineLauncher,
        WineExe
    }

    /// <summary>One resolved way to launch a game (a shell command plus a human readable summary).</summary>
    public sealed class LaunchPlan
    {
        public LaunchKind Kind { get; set; }
        public string Command { get; set; }
        public string Summary { get; set; }
        public string WorkingDirectory { get; set; }
        public string ExePath { get; set; }
        public string Folder { get; set; }

        public bool IsNone { get { return Kind == LaunchKind.None; } }

        public bool SameCommand(LaunchPlan other)
        {
            if (other == null || IsNone || other.IsNone) return false;
            return string.Equals(Command, other.Command, StringComparison.Ordinal);
        }
    }

    /// <summary>Which helpers are available on this machine (Steam, Wine).</summary>
    public sealed class LinuxLaunchContext
    {
        /// <summary>"steam" or "flatpak run com.valvesoftware.Steam"; null when Steam is unavailable.</summary>
        public string SteamCommand { get; set; }
        /// <summary>"wine" or "wine64"; null when Wine is unavailable.</summary>
        public string WineCommand { get; set; }
        public bool IsPreview { get; set; }

        public bool HasSteam { get { return !string.IsNullOrEmpty(SteamCommand); } }
        public bool HasWine { get { return !string.IsNullOrEmpty(WineCommand); } }

        public static LinuxLaunchContext Detect(LinuxEnvironment env, IEnumerable<string> searchPaths = null)
        {
            LinuxLaunchContext ctx = new LinuxLaunchContext();
            if (env != null && env.IsPreview)
            {
                // The Windows preview has no Steam or Wine; pretend both exist so the UI shows real plans.
                ctx.IsPreview = true;
                ctx.SteamCommand = "steam";
                ctx.WineCommand = "wine";
                return ctx;
            }
            ctx.IsPreview = false;
            bool steam = FindInPath("steam", searchPaths) != null;
            if (steam)
            {
                ctx.SteamCommand = "steam";
            }
            else if (FindInPath("flatpak", searchPaths) != null && env != null &&
                     Directory.Exists(Path.Combine(env.HomeDir, ".var", "app", "com.valvesoftware.Steam")))
            {
                ctx.SteamCommand = "flatpak run com.valvesoftware.Steam";
            }
            if (FindInPath("wine", searchPaths) != null) ctx.WineCommand = "wine";
            else if (FindInPath("wine64", searchPaths) != null) ctx.WineCommand = "wine64";
            return ctx;
        }

        public static string FindInPath(string name, IEnumerable<string> searchPaths = null)
        {
            IEnumerable<string> dirs = searchPaths;
            if (dirs == null)
            {
                string pathEnv = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
                dirs = pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
            }
            foreach (string dir in dirs)
            {
                try
                {
                    string candidate = Path.Combine(dir.Trim(), name);
                    if (File.Exists(candidate)) return candidate;
                }
                catch { }
            }
            return null;
        }
    }

    public sealed class LaunchOutcome
    {
        public bool Started { get; set; }
        public bool PreviewSkipped { get; set; }
        public int Pid { get; set; }
        public string Error { get; set; }
        public string Command { get; set; }
    }

    /// <summary>
    /// Builds and runs launch commands for the Linux edition.
    /// Automatic order: custom command → Steam (app id from Steam libraries) → Wine + official launcher → Wine + game exe.
    /// </summary>
    public static class LinuxLauncher
    {
        public const string PlaceholderFolder = "%folder%";
        public const string PlaceholderExe = "%exe%";
        public const string PlaceholderLauncher = "%launcher%";

        private static LaunchPlan NonePlan()
        {
            return new LaunchPlan { Kind = LaunchKind.None, Summary = string.Empty };
        }

        private static bool Exists(DetectedGame game, string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (game != null && game.IsPreview) return true;
            return File.Exists(path);
        }

        /// <summary>Plan for the main button.</summary>
        public static LaunchPlan BuildPrimary(GameDefinition def, DetectedGame game, LinuxLaunchContext ctx, bool launcherMode, string customCommand)
        {
            if (game == null || !game.IsInstalled) return NonePlan();
            if (!string.IsNullOrWhiteSpace(customCommand))
            {
                LaunchPlan custom = new LaunchPlan();
                custom.Kind = LaunchKind.Custom;
                custom.Command = SubstituteCustom(customCommand.Trim(), game);
                custom.Summary = customCommand.Trim();
                custom.Folder = game.InstallPath;
                custom.WorkingDirectory = game.InstallPath;
                custom.ExePath = game.ExePath;
                return custom;
            }
            return launcherMode ? BuildLauncherPlan(game, ctx) : BuildDirectPlan(game, ctx);
        }

        /// <summary>Automatic plan ignoring the custom command (used by the command dialog).</summary>
        public static LaunchPlan BuildAutomatic(GameDefinition def, DetectedGame game, LinuxLaunchContext ctx, bool launcherMode)
        {
            if (game == null || !game.IsInstalled) return NonePlan();
            return launcherMode ? BuildLauncherPlan(game, ctx) : BuildDirectPlan(game, ctx);
        }

        /// <summary>Plan for the small secondary button (direct play in wrapper mode, launcher in direct mode).</summary>
        public static LaunchPlan BuildSecondary(GameDefinition def, DetectedGame game, LinuxLaunchContext ctx, bool launcherMode, string customCommand, LaunchPlan primary)
        {
            if (game == null || !game.IsInstalled || primary == null || primary.IsNone) return NonePlan();
            if (!string.IsNullOrWhiteSpace(customCommand))
            {
                LaunchPlan auto = launcherMode ? BuildLauncherPlan(game, ctx) : BuildDirectPlan(game, ctx);
                return auto.SameCommand(primary) ? NonePlan() : auto;
            }
            if (launcherMode)
            {
                LaunchPlan direct = BuildDirectPlan(game, ctx);
                return direct.SameCommand(primary) ? NonePlan() : direct;
            }
            LaunchPlan launcher = BuildLauncherPlan(game, ctx);
            return launcher.SameCommand(primary) ? NonePlan() : launcher;
        }

        private static LaunchPlan BuildLauncherPlan(DetectedGame game, LinuxLaunchContext ctx)
        {
            if (ctx == null) return NonePlan();
            if (ctx.HasSteam && !string.IsNullOrEmpty(game.SteamAppId))
            {
                return SteamPlan(ctx, game.SteamAppId, Loc.Format("Lx_Command_AutoSteam", game.SteamAppId), game);
            }
            if (ctx.HasWine)
            {
                if (Exists(game, game.LauncherPath))
                {
                    return WinePlan(LaunchKind.WineLauncher, game.LauncherPath, ctx, game, Loc.Format("Lx_Command_AutoLauncherWine", LinuxPath.GetFileName(game.LauncherPath)));
                }
                if (Exists(game, game.ExePath))
                {
                    return WinePlan(LaunchKind.WineExe, game.ExePath, ctx, game, Loc.Format("Lx_Command_AutoWine", LinuxPath.GetFileName(game.ExePath)));
                }
            }
            return NonePlan();
        }

        private static LaunchPlan BuildDirectPlan(DetectedGame game, LinuxLaunchContext ctx)
        {
            if (ctx == null) return NonePlan();
            if (ctx.HasSteam && !string.IsNullOrEmpty(game.SteamAppId))
            {
                // On Linux Steam runs the game itself through Proton; this is the direct option for Steam games.
                return SteamPlan(ctx, game.SteamAppId, Loc.Format("Lx_Command_AutoSteamDirect", game.SteamAppId), game);
            }
            if (ctx.HasWine && Exists(game, game.ExePath))
            {
                return WinePlan(LaunchKind.WineExe, game.ExePath, ctx, game, Loc.Format("Lx_Command_AutoWine", LinuxPath.GetFileName(game.ExePath)));
            }
            return NonePlan();
        }

        private static LaunchPlan SteamPlan(LinuxLaunchContext ctx, string appId, string summary, DetectedGame game)
        {
            LaunchPlan plan = new LaunchPlan();
            plan.Kind = LaunchKind.Steam;
            plan.Command = ctx.SteamCommand + " steam://rungameid/" + appId;
            plan.Summary = summary;
            plan.Folder = game.InstallPath;
            plan.ExePath = game.ExePath;
            return plan;
        }

        private static LaunchPlan WinePlan(LaunchKind kind, string exePath, LinuxLaunchContext ctx, DetectedGame game, string summary)
        {
            LaunchPlan plan = new LaunchPlan();
            plan.Kind = kind;
            plan.ExePath = exePath;
            plan.Folder = game.InstallPath;
            plan.WorkingDirectory = LinuxPath.GetDirectoryName(exePath);
            string prefix = WinePrefixFor(exePath);
            string command = ctx.WineCommand + " " + LinuxPath.QuoteShell(exePath);
            if (!string.IsNullOrEmpty(prefix)) command = "env WINEPREFIX=" + LinuxPath.QuoteShell(prefix) + " " + command;
            plan.Command = command;
            plan.Summary = summary;
            return plan;
        }

        /// <summary>Wine prefix that owns a Windows executable (".../drive_c/Program Files/..." → "...").</summary>
        public static string WinePrefixFor(string exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return null;
            string normalized = exePath.Replace('\\', '/');
            int idx = normalized.IndexOf("/drive_c/", StringComparison.Ordinal);
            if (idx > 0) return normalized.Substring(0, idx);
            return null;
        }

        /// <summary>Fills %folder%, %exe% and %launcher% with shell-quoted paths.</summary>
        public static string SubstituteCustom(string command, DetectedGame game)
        {
            if (string.IsNullOrEmpty(command)) return command;
            string text = ReplacePlaceholder(command, PlaceholderFolder, game != null ? game.InstallPath : null);
            text = ReplacePlaceholder(text, PlaceholderExe, game != null ? game.ExePath : null);
            text = ReplacePlaceholder(text, PlaceholderLauncher, game != null ? game.LauncherPath : null);
            return text;
        }

        private static string ReplacePlaceholder(string text, string token, string value)
        {
            string quoted = LinuxPath.QuoteShell(value ?? string.Empty);
            return text.Replace("\"" + token + "\"", quoted).Replace(token, quoted);
        }

        /// <summary>Why no automatic plan exists, one reason per line.</summary>
        public static string NoPlanReasons(GameDefinition def, DetectedGame game, LinuxLaunchContext ctx)
        {
            List<string> reasons = new List<string>();
            if (ctx == null || !ctx.HasSteam) reasons.Add(Loc.Get("Lx_Reason_NoSteam"));
            if (game != null && game.IsInstalled && string.IsNullOrEmpty(game.SteamAppId) && (ctx == null || !ctx.HasWine)) reasons.Add(Loc.Get("Lx_Reason_NoWine"));
            else if (ctx == null || !ctx.HasWine) reasons.Add(Loc.Get("Lx_Reason_NoWine"));
            if (game != null && game.IsInstalled)
            {
                if (string.IsNullOrEmpty(game.ExePath)) reasons.Add(Loc.Get("Lx_Reason_NoExe"));
                if (string.IsNullOrEmpty(game.LauncherPath)) reasons.Add(Loc.Get("Lx_Reason_NoLauncher"));
            }
            return string.Join("\n", reasons);
        }

        /// <summary>Runs the plan's shell command in the background.</summary>
        public static LaunchOutcome Launch(LaunchPlan plan, string workingDirectory)
        {
            LaunchOutcome outcome = new LaunchOutcome();
            outcome.Command = plan != null ? plan.Command : null;
            if (plan == null || plan.IsNone || string.IsNullOrWhiteSpace(plan.Command))
            {
                outcome.Error = Loc.Get("Lx_Reason_NoExe");
                return outcome;
            }
            if (!OperatingSystem.IsLinux())
            {
                // Windows preview / tests: never run a Linux shell command.
                outcome.PreviewSkipped = true;
                return outcome;
            }
            try
            {
                string cwd = workingDirectory;
                if (string.IsNullOrEmpty(cwd) || !Directory.Exists(cwd)) cwd = plan.WorkingDirectory;
                if (string.IsNullOrEmpty(cwd) || !Directory.Exists(cwd)) cwd = plan.Folder;
                if (string.IsNullOrEmpty(cwd) || !Directory.Exists(cwd)) cwd = "/";

                ProcessStartInfo info = new ProcessStartInfo("/bin/sh");
                info.ArgumentList.Add("-c");
                info.ArgumentList.Add(plan.Command);
                info.UseShellExecute = false;
                info.WorkingDirectory = cwd;
                using (Process process = Process.Start(info))
                {
                    if (process != null)
                    {
                        try { outcome.Pid = process.Id; } catch { }
                    }
                }
                outcome.Started = true;
                return outcome;
            }
            catch (Exception ex)
            {
                outcome.Error = ex.Message;
                return outcome;
            }
        }

        /// <summary>Opens a folder in the desktop file manager (xdg-open).</summary>
        public static bool OpenFolder(string path, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            {
                error = path;
                return false;
            }
            if (!OperatingSystem.IsLinux()) return true; // preview / tests
            try
            {
                ProcessStartInfo info = new ProcessStartInfo("xdg-open");
                info.ArgumentList.Add(path);
                info.UseShellExecute = false;
                using (Process process = Process.Start(info)) { }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }
    }
}
