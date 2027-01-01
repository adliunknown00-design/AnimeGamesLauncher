using System;
using AnimeGamesLauncher.Core;
using Avalonia;

namespace AnimeGamesLauncher.Linux
{
    internal static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            // Load the saved interface language and settings location before the window is built.
            LinuxEnvironment env = LinuxEnvironment.CreateDefault();
            try { Loc.SetLanguage(new LinuxSettings(env).LoadLanguage()); }
            catch { Loc.SetLanguage(Loc.Malay); }
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }

        public static AppBuilder BuildAvaloniaApp()
        {
            AppBuilder builder = AppBuilder.Configure<App>()
                .UsePlatformDetect()
                .WithInterFont()
                .LogToTrace();
            if (OperatingSystem.IsLinux())
            {
                // Match the .desktop file and icon name so docks/task switchers group the window.
                builder.With(new X11PlatformOptions { WmClass = "anime-games-launcher" });
            }
            return builder;
        }
    }
}
