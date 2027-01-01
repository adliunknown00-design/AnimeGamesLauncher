using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AnimeGamesLauncher.Core;
using AnimeGamesLauncher.UI;
using WinForms = System.Windows.Forms;

namespace AnimeGamesLauncher
{
    public partial class MainWindow : Window
    {
        private enum ResultKind { Success, Cancelled, Error }

        private sealed class MoveStep
        {
            public GameCardItem Game;
            public string SourcePath;
            public string DestinationPath;
            public string DestRoot;
            public bool IsEviction;
        }

        private sealed class CompletedStep
        {
            public MoveStep Step;
            public MoveResult Result;
        }

        private static readonly SolidColorBrush InfoBg = MakeBrush(18, 32, 58);
        private static readonly SolidColorBrush InfoBorder = MakeBrush(36, 59, 102);
        private static readonly SolidColorBrush InfoText = MakeBrush(198, 216, 255);
        private static readonly SolidColorBrush InfoIcon = MakeBrush(157, 187, 255);
        private static readonly SolidColorBrush OkBg = MakeBrush(17, 41, 31);
        private static readonly SolidColorBrush OkBorder = MakeBrush(34, 83, 64);
        private static readonly SolidColorBrush OkText = MakeBrush(201, 245, 225);
        private static readonly SolidColorBrush OkIcon = MakeBrush(92, 230, 174);
        private static readonly SolidColorBrush WarnBg = MakeBrush(42, 27, 38);
        private static readonly SolidColorBrush WarnBorder = MakeBrush(90, 52, 64);
        private static readonly SolidColorBrush WarnText = MakeBrush(255, 217, 176);
        private static readonly SolidColorBrush WarnIcon = MakeBrush(255, 190, 92);
        private static readonly SolidColorBrush ErrorIcon = MakeBrush(255, 142, 151);
        private static readonly SolidColorBrush CancelIcon = MakeBrush(255, 198, 110);

        private readonly GameMoveService _moveService = new GameMoveService();
        private readonly ObservableCollection<GameCardItem> _gameCards = new ObservableCollection<GameCardItem>();
        private readonly ObservableCollection<DriveSummaryItem> _driveSummaries = new ObservableCollection<DriveSummaryItem>();
        private readonly List<DriveEntry> _drives = new List<DriveEntry>();
        private Dictionary<string, string> _customPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private bool _junctionPreference = true;
        private bool _updatingJunction;
        private bool _launcherMode = true;
        private bool _updatingLauncherMode;
        private bool _updatingLanguage;

        private CancellationTokenSource _scanCts;
        private bool _checkingRunning;
        private DispatcherTimer _runningTimer;

        // Launch sessions: minimize while the official launcher / game runs, return when it closes.
        private readonly HashSet<Guid> _launchSessions = new HashSet<Guid>();
        private readonly CancellationTokenSource _lifetimeCts = new CancellationTokenSource();
        private bool _minimizedForSession;
        private WindowState _stateBeforeLaunch = WindowState.Normal;

        // Background artwork (ZZZ / Honkai: Star Rail crossfade)
        private DispatcherTimer _backgroundTimer;
        private bool _backgroundShowingStarRail;

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        // Move dialog state
        private GameCardItem _moveGame;
        private List<DriveEntry> _dialogDrives = new List<DriveEntry>();
        private List<TargetDriveItem> _targetItems = new List<TargetDriveItem>();
        private DriveEntry _moveTarget;
        private bool _buildingTargets;
        private List<EvictionItem> _evictions = new List<EvictionItem>();
        private bool _buildingEvictions;

        // Move execution state
        private CancellationTokenSource _moveCts;
        private bool _isMoving;
        private bool _allowClose;
        private bool _closeAfterCancel;
        private int _currentStepId;
        private readonly List<CompletedStep> _completedSteps = new List<CompletedStep>();

        // Result overlay state
        private ResultKind _resultKind;
        private string _lastDestination;

        public MainWindow()
        {
            InitializeComponent();
            foreach (GameDefinition definition in GameCatalog.Games)
            {
                _gameCards.Add(new GameCardItem(definition));
            }
            GamesList.ItemsSource = _gameCards;
            DrivesStrip.ItemsSource = _driveSummaries;
        }

        private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private static bool SameRoot(string a, string b)
        {
            if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;
            return string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
        }

        private List<DriveEntry> SafeGetDrives()
        {
            try { return DriveService.GetDrives(); }
            catch { return new List<DriveEntry>(); }
        }

        // ==================================================================
        // Startup, scanning and library refresh
        // ==================================================================

        private async void Window_Loaded(object sender, RoutedEventArgs e)
        {
            _junctionPreference = LauncherSettings.LoadJunctionPreference();
            _launcherMode = LauncherSettings.LoadLauncherMode();
            ApplyLauncherModeToCards();
            SyncLanguageSelector();
            _runningTimer = new DispatcherTimer();
            _runningTimer.Interval = TimeSpan.FromSeconds(3);
            _runningTimer.Tick += RunningTimer_Tick;
            _runningTimer.Start();
            _backgroundTimer = new DispatcherTimer();
            _backgroundTimer.Interval = TimeSpan.FromSeconds(14);
            _backgroundTimer.Tick += BackgroundTimer_Tick;
            _backgroundTimer.Start();
            await RescanAsync(true);
        }

        private void BackgroundTimer_Tick(object sender, EventArgs e)
        {
            // BgImageZzz stays underneath; the Star Rail layer fades in and out on top of it.
            _backgroundShowingStarRail = !_backgroundShowingStarRail;
            DoubleAnimation fade = new DoubleAnimation(_backgroundShowingStarRail ? 1.0 : 0.0, TimeSpan.FromMilliseconds(1400));
            fade.EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut };
            BgImageStarRail.BeginAnimation(UIElement.OpacityProperty, fade);
        }

        private void CancelScan()
        {
            if (_scanCts == null) return;
            try { _scanCts.Cancel(); } catch { }
            _scanCts = null;
        }

