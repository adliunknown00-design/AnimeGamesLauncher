using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace AnimeGamesLauncher.Linux
{
    public partial class App : Application
    {
        public override void Initialize()
        {
            AvaloniaXamlLoader.Load(this);
        }

        public override void OnFrameworkInitializationCompleted()
        {
            Dispatcher.UIThread.UnhandledException += (sender, e) =>
            {
                // Never let a UI slip take the whole launcher down without a word.
                e.Handled = true;
                try
                {
                    MainWindow window = (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow as MainWindow;
                    if (window != null)
                    {
                        window.ReportUnexpectedError(e.Exception);
                    }
                }
                catch { }
            };
            TaskScheduler.UnobservedTaskException += (sender, e) => { e.SetObserved(); };

            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.MainWindow = new MainWindow();
            }
            base.OnFrameworkInitializationCompleted();
        }
    }
}
