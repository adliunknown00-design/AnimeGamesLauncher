using System;
using System.Windows;
using System.Windows.Threading;

namespace AnimeGamesLauncher
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            // Load the saved interface language (Bahasa Melayu by default, English when chosen) before the window is built.
            AnimeGamesLauncher.Core.Loc.SetLanguage(AnimeGamesLauncher.Core.LauncherSettings.LoadLanguage());
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            base.OnStartup(e);
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            MessageBox.Show(
                AnimeGamesLauncher.Core.Loc.Format("Msg_UnexpectedError", e.Exception.Message),
                "Anime Games Launcher",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            e.Handled = true;
        }
    }
}