        private async Task RescanAsync(bool recomputeSizes)
        {
            CancelScan();
            CancellationTokenSource cts = new CancellationTokenSource();
            _scanCts = cts;
            CancellationToken token = cts.Token;

            List<DriveEntry> drives;
            try { drives = await Task.Run(() => DriveService.GetDrives()); }
            catch { drives = new List<DriveEntry>(); }
            if (token.IsCancellationRequested) return;

            _drives.Clear();
            _drives.AddRange(drives);
            if (recomputeSizes)
            {
                foreach (GameCardItem card in _gameCards) card.ResetSize();
            }

            _customPaths = LauncherSettings.LoadCustomPaths();
            List<GameCardItem> snapshot = _gameCards.ToList();
            Dictionary<string, string> customCopy = new Dictionary<string, string>(_customPaths, StringComparer.OrdinalIgnoreCase);

            Dictionary<string, DetectedGame> detected = null;
            try
            {
                detected = await Task.Run(() =>
                {
                    Dictionary<string, DetectedGame> map = new Dictionary<string, DetectedGame>(StringComparer.OrdinalIgnoreCase);
                    foreach (GameCardItem card in snapshot)
                    {
                        string custom;
                        customCopy.TryGetValue(card.Id, out custom);
                        map[card.Id] = GameCatalog.Detect(card.Definition, drives, custom);
                    }
                    return map;
                }, token);
            }
            catch (OperationCanceledException) { return; }
            if (token.IsCancellationRequested) return;

            foreach (GameCardItem card in snapshot)
            {
                DetectedGame d;
                if (detected.TryGetValue(card.Id, out d)) card.ApplyDetection(d);
            }
            UpdateDriveStrip();

            await RefreshRunningStatesAsync();
            if (token.IsCancellationRequested) return;

            // Count folder sizes one at a time in the background; the cards update as each finishes.
            foreach (GameCardItem card in snapshot)
            {
                if (token.IsCancellationRequested) return;
                if (!card.IsInstalled || card.SizeKnown) continue;
                string path = card.InstallPath;
                long bytes;
                try { bytes = await Task.Run(() => FolderScanner.Scan(path).TotalBytes, token); }
                catch (OperationCanceledException) { return; }
                catch { continue; }
                if (token.IsCancellationRequested) return;
                if (card.IsInstalled && string.Equals(card.InstallPath, path, StringComparison.OrdinalIgnoreCase))
                {
                    card.ApplySize(bytes);
                    UpdateDriveStrip();
                    if (MoveOverlay.Visibility == Visibility.Visible && _moveGame != null && !_isMoving)
                    {
                        RebuildEvictions(true);
                    }
                }
            }
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isMoving || MoveOverlay.Visibility == Visibility.Visible) return;
            RefreshButton.IsEnabled = false;
            try { await RescanAsync(true); }
            finally { RefreshButton.IsEnabled = true; }
        }

        private void UpdateDriveStrip()
        {
            _driveSummaries.Clear();
            long maxFree = -1;
            foreach (DriveEntry drive in _drives)
            {
                if (!drive.IsNetwork && drive.FreeBytes > maxFree) maxFree = drive.FreeBytes;
            }
            bool badgeGiven = false;
            foreach (DriveEntry drive in _drives)
            {
                int count = 0;
                long bytes = 0;
                foreach (GameCardItem card in _gameCards)
                {
                    if (!card.IsInstalled) continue;
                    if (!SameRoot(card.DriveRoot, drive.RootPath)) continue;
                    count++;
                    if (card.SizeKnown) bytes += card.SizeBytes;
                }
                bool most = !drive.IsNetwork && !badgeGiven && maxFree > 0 && drive.FreeBytes == maxFree;
                if (most) badgeGiven = true;
                _driveSummaries.Add(new DriveSummaryItem(drive, most, count, bytes));
            }
            UpdateHeaderStats();
        }

        private void UpdateHeaderStats()
        {
            int installed = _gameCards.Count(c => c.IsInstalled);
            int total = _gameCards.Count;
            long free = 0;
            foreach (DriveEntry drive in _drives)
            {
                if (!drive.IsNetwork) free += drive.FreeBytes;
            }
            long libraryBytes = 0;
            bool allKnown = true;
            foreach (GameCardItem card in _gameCards)
            {
                if (!card.IsInstalled) continue;
                if (card.SizeKnown) libraryBytes += card.SizeBytes;
                else allKnown = false;
            }
            HeaderStatsText.Text = Loc.Format("Header_StatsDrives", _drives.Count, PathUtil.FormatBytes(free));
            string library = Loc.Format("Library_StatsInstalled", installed, total);
            if (installed > 0) library += "  \u00b7  " + PathUtil.FormatBytes(libraryBytes) + (allKnown ? string.Empty : "+");
            LibraryStatsText.Text = library;
        }

        // ==================================================================
        // Interface language (Bahasa Melayu / English)
        // ==================================================================

        private void SyncLanguageSelector()
        {
            _updatingLanguage = true;
            try
            {
                LanguageComboBox.SelectedIndex = Loc.IsEnglish ? 1 : 0;
            }
            finally
            {
                _updatingLanguage = false;
            }
        }

        private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_updatingLanguage) return;
            ComboBoxItem item = LanguageComboBox.SelectedItem as ComboBoxItem;
            if (item == null) return;
            string next = Loc.Normalize(item.Tag as string);
            if (next == Loc.Language) return;
            Loc.SetLanguage(next);
            try { LauncherSettings.SaveLanguage(next); }
            catch { }
            RefreshLocalizedUi();
        }

        private void RefreshLocalizedUi()
        {
            _drives.Clear();
            _drives.AddRange(SafeGetDrives());
            foreach (GameCardItem card in _gameCards) card.RefreshLanguage();
            UpdateDriveStrip();

            if (MoveOverlay.Visibility == Visibility.Visible && _moveGame != null && !_isMoving)
            {
                _dialogDrives = SafeGetDrives();
                MoveTitleText.Text = Loc.Format("Move_Title", _moveGame.Title);
                MoveSubtitleText.Text = Loc.Get("Move_Subtitle");
                if (_moveGame.LinkPaths.Count > 0)
                {
                    MoveSourceLink.Text = Loc.Format("Move_ExistingJunctions", string.Join("  \u00b7  ", _moveGame.LinkPaths));
                }
                foreach (TargetDriveItem target in _targetItems) target.RefreshLanguage();
                UpdateJunctionAvailability();
                RebuildEvictions(true);
            }
        }

        // ==================================================================
        // Running game detection
        // ==================================================================

        private async void RunningTimer_Tick(object sender, EventArgs e)
        {
            if (_isMoving) return;
            await RefreshRunningStatesAsync();
            if (!_isMoving && MoveOverlay.Visibility == Visibility.Visible && _moveGame != null)
            {
                UpdatePlanUi();
            }
        }

        private async Task RefreshRunningStatesAsync()
        {
            if (_checkingRunning) return;
            _checkingRunning = true;
            try
            {
                List<GameCardItem> installed = _gameCards.Where(c => c.IsInstalled && !string.IsNullOrEmpty(c.InstallPath)).ToList();
                List<string> roots = new List<string>();
                foreach (GameCardItem card in installed)
                {
                    if (!roots.Contains(card.InstallPath, StringComparer.OrdinalIgnoreCase)) roots.Add(card.InstallPath);
                    // A game may have been started through an older junction path; check those too.
                    foreach (string link in card.LinkPaths)
                    {
                        if (!string.IsNullOrWhiteSpace(link) && !roots.Contains(link, StringComparer.OrdinalIgnoreCase)) roots.Add(link);
                    }
                }
                HashSet<string> running = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                if (roots.Count > 0)
                {
                    running = await Task.Run(() => FindRunningRoots(roots));
                }
                foreach (GameCardItem card in _gameCards)
                {
                    bool active = false;
                    if (card.IsInstalled && card.InstallPath != null)
                    {
                        if (running.Contains(card.InstallPath)) active = true;
                        else
                        {
                            foreach (string link in card.LinkPaths)
                            {
                                if (!string.IsNullOrWhiteSpace(link) && running.Contains(link)) { active = true; break; }
                            }
                        }
                    }
                    card.SetRunning(active);
                }
            }
            finally
            {
                _checkingRunning = false;
            }
        }

        private static HashSet<string> FindRunningRoots(List<string> roots)
        {
            HashSet<string> result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Process[] processes;
            try { processes = Process.GetProcesses(); }
            catch { return result; }
            foreach (Process process in processes)
            {
                try
                {
                    string exe = null;
                    try { exe = process.MainModule.FileName; }
                    catch { }
                    if (string.IsNullOrEmpty(exe)) continue;
                    foreach (string root in roots)
                    {
                        if (PathUtil.IsSameOrInside(exe, root)) result.Add(root);
                    }
                }
                catch { }
                finally
                {
                    process.Dispose();
                }
            }
            return result;
        }

        // ==================================================================
        // Card actions: play, launcher, locate folder
        // ==================================================================

        private static GameCardItem CardFromSender(object sender)
        {
            FrameworkElement element = sender as FrameworkElement;
            return element != null ? element.Tag as GameCardItem : null;
        }

        private void ApplyLauncherModeToCards()
        {
            _updatingLauncherMode = true;
            try
            {
                LauncherModeToggle.IsChecked = _launcherMode;
            }
            finally
            {
                _updatingLauncherMode = false;
            }
            foreach (GameCardItem card in _gameCards) card.SetLauncherMode(_launcherMode);
        }

        private void LauncherModeToggle_Changed(object sender, RoutedEventArgs e)
        {
            // Checked/Unchecked (not Click) so the switch also works through UI Automation and the keyboard.
            if (_updatingLauncherMode) return;
            bool value = LauncherModeToggle.IsChecked == true;
            if (value == _launcherMode) return;
            _launcherMode = value;
            LauncherSettings.SaveLauncherMode(_launcherMode);
            foreach (GameCardItem card in _gameCards) card.SetLauncherMode(_launcherMode);
        }

        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            GameCardItem card = CardFromSender(sender);
            if (card == null || _isMoving || card.IsRunning) return;

            // Wrapper mode: the main button opens the official launcher so updates are handled there.
            if (card.UsesLauncher)
            {
                LaunchLauncher(card);
                return;
            }
            LaunchGameDirect(card);
        }

        private void LauncherButton_Click(object sender, RoutedEventArgs e)
        {
            // Ghost button: "Main terus" in wrapper mode, the official launcher in direct mode.
            GameCardItem card = CardFromSender(sender);
            if (card == null || _isMoving || card.IsRunning) return;
            if (card.LauncherMode) LaunchGameDirect(card);
            else LaunchLauncher(card);
        }

        private void LaunchLauncher(GameCardItem card)
        {
            string launcher = card.LauncherPath;
            if (string.IsNullOrEmpty(launcher) || !File.Exists(launcher))
            {
                MessageBox.Show(this,
                    Loc.Format("Msg_LauncherMissing", card.Title),
                    "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            LaunchProcess(launcher, Path.GetDirectoryName(launcher));
        }

        private void LaunchGameDirect(GameCardItem card)
        {
            if (!card.CanPlayDirect)
            {
                if (card.IsInstalled)
                {
                    MessageBox.Show(this,
                        Loc.Format("Msg_ExeMissing", card.Title),
                        "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(this,
                        Loc.Format("Msg_NotInstalled", card.Title),
                        "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                return;
            }
            LaunchProcess(card.ExePath, card.InstallPath);
        }

        private void LaunchProcess(string exePath, string workingDirectory)
        {
            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                MessageBox.Show(this, Loc.Format("Msg_FileMissing", exePath), "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                ProcessStartInfo info = new ProcessStartInfo(exePath);
                info.UseShellExecute = true;
                if (!string.IsNullOrEmpty(workingDirectory) && Directory.Exists(workingDirectory)) info.WorkingDirectory = workingDirectory;
                DateTime startedUtc = DateTime.UtcNow;
                Process started = Process.Start(info);
                if (started == null) return;
                int pid = 0;
                try { pid = started.Id; } catch { }
                started.Dispose();
                if (pid > 0) BeginLaunchSession(pid, startedUtc);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Loc.Format("Msg_CannotOpen", Path.GetFileName(exePath), ex.Message), "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BeginLaunchSession(int rootPid, DateTime startedUtc)
        {
            // Minimize while the launcher/game is open and watch the whole process family (many
            // official launchers start a second exe and exit at once). EndLaunchSession restores
            // this window once every process of the family has closed.
            Guid session = Guid.NewGuid();
            _launchSessions.Add(session);
            if (WindowState != WindowState.Minimized)
            {
                _stateBeforeLaunch = WindowState;
                _minimizedForSession = true;
            }
            else if (!_minimizedForSession)
            {
                _stateBeforeLaunch = WindowState.Normal;
                _minimizedForSession = true;
            }
            WindowState = WindowState.Minimized;

            CancellationToken token = _lifetimeCts.Token;
            Task.Run(() => ProcessFamily.WaitForFamilyExit(rootPid, startedUtc, token)).ContinueWith(task =>
            {
                if (task.IsFaulted || task.IsCanceled || token.IsCancellationRequested) return;
                Dispatcher.BeginInvoke(new Action(() => EndLaunchSession(session)));
            });
        }

        private void EndLaunchSession(Guid session)
        {
            if (!_launchSessions.Remove(session)) return;
            if (_launchSessions.Count > 0) return;
            if (_lifetimeCts.IsCancellationRequested || _allowClose) return;
            if (!_minimizedForSession) return;
            _minimizedForSession = false;
            // If the user already restored the window by hand, leave it where it is.
            if (WindowState != WindowState.Minimized) return;

            WindowState = _stateBeforeLaunch == WindowState.Maximized ? WindowState.Maximized : WindowState.Normal;
            Show();
            BringToFront();
        }

        private void BringToFront()
        {
            // Windows may refuse SetForegroundWindow from a background process; briefly marking the
            // window Topmost reliably brings it back above whatever closed last.
            bool wasTopmost = Topmost;
            Topmost = true;
            Topmost = wasTopmost;
            Activate();
            try
            {
                SetForegroundWindow(new System.Windows.Interop.WindowInteropHelper(this).Handle);
            }
            catch { }
        }

        private async void FindFolderButton_Click(object sender, RoutedEventArgs e)
        {
            GameCardItem card = CardFromSender(sender);
            if (card == null || _isMoving || MoveOverlay.Visibility == Visibility.Visible) return;

            string selected = null;
            using (WinForms.FolderBrowserDialog dialog = new WinForms.FolderBrowserDialog())
            {
                dialog.Description = Loc.Format("FindFolder_Description", card.Title, string.Join(Loc.Get("Common_Or"), card.Definition.MarkerFiles));
                dialog.ShowNewFolderButton = false;
                if (card.IsInstalled && !string.IsNullOrEmpty(card.InstallPath) && Directory.Exists(card.InstallPath))
                {
                    try { dialog.SelectedPath = card.InstallPath; } catch { }
                }
                if (dialog.ShowDialog() == WinForms.DialogResult.OK)
                {
                    selected = dialog.SelectedPath;
                }
            }
            if (string.IsNullOrEmpty(selected)) return;

            string normalized;
            try { normalized = PathUtil.NormalizeDirectory(selected); }
            catch (Exception ex)
            {
                MessageBox.Show(this, Loc.Format("Msg_InvalidFolderPath", ex.Message), "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (PathUtil.IsDriveRoot(normalized))
            {
                MessageBox.Show(this, Loc.Get("Msg_ChooseFolderNotDrive"), "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string real = PathUtil.ResolveFinalPath(normalized);
            string marker;
            if (!GameCatalog.IsValidGameFolder(card.Definition, real, out marker))
            {
                MessageBox.Show(this,
                    Loc.Format("Msg_NotValidGameFolder", card.Title, string.Join(Loc.Get("Common_Or"), card.Definition.MarkerFiles)),
                    "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            LauncherSettings.SaveCustomPath(card.Id, normalized);
            _customPaths[card.Id] = normalized;
            await RescanAsync(false);
        }

        // ==================================================================
        // Move dialog
        // ==================================================================

        private void MoveButton_Click(object sender, RoutedEventArgs e)
        {
            GameCardItem card = CardFromSender(sender);
            if (card == null || _isMoving || !card.CanMove) return;
            if (MoveOverlay.Visibility == Visibility.Visible) return;
            OpenMoveDialog(card);
        }

        private void OpenMoveDialog(GameCardItem card)
        {
            _moveGame = card;
            _moveTarget = null;
            _buildingEvictions = true;
            _evictions = new List<EvictionItem>();
            EvictionList.ItemsSource = null;
            _buildingEvictions = false;
            _dialogDrives = SafeGetDrives();

            MoveTitleText.Text = Loc.Format("Move_Title", card.Title);
            MoveSubtitleText.Text = Loc.Get("Move_Subtitle");
            MoveSourceEmblem.Text = card.Emblem;
            MoveSourceName.Text = card.Title;
            MoveSourcePath.Text = card.InstallPath;
            MoveSourcePath.ToolTip = card.InstallPath;
            MoveSourceSize.Text = card.SizeText;
            MoveSourceTile.Background = card.BannerBrush;
            if (card.LinkPaths.Count > 0)
            {
                MoveSourceLink.Text = Loc.Format("Move_ExistingJunctions", string.Join("  \u00b7  ", card.LinkPaths));
                MoveSourceLink.ToolTip = string.Join("\n", card.LinkPaths);
                MoveSourceLink.Visibility = Visibility.Visible;
            }
            else
            {
                MoveSourceLink.Text = string.Empty;
                MoveSourceLink.Visibility = Visibility.Collapsed;
            }

            _updatingJunction = true;
            try
            {
                MoveJunctionToggle.IsChecked = _junctionPreference;
                MoveJunctionToggle.IsEnabled = true;
            }
            finally
            {
                _updatingJunction = false;
            }

            BuildTargets();
            MoveOverlay.Visibility = Visibility.Visible;
        }

        private void CloseMoveDialog()
        {
            if (_isMoving) return;
            MoveOverlay.Visibility = Visibility.Collapsed;
            _buildingTargets = true;
            _buildingEvictions = true;
            try
            {
                _moveGame = null;
                _moveTarget = null;
                _evictions = new List<EvictionItem>();
                _targetItems = new List<TargetDriveItem>();
                EvictionList.ItemsSource = null;
                TargetDrivesList.ItemsSource = null;
            }
            finally
            {
                _buildingTargets = false;
                _buildingEvictions = false;
            }
        }

        private void MoveCloseButton_Click(object sender, RoutedEventArgs e)
        {
            CloseMoveDialog();
        }

        private void BuildTargets()
        {
            string sourceRoot = _moveGame.DriveRoot;
            long margin = GameMoveService.DefaultMarginBytes;
            _dialogDrives = SafeGetDrives();
            List<DriveEntry> candidates = _dialogDrives.Where(d => !SameRoot(d.RootPath, sourceRoot)).ToList();
            DriveEntry recommended = DriveService.GetRecommendedDrive(_dialogDrives, sourceRoot, _moveGame.SizeBytes, margin);
            DriveEntry chosen = recommended ?? candidates.FirstOrDefault();

            _buildingTargets = true;
            try
            {
                List<TargetDriveItem> items = new List<TargetDriveItem>();
                foreach (DriveEntry drive in candidates)
                {
                    items.Add(new TargetDriveItem(drive, chosen != null && SameRoot(drive.RootPath, chosen.RootPath),
                        recommended != null && SameRoot(drive.RootPath, recommended.RootPath), _moveGame.SizeBytes, margin));
                }
                _targetItems = items;
                TargetDrivesList.ItemsSource = items;
                _moveTarget = chosen;
            }
            finally
            {
                _buildingTargets = false;
            }

            UpdateJunctionAvailability();
            RebuildEvictions(false);
        }

        private void TargetDrive_Checked(object sender, RoutedEventArgs e)
        {
            if (_buildingTargets || _moveGame == null) return;
            RadioButton button = sender as RadioButton;
            TargetDriveItem item = button != null ? button.DataContext as TargetDriveItem : null;
            if (item == null) return;
            if (!item.IsSelected) item.IsSelected = true;
            if (_moveTarget != null && SameRoot(_moveTarget.RootPath, item.RootPath)) return;

            foreach (TargetDriveItem other in _targetItems)
            {
                if (!ReferenceEquals(other, item) && other.IsSelected) other.IsSelected = false;
            }
            _moveTarget = item.Drive;
            UpdateJunctionAvailability();
            RebuildEvictions(true);
        }

        private void UpdateJunctionAvailability()
        {
            bool network = _moveTarget != null && _moveTarget.IsNetwork;
            _updatingJunction = true;
            try
            {
                if (network)
                {
                    MoveJunctionToggle.IsChecked = false;
                    MoveJunctionToggle.IsEnabled = false;
                    MoveJunctionNote.Text = Loc.Get("Move_JunctionNetwork");
                }
                else
                {
                    MoveJunctionToggle.IsEnabled = true;
                    MoveJunctionToggle.IsChecked = _junctionPreference;
                    MoveJunctionNote.Text = Loc.Get("Move_JunctionLocal");
                }
            }
            finally
            {
                _updatingJunction = false;
            }
        }

        private void MoveJunctionToggle_Changed(object sender, RoutedEventArgs e)
        {
            // Checked/Unchecked (not Click) so the switch also works through UI Automation and the keyboard.
            if (_updatingJunction) return;
            bool value = MoveJunctionToggle.IsChecked == true;
            if (value == _junctionPreference) return;
            _junctionPreference = value;
            LauncherSettings.SaveJunctionPreference(_junctionPreference);
            UpdatePlanUi();
        }

        private void Eviction_Changed()
        {
            if (_buildingEvictions || _isMoving) return;
            UpdatePlanUi();
        }

        private void RebuildEvictions(bool keepSelection)
        {
            Dictionary<string, string> previous = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (keepSelection)
            {
                foreach (EvictionItem ev in _evictions)
                {
                    if (ev.IsChecked && ev.SelectedDestination != null) previous[ev.Game.Id] = ev.SelectedDestination.DriveRoot;
                }
            }

            _buildingEvictions = true;
            try
            {
                List<EvictionItem> items = new List<EvictionItem>();
                int onDrive = 0;
                if (_moveTarget != null)
                {
                    string targetRoot = _moveTarget.RootPath;
                    List<DriveEntry> otherDrives = _dialogDrives.Where(d => !SameRoot(d.RootPath, targetRoot)).ToList();
                    foreach (GameCardItem card in _gameCards)
                    {
                        if (ReferenceEquals(card, _moveGame) || !card.IsInstalled) continue;
                        if (!SameRoot(card.DriveRoot, targetRoot)) continue;
                        onDrive++;
                        EvictionItem ev = new EvictionItem(card, card.SizeKnown ? card.SizeBytes : 0, card.SizeKnown, GameMoveService.DefaultMarginBytes, otherDrives);
                        ev.Changed += Eviction_Changed;
                        string chosenRoot;
                        if (card.SizeKnown && previous.TryGetValue(card.Id, out chosenRoot))
                        {
                            DestinationOption match = ev.Destinations.FirstOrDefault(o => SameRoot(o.DriveRoot, chosenRoot)) ?? ev.Destinations.FirstOrDefault();
                            if (match != null)
                            {
                                ev.SelectedDestination = match;
                                ev.IsChecked = true;
                            }
                        }
                        items.Add(ev);
                    }
                }
                _evictions = items;
                EvictionList.ItemsSource = items;

                if (_moveTarget != null && onDrive > 0)
                {
                    EvictionSection.Visibility = Visibility.Visible;
                    EvictionTitle.Text = Loc.Format("Move_EvictionTitle", _moveTarget.Name);
                }
                else
                {
                    EvictionSection.Visibility = Visibility.Collapsed;
                }
            }
            finally
            {
                _buildingEvictions = false;
            }
            UpdatePlanUi();
        }

        private static string SuggestDestination(string targetRoot, string folderName)
        {
            string candidate = Path.Combine(targetRoot, folderName);
            int counter = 2;
            while (Directory.Exists(candidate) || File.Exists(candidate))
            {
                candidate = Path.Combine(targetRoot, folderName + " (" + counter + ")");
                counter++;
            }
            return candidate;
        }

        private List<MoveStep> BuildSteps()
        {
            List<MoveStep> steps = new List<MoveStep>();
            if (_moveGame == null || _moveTarget == null) return steps;

            foreach (EvictionItem ev in _evictions)
            {
                if (!ev.IsChecked || ev.SelectedDestination == null) continue;
                MoveStep step = new MoveStep();
                step.Game = ev.Game;
                step.SourcePath = ev.Game.InstallPath;
                step.DestRoot = ev.SelectedDestination.DriveRoot;
                step.DestinationPath = SuggestDestination(ev.SelectedDestination.DriveRoot, ev.Game.FolderName);
                step.IsEviction = true;
                steps.Add(step);
            }

            MoveStep main = new MoveStep();
            main.Game = _moveGame;
            main.SourcePath = _moveGame.InstallPath;
            main.DestRoot = _moveTarget.RootPath;
            main.DestinationPath = SuggestDestination(_moveTarget.RootPath, _moveGame.FolderName);
            main.IsEviction = false;
            steps.Add(main);
            return steps;
        }

        private void SetSpaceBox(bool warn, bool ok, string glyph, string text)
        {
            if (warn)
            {
                MoveSpaceBox.Background = WarnBg;
                MoveSpaceBox.BorderBrush = WarnBorder;
                MoveSpaceIcon.Foreground = WarnIcon;
                MoveSpaceText.Foreground = WarnText;
            }
            else if (ok)
            {
                MoveSpaceBox.Background = OkBg;
                MoveSpaceBox.BorderBrush = OkBorder;
                MoveSpaceIcon.Foreground = OkIcon;
                MoveSpaceText.Foreground = OkText;
            }
            else
            {
                MoveSpaceBox.Background = InfoBg;
                MoveSpaceBox.BorderBrush = InfoBorder;
                MoveSpaceIcon.Foreground = InfoIcon;
                MoveSpaceText.Foreground = InfoText;
            }
            MoveSpaceIcon.Text = glyph;
            MoveSpaceText.Text = text;
        }

        private void UpdatePlanUi()
        {
            if (_buildingEvictions) return;

            long margin = GameMoveService.DefaultMarginBytes;
            if (_moveGame == null)
            {
                StartMoveButton.IsEnabled = false;
                return;
            }
            if (_moveTarget == null)
            {
                SetSpaceBox(true, false, "\uE7BA", Loc.Format("Move_NoOtherDrive", _moveGame.DriveRoot.TrimEnd('\\')));
                PlanList.ItemsSource = null;
                PlanEstimateText.Text = string.Empty;
                MoveHintText.Text = Loc.Get("Move_NoTarget");
                StartMoveButton.IsEnabled = false;
                return;
            }

            long mainBytes = _moveGame.SizeBytes;
            long need = mainBytes + margin;
            long targetFree = _moveTarget.FreeBytes;
            bool junction = MoveJunctionToggle.IsEnabled && MoveJunctionToggle.IsChecked == true;

            List<MoveStep> steps = BuildSteps();
            long freed = 0;
            int evictCount = 0;
            foreach (MoveStep step in steps)
            {
                if (!step.IsEviction) continue;
                freed += step.Game.SizeBytes;
                evictCount++;
            }

            string problem = null;
            HashSet<string> destinations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MoveStep step in steps)
            {
                if (!destinations.Add(step.DestinationPath))
                {
                    problem = Loc.Format("Move_SameDestination", step.DestinationPath);
                    break;
                }
                if (step.Game.IsRunning)
                {
                    problem = Loc.Format("Move_GameRunning", step.Game.Title);
                    break;
                }
            }
            if (problem == null && evictCount > 0)
            {
                foreach (var group in steps.Where(s => s.IsEviction).GroupBy(s => s.DestRoot, StringComparer.OrdinalIgnoreCase))
                {
                    long total = group.Sum(s => s.Game.SizeBytes + margin);
                    DriveEntry drive = _dialogDrives.FirstOrDefault(d => SameRoot(d.RootPath, group.Key));
                    if (drive != null && total > drive.FreeBytes)
                    {
                        List<string> names = group.Select(s => s.Game.Title).ToList();
                        problem = Loc.Format("Move_EvictionsTooBig", drive.Name, string.Join(Loc.Get("Common_And"), names));
                        break;
                    }
                }
            }

            bool enough = targetFree + freed >= need;
            long baki = targetFree + freed - mainBytes;

            if (enough)
            {
                string text = Loc.Format("Move_Enough", _moveTarget.Name, PathUtil.FormatBytes(targetFree));
                if (evictCount > 0)
                {
                    text += evictCount == 1
                        ? Loc.Format("Move_EnoughFreedOne", PathUtil.FormatBytes(freed))
                        : Loc.Format("Move_EnoughFreedMany", PathUtil.FormatBytes(freed), evictCount);
                }
                text += Loc.Format("Move_Need", PathUtil.FormatBytes(need), PathUtil.FormatBytes(margin));
                text += Loc.Format("Move_Remaining", PathUtil.FormatBytes(baki));
                SetSpaceBox(false, true, "\uE73E", text);
            }
            else
            {
                string text = Loc.Format("Move_NotEnough", _moveTarget.Name, PathUtil.FormatBytes(need),
                                         PathUtil.FormatBytes(margin), PathUtil.FormatBytes(targetFree));
                if (evictCount > 0)
                {
                    text += evictCount == 1
                        ? Loc.Format("Move_StillShortOne", PathUtil.FormatBytes(need - (targetFree + freed)))
                        : Loc.Format("Move_StillShortMany", evictCount, PathUtil.FormatBytes(need - (targetFree + freed)));
                }
                bool hasUnchecked = _evictions.Any(ev => ev.CanCheck && !ev.IsChecked);
                if (hasUnchecked) text += Loc.Get("Move_TickBelow");
                else if (!_evictions.Any(ev => ev.CanCheck)) text += Loc.Format("Move_NoEvictable", _moveTarget.Name);
                SetSpaceBox(true, false, "\uE7BA", text);
            }

            if (EvictionSection.Visibility == Visibility.Visible)
            {
                if (enough)
                {
                    EvictionCaption.Text = Loc.Format("Move_EvictCaptionEnough", _moveTarget.Name, _moveGame.Title);
                }
                else
                {
                    EvictionCaption.Text = Loc.Format("Move_EvictCaptionShort", _moveTarget.Name, _moveGame.Title);
                }
            }

            // Plan
            List<string> lines = new List<string>();
            int index = 1;
            long totalBytes = mainBytes;
            foreach (MoveStep step in steps)
            {
                if (!step.IsEviction) continue;
                lines.Add(Loc.Format("Move_PlanEvict", index, step.Game.Title, PathUtil.FormatBytes(step.Game.SizeBytes), step.SourcePath, step.DestinationPath));
                totalBytes += step.Game.SizeBytes;
                index++;
            }
            lines.Add(Loc.Format("Move_PlanMain", index, _moveGame.Title, PathUtil.FormatBytes(mainBytes), _moveGame.InstallPath, steps[steps.Count - 1].DestinationPath));
            PlanList.ItemsSource = lines;
            string estimate = steps.Count == 1
                ? Loc.Format("Move_EstimateOne", PathUtil.FormatBytes(totalBytes))
                : Loc.Format("Move_EstimateMany", steps.Count, PathUtil.FormatBytes(totalBytes));
            PlanEstimateText.Text = estimate +
                                    (junction ? Loc.Get("Move_PlanJunctionKept") : Loc.Get("Move_PlanNoJunction"));

            // Hint
            string hint;
            if (problem != null) hint = problem;
            else if (!enough) hint = Loc.Get("Move_HintNoSpace");
            else hint = Loc.Get("Move_HintSafe");
            if (problem == null && enough && !junction)
            {
                hint += Loc.Get("Move_HintNoJunctionSuffix");
            }
            MoveHintText.Text = hint;

            StartMoveButton.IsEnabled = problem == null && enough && !_isMoving;
        }

        // ==================================================================
        // Executing the plan
        // ==================================================================

        private void RefreshGameCard(GameCardItem card, MoveResult result)
        {
            try
            {
                List<DriveEntry> drives = SafeGetDrives();
                _drives.Clear();
                _drives.AddRange(drives);
                string custom;
                _customPaths.TryGetValue(card.Id, out custom);
                if (string.IsNullOrEmpty(custom)) custom = result.DestinationPath;
                DetectedGame detected = GameCatalog.Detect(card.Definition, drives, custom);
                if (!detected.IsInstalled)
                {
                    // Should not happen (the destination is saved as the custom path); keep the card usable anyway.
                    detected = new DetectedGame();
                    detected.Definition = card.Definition;
                    detected.IsInstalled = true;
                    detected.InstallPath = result.DestinationPath;
                    detected.IsCustomPath = true;
                    if (result.JunctionCreated) detected.LinkPaths.Add(result.SourcePath);
                    string exe = Path.Combine(result.DestinationPath, card.Definition.PlayExe ?? string.Empty);
                    detected.ExePath = File.Exists(exe) ? exe : null;
                    detected.LauncherPath = GameCatalog.FindLauncherFor(card.Definition, drives, result.DestinationPath);
                }
                card.ApplyDetection(detected);
                if (card.IsInstalled && result.TotalBytes > 0) card.ApplySize(result.TotalBytes);
            }
            catch { }
            UpdateDriveStrip();
        }

        private async void StartMoveButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isMoving || _moveGame == null || _moveTarget == null) return;
            UpdatePlanUi();
            if (!StartMoveButton.IsEnabled) return;

            GameCardItem mainGame = _moveGame;
            bool junction = MoveJunctionToggle.IsEnabled && MoveJunctionToggle.IsChecked == true;
            List<MoveStep> steps = BuildSteps();
            if (steps.Count == 0) return;

            _isMoving = true;
            _moveCts = new CancellationTokenSource();
            _completedSteps.Clear();
            _currentStepId = 0;
            _lastDestination = null;
            ResultOverlay.Visibility = Visibility.Collapsed;
            ResultNoteBox.Visibility = Visibility.Collapsed;
            MoveOverlay.Visibility = Visibility.Collapsed;
            ProgressOverlay.Visibility = Visibility.Visible;

            MoveResult lastResult = null;
            MoveResult cancelledResult = null;
            string errorMessage = null;
            int failedIndex = -1;
            bool cancelled = false;

            try
            {
                for (int i = 0; i < steps.Count; i++)
                {
                    MoveStep step = steps[i];
                    GameMoveOptions options = new GameMoveOptions();
                    options.SourcePath = step.SourcePath;
                    options.DestinationPath = step.DestinationPath;
                    options.CreateJunction = junction;
                    options.MarginBytes = GameMoveService.DefaultMarginBytes;
                    if (step.Game.LinkPaths != null)
                    {
                        foreach (string link in step.Game.LinkPaths)
                        {
                            if (string.IsNullOrWhiteSpace(link)) continue;
                            options.RepointLinkPaths.Add(link);
                            options.AdditionalWatchPaths.Add(link);
                        }
                    }

                    int stepId = ++_currentStepId;
                    ShowStepProgress(step, i + 1, steps.Count, junction);
                    Progress<MoveProgress> progress = new Progress<MoveProgress>(p =>
                    {
                        if (stepId == _currentStepId) OnMoveProgress(p);
                    });

                    MoveResult result;
                    try
                    {
                        result = await _moveService.MoveAsync(options, progress, _moveCts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        cancelled = true;
                        failedIndex = i;
                        break;
                    }
                    catch (Exception ex)
                    {
                        errorMessage = ex.Message;
                        failedIndex = i;
                        break;
                    }

                    if (result == null)
                    {
                        errorMessage = Loc.Get("Result_NoEngineResult");
                        failedIndex = i;
                        break;
                    }
                    if (result.Cancelled)
                    {
                        cancelled = true;
                        cancelledResult = result;
                        failedIndex = i;
                        break;
                    }
                    if (!result.Success)
                    {
                        errorMessage = string.IsNullOrEmpty(result.Message) ? Loc.Get("Result_NoFailureMessage") : result.Message;
                        failedIndex = i;
                        break;
                    }

                    lastResult = result;
                    _completedSteps.Add(new CompletedStep { Step = step, Result = result });
                    // Remember where the game lives now so it stays discoverable even without a junction.
                    LauncherSettings.SaveCustomPath(step.Game.Id, result.DestinationPath);
                    _customPaths[step.Game.Id] = result.DestinationPath;
                    RefreshGameCard(step.Game, result);
                }
            }
            finally
            {
                _currentStepId = -1; // ignore any late progress callbacks
                if (_moveCts != null)
                {
                    try { _moveCts.Dispose(); } catch { }
                    _moveCts = null;
                }
                _isMoving = false;
                ProgressOverlay.Visibility = Visibility.Collapsed;
            }

            _buildingTargets = true;
            _buildingEvictions = true;
            try
            {
                _moveGame = null;
                _moveTarget = null;
                _evictions = new List<EvictionItem>();
                _targetItems = new List<TargetDriveItem>();
                EvictionList.ItemsSource = null;
                TargetDrivesList.ItemsSource = null;
                EvictionSection.Visibility = Visibility.Collapsed;
            }
            finally
            {
                _buildingTargets = false;
                _buildingEvictions = false;
            }
            _buildingEvictions = false;

            if (_closeAfterCancel)
            {
                _allowClose = true;
                Close();
                return;
            }

            await RescanAsync(false);

            ResultKind kind;
            if (cancelled) kind = ResultKind.Cancelled;
            else if (errorMessage != null || failedIndex >= 0) kind = ResultKind.Error;
            else kind = ResultKind.Success;

            // Build the note box: completed steps + warnings.
            List<string> warnings = new List<string>();
            foreach (CompletedStep cs in _completedSteps)
            {
                if (!string.IsNullOrEmpty(cs.Result.Warning)) warnings.Add(cs.Result.Warning);
            }

            List<string> noteParts = new List<string>();
            if (kind == ResultKind.Success)
            {
                List<string> evicted = new List<string>();
                foreach (CompletedStep cs in _completedSteps)
                {
                    if (!cs.Step.IsEviction) continue;
                    evicted.Add("\u2022 " + cs.Step.Game.Title + "  \u2192  " + cs.Result.DestinationPath + (cs.Result.JunctionCreated ? Loc.Format("Result_StepJunction", cs.Step.SourcePath) : Loc.Get("Result_StepNoJunction")));
                }
                if (evicted.Count > 0)
                {
                    noteParts.Add(Loc.Get("Result_NoteEvicted") + Environment.NewLine + string.Join(Environment.NewLine, evicted));
                }
            }
            else if (_completedSteps.Count > 0)
            {
                List<string> done = new List<string>();
                foreach (CompletedStep cs in _completedSteps)
                {
                    done.Add("\u2022 " + cs.Step.Game.Title + "  \u2192  " + cs.Result.DestinationPath + (cs.Result.JunctionCreated ? Loc.Format("Result_StepJunction", cs.Step.SourcePath) : Loc.Get("Result_StepNoJunction")));
                }
                noteParts.Add(Loc.Get("Result_NoteDone") + Environment.NewLine + string.Join(Environment.NewLine, done));
            }
            if (warnings.Count > 0) noteParts.Add(string.Join(Environment.NewLine, warnings.ToArray()));
            string note = string.Join(Environment.NewLine + Environment.NewLine, noteParts.ToArray());

            _lastDestination = lastResult != null ? lastResult.DestinationPath : null;
            ShowMoveResult(kind, mainGame, steps, failedIndex, lastResult, cancelledResult, errorMessage, note);
        }

        private void ShowMoveResult(ResultKind kind, GameCardItem mainGame, List<MoveStep> steps, int failedIndex,
            MoveResult lastResult, MoveResult cancelledResult, string errorMessage, string note)
        {
            _resultKind = kind;
            ResultNoteText.Text = note ?? string.Empty;
            ResultNoteBox.Visibility = string.IsNullOrEmpty(note) ? Visibility.Collapsed : Visibility.Visible;
            ResultSecondaryButton.Visibility = Visibility.Collapsed;

            if (kind == ResultKind.Success && lastResult != null)
            {
                SetResultIcon(OkBg, OkBorder, "\uE73E", OkIcon);
                ResultTitle.Text = Loc.Get("Result_TitleSuccess");
                ResultSubtitle.Text = steps.Count > 1
                    ? Loc.Format("Result_SubtitleMulti", steps.Count, mainGame.Title, lastResult.DestinationPath)
                    : (string.IsNullOrEmpty(lastResult.Message) ? Loc.Get("Result_SubtitleSingle") : lastResult.Message);
                ResultFromText.Text = lastResult.SourcePath;
                ResultToText.Text = lastResult.DestinationPath;
                ResultSizeText.Text = Loc.Format("Result_SizeFiles", PathUtil.FormatBytes(lastResult.TotalBytes), PathUtil.FormatCount(lastResult.TotalFiles));
                ResultTimeText.Text = FormatElapsed(lastResult.Elapsed);
                ResultJunctionText.Text = lastResult.JunctionCreated
                    ? Loc.Format("Result_JunctionCreated", lastResult.SourcePath)
                    : Loc.Get("Result_NoJunction");
                ResultDetailsPanel.Visibility = Visibility.Visible;
                ResultPrimaryButton.Content = Loc.Get("Result_OpenDestination");
                ResultSecondaryButton.Content = Loc.Get("Common_Back");
                ResultSecondaryButton.Visibility = Visibility.Visible;
            }
            else if (kind == ResultKind.Cancelled)
            {
                SetResultIcon(MakeBrush(58, 46, 23), MakeBrush(107, 83, 41), "\uE7BA", CancelIcon);
                ResultTitle.Text = Loc.Get("Result_TitleCancelled");
                // The engine message already starts with "Pemindahan dibatalkan."; keep only its extra details.
                string detail = Loc.Get("Result_CancelDetail");
                if (cancelledResult != null && !string.IsNullOrEmpty(cancelledResult.Message))
                {
                    string msg = cancelledResult.Message.Trim();
                    string lead = Loc.Get("Result_CancelLead");
                    if (msg.StartsWith(lead, StringComparison.OrdinalIgnoreCase)) msg = msg.Substring(lead.Length).Trim();
                    if (msg.Length > 0) detail = msg;
                }
                string cancelledPrefix = failedIndex >= 0 && failedIndex < steps.Count
                    ? Loc.Format("Result_CancelPrefixGame", steps[failedIndex].Game.Title)
                    : Loc.Get("Result_CancelPrefix");
                ResultSubtitle.Text = cancelledPrefix + " " + detail;
                ResultDetailsPanel.Visibility = Visibility.Collapsed;
                ResultPrimaryButton.Content = Loc.Get("Common_Back");
            }
            else
            {
                SetResultIcon(WarnBg, WarnBorder, "\uE711", ErrorIcon);
                ResultTitle.Text = Loc.Get("Result_TitleFailed");
                ResultSubtitle.Text = string.IsNullOrEmpty(errorMessage) ? Loc.Get("Result_UnknownError") : errorMessage;
                ResultDetailsPanel.Visibility = Visibility.Collapsed;
                ResultPrimaryButton.Content = Loc.Get("Common_Back");
            }
            ResultOverlay.Visibility = Visibility.Visible;
        }

        private void SetResultIcon(Brush background, Brush border, string glyph, Brush foreground)
        {
            ResultIconBorder.Background = background;
            ResultIconBorder.BorderBrush = border;
            ResultIconText.Text = glyph;
            ResultIconText.Foreground = foreground;
        }

        private static string FormatElapsed(TimeSpan elapsed)
        {
            if (elapsed.TotalSeconds < 1) return Loc.Format("Result_ElapsedSeconds", elapsed.TotalSeconds.ToString("0.0"));
            return PathUtil.FormatDuration(elapsed);
        }

        // ==================================================================
        // Progress overlay
        // ==================================================================

        private void ShowStepProgress(MoveStep step, int number, int total, bool junction)
        {
            ProgressKicker.Text = Loc.Format("Progress_Kicker", number, total);
            ProgressStepText.Text = step.Game.Title + (step.IsEviction ? Loc.Get("Progress_StepEvict") : Loc.Get("Progress_StepMain"));
            ProgressTitle.Text = Loc.Format("Progress_Moving", step.Game.Title);
            ProgressPaths.Text = step.SourcePath + "   \u2192   " + step.DestinationPath +
                                 (junction ? Loc.Get("Progress_PathJunction") : Loc.Get("Progress_PathNoJunction"));
            ProgressPercent.Text = "0%";
            MainProgressFillColumn.Width = new GridLength(0, GridUnitType.Star);
            MainProgressRestColumn.Width = new GridLength(1, GridUnitType.Star);
            ProgressPhaseText.Text = Loc.Get("Progress_Checking");
            ProgressSubPhaseText.Text = Loc.Get("Progress_CheckingDetail");
            ProgressCopiedText.Text = "0 B / " + PathUtil.FormatBytes(step.Game.SizeBytes);
            ProgressFilesText.Text = Loc.Get("Progress_FilesSample");
            ProgressSpeedText.Text = "\u2014";
            ProgressEtaText.Text = "\u2014";
            ProgressMessageText.Text = Loc.Get("Progress_CheckingMessage");
            CancelButton.Content = Loc.Get("Progress_Cancel");
            CancelButton.IsEnabled = true;
        }

        private void OnMoveProgress(MoveProgress p)
        {
            if (p == null) return;

            double percent = Math.Max(0, Math.Min(100, p.Percent));
            MainProgressFillColumn.Width = new GridLength(percent, GridUnitType.Star);
            MainProgressRestColumn.Width = new GridLength(100.0 - percent, GridUnitType.Star);
            int shownPercent = (int)Math.Floor(percent + 0.0001);
            if (shownPercent > 100) shownPercent = 100;
            if (shownPercent < 0) shownPercent = 0;
            ProgressPercent.Text = shownPercent + "%";

            ProgressCopiedText.Text = PathUtil.FormatBytes(p.CopiedBytes) + " / " + PathUtil.FormatBytes(p.TotalBytes);
            ProgressFilesText.Text = Loc.Format("Progress_FilesOf", PathUtil.FormatCount(p.FilesCopied), PathUtil.FormatCount(p.TotalFiles));
            ProgressSpeedText.Text = p.BytesPerSecond > 0 ? PathUtil.FormatBytes((long)p.BytesPerSecond) + "/s" : "\u2014";
            ProgressEtaText.Text = p.Eta.HasValue && p.Phase == MovePhase.Copying ? PathUtil.FormatDuration(p.Eta.Value) : "\u2014";
            ProgressMessageText.Text = p.Message ?? string.Empty;

            switch (p.Phase)
            {
                case MovePhase.Preparing:
                    ProgressPhaseText.Text = Loc.Get("Progress_Checking");
                    ProgressSubPhaseText.Text = Loc.Get("Progress_CheckingDetail");
                    break;
                case MovePhase.Copying:
                    ProgressPhaseText.Text = Loc.Get("Progress_PhaseCopying");
                    ProgressSubPhaseText.Text = Loc.Get("Progress_PhaseCopyingHint");
                    break;
                case MovePhase.Verifying:
                    ProgressPhaseText.Text = Loc.Get("Progress_PhaseVerifying");
                    ProgressSubPhaseText.Text = Loc.Get("Progress_PhaseVerifyingHint");
                    break;
                case MovePhase.Finalizing:
                    ProgressPhaseText.Text = Loc.Get("Progress_PhaseFinalizing");
                    ProgressSubPhaseText.Text = Loc.Get("Progress_PhaseFinalizingHint");
                    CancelButton.IsEnabled = false;
                    break;
                case MovePhase.Done:
                    ProgressPhaseText.Text = Loc.Get("Progress_PhaseDone");
                    ProgressSubPhaseText.Text = Loc.Get("Progress_PhaseDoneHint");
                    CancelButton.IsEnabled = false;
                    break;
                case MovePhase.Cancelled:
                    ProgressPhaseText.Text = Loc.Get("Progress_PhaseCancelled");
                    ProgressSubPhaseText.Text = Loc.Get("Progress_PhaseCancelledHint");
                    CancelButton.IsEnabled = false;
                    break;
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            if (_moveCts == null || _moveCts.IsCancellationRequested) return;
            CancelButton.IsEnabled = false;
            CancelButton.Content = Loc.Get("Progress_Cancelling");
            ProgressMessageText.Text = Loc.Get("Progress_CancellingMessage");
            try { _moveCts.Cancel(); } catch { }
        }

        // ==================================================================
        // Result overlay buttons
        // ==================================================================

        private void ResultPrimaryButton_Click(object sender, RoutedEventArgs e)
        {
            if (_resultKind == ResultKind.Success && !string.IsNullOrEmpty(_lastDestination))
            {
                string destination = _lastDestination;
                if (Directory.Exists(destination))
                {
                    try
                    {
                        ProcessStartInfo info = new ProcessStartInfo("explorer.exe", "\"" + destination + "\"");
                        info.UseShellExecute = true;
                        Process.Start(info);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, Loc.Format("Result_OpenFolderFailed", ex.Message), "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
                else
                {
                    MessageBox.Show(this, Loc.Format("Result_DestinationMissing", destination), "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }
            ResultOverlay.Visibility = Visibility.Collapsed;
        }

        private void ResultSecondaryButton_Click(object sender, RoutedEventArgs e)
        {
            ResultOverlay.Visibility = Visibility.Collapsed;
        }

        // ==================================================================
        // Closing safely
        // ==================================================================

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (_allowClose)
            {
                ShutdownWatchers();
                return;
            }

            if (_isMoving)
            {
                MessageBoxResult answer = MessageBox.Show(this,
                    Loc.Get("Msg_MoveStillRunning"),
                    "Anime Games Launcher", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                if (answer == MessageBoxResult.Yes)
                {
                    _closeAfterCancel = true;
                    try { if (_moveCts != null) _moveCts.Cancel(); } catch { }
                }
                e.Cancel = true;
                return;
            }

            ShutdownWatchers();
        }

        private void ShutdownWatchers()
        {
            if (_runningTimer != null) _runningTimer.Stop();
            if (_backgroundTimer != null) _backgroundTimer.Stop();
            try { _lifetimeCts.Cancel(); } catch { }
            CancelScan();
        }
    }
}
