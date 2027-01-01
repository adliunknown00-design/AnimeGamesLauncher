using System;
using System.Text;
using AnimeGamesLauncher.Core;

namespace AnimeGamesLauncher.Linux.Core.Tests
{
    /// <summary>
    /// Console test runner for the Linux Core library. Runs on Windows (.NET 8) and on Linux:
    ///   dotnet run --project linux/tests/AnimeGamesLauncher.Linux.Core.Tests -c Release
    /// Exit code 0 when everything passes, 1 otherwise.
    /// </summary>
    internal static class Program
    {
        private static int Main(string[] args)
        {
            try { Console.OutputEncoding = new UTF8Encoding(false); } catch { }
            Loc.SetLanguage(Loc.Malay);
            Console.WriteLine("Anime Games Launcher - Linux Core tests (.NET " + Environment.Version + ", " + (OperatingSystem.IsLinux() ? "Linux" : OperatingSystem.IsWindows() ? "Windows preview mode" : "other") + ")");

            PathAndSettingsTests.Run();
            DriveTests.Run();
            ScannerAndCatalogTests.Run();
            MoveTests.Run();
            LauncherTests.Run();

            Console.WriteLine();
            Console.WriteLine("Passed: " + T.Passed + "   Failed: " + T.Failed);
            return T.Failed == 0 ? 0 : 1;
        }
    }
}
