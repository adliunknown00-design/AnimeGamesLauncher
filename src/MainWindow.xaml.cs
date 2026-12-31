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
            HeaderStatsText.Text = _drives.Count + " drive  \u00b7  " + PathUtil.FormatBytes(free) + " kosong";
            string library = installed + " daripada " + total + " game dipasang";
            if (installed > 0) library += "  \u00b7  " + PathUtil.FormatBytes(libraryBytes) + (allKnown ? string.Empty : "+");
            LibraryStatsText.Text = library;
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
                    "Launcher untuk " + card.Title + " tidak dijumpai di lokasi lazim.\n\nPasang atau kemas kini launcher rasmi (HoYoPlay / Kuro / Gryphline / Silver Palace / NTE) dahulu.",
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
                        "Executable game untuk " + card.Title + " tidak dijumpai dalam folder pemasangannya.\n\nBuka launcher rasmi untuk membaiki pemasangan, atau \"Tukar lokasi\u2026\" untuk memilih folder lain.",
                        "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show(this,
                        card.Title + " belum dipasang di PC ini.\n\nBuka launcher rasmi untuk memasang atau mengemas kininya, atau \"Cari folder\u2026\" untuk memilih folder pemasangan sedia ada.",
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
                MessageBox.Show(this, "Fail yang hendak dibuka tidak dijumpai:\n" + exePath, "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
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
                MessageBox.Show(this, "Tidak dapat membuka " + Path.GetFileName(exePath) + ":\n" + ex.Message, "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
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
                dialog.Description = "Pilih folder pemasangan " + card.Title + " (mengandungi " + string.Join(" atau ", card.Definition.MarkerFiles) + ")";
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
                MessageBox.Show(this, "Laluan folder tidak sah:\n" + ex.Message, "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (PathUtil.IsDriveRoot(normalized))
            {
                MessageBox.Show(this, "Sila pilih folder game, bukan keseluruhan drive.", "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            string real = PathUtil.ResolveFinalPath(normalized);
            string marker;
            if (!GameCatalog.IsValidGameFolder(card.Definition, real, out marker))
            {
                MessageBox.Show(this,
                    "Folder yang dipilih bukan folder " + card.Title + " yang sah.\n\nPastikan folder itu mengandungi " + string.Join(" atau ", card.Definition.MarkerFiles) + ".",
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

            MoveTitleText.Text = "Pindah " + card.Title;
            MoveSubtitleText.Text = "Pilih drive tujuan. Game disalin dan disahkan sepenuhnya di lokasi baharu sebelum folder asal ditukar. Jika drive tujuan sudah mempunyai game lain, anda boleh memindahkannya keluar dahulu untuk mengosongkan ruang.";
            MoveSourceEmblem.Text = card.Emblem;
            MoveSourceName.Text = card.Title;
            MoveSourcePath.Text = card.InstallPath;
            MoveSourcePath.ToolTip = card.InstallPath;
            MoveSourceSize.Text = card.SizeText;
            MoveSourceTile.Background = card.BannerBrush;
            if (card.LinkPaths.Count > 0)
            {
                MoveSourceLink.Text = "Junction sedia ada: " + string.Join("  \u00b7  ", card.LinkPaths);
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
                    MoveJunctionNote.Text = "Junction tidak disokong untuk drive rangkaian. Fail akan dipindah tanpa pautan di lokasi asal, jadi launcher asal (HoYoPlay, Gryphline, Kuro, Silver Palace, NTE) mungkin perlu ditetapkan semula kepada lokasi game yang baharu.";
                }
                else
                {
                    MoveJunctionToggle.IsEnabled = true;
                    MoveJunctionToggle.IsChecked = _junctionPreference;
                    MoveJunctionNote.Text = "Sangat disyorkan. Junction (pintu palsu NTFS) dikekalkan di lokasi asal supaya launcher asal (HoYoPlay, Gryphline, Kuro, Silver Palace, NTE) dan shortcut sedia ada terus menjumpai game tanpa tetapan semula.";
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
                    EvictionTitle.Text = "Buat ruang di " + _moveTarget.Name + " dahulu (pilihan)";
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
                SetSpaceBox(true, false, "\uE7BA", "Tiada drive lain selain " + _moveGame.DriveRoot.TrimEnd('\\') + ". Sambungkan atau pasang drive lain dahulu.");
                PlanList.ItemsSource = null;
                PlanEstimateText.Text = string.Empty;
                MoveHintText.Text = "Tiada drive tujuan yang tersedia.";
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
                    problem = "Dua game menggunakan lokasi tujuan yang sama: " + step.DestinationPath + ". Pilih drive tujuan lain.";
                    break;
                }
                if (step.Game.IsRunning)
                {
                    problem = step.Game.Title + " sedang berjalan. Tutup game itu dahulu sebelum memindahkannya.";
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
                        problem = "Ruang di " + drive.Name + " tidak cukup untuk memindahkan " + string.Join(" dan ", names) + " ke sana serentak. Pilih drive tujuan lain untuk game tersebut.";
                        break;
                    }
                }
            }

            bool enough = targetFree + freed >= need;
            long baki = targetFree + freed - mainBytes;

            if (enough)
            {
                string text = "Cukup ruang di " + _moveTarget.Name + ". " + PathUtil.FormatBytes(targetFree) + " kosong";
                if (evictCount > 0) text += " + " + PathUtil.FormatBytes(freed) + " dikosongkan daripada " + evictCount + " game";
                text += "  \u00b7  perlu " + PathUtil.FormatBytes(need) + " (termasuk simpanan " + PathUtil.FormatBytes(margin) + ")";
                text += "  \u00b7  baki selepas pindah \u2248 " + PathUtil.FormatBytes(baki) + ".";
                SetSpaceBox(false, true, "\uE73E", text);
            }
            else
            {
                string text = "Ruang tidak cukup di " + _moveTarget.Name + ". Perlu " + PathUtil.FormatBytes(need) + " (termasuk simpanan " + PathUtil.FormatBytes(margin) + "), kosong " + PathUtil.FormatBytes(targetFree) + ".";
                if (evictCount > 0) text += " Selepas memindahkan " + evictCount + " game keluar, masih kurang " + PathUtil.FormatBytes(need - (targetFree + freed)) + ".";
                bool hasUnchecked = _evictions.Any(ev => ev.CanCheck && !ev.IsChecked);
                if (hasUnchecked) text += " Tandakan game di bawah untuk dipindah keluar dahulu.";
                else if (!_evictions.Any(ev => ev.CanCheck)) text += " Tiada game lain di " + _moveTarget.Name + " yang boleh dipindahkan keluar.";
                SetSpaceBox(true, false, "\uE7BA", text);
            }

            if (EvictionSection.Visibility == Visibility.Visible)
            {
                if (enough)
                {
                    EvictionCaption.Text = "Ruang di " + _moveTarget.Name + " sudah cukup, tetapi anda masih boleh memindahkan game lain di " + _moveTarget.Name + " keluar dahulu untuk mengosongkan drive ini sebelum " + _moveGame.Title + " dipindah masuk.";
                }
                else
                {
                    EvictionCaption.Text = "Ruang di " + _moveTarget.Name + " tidak cukup untuk " + _moveGame.Title + ". Tandakan game lain di " + _moveTarget.Name + " yang mahu dipindahkan ke drive lain dahulu \u2014 ia akan dipindah sebelum " + _moveGame.Title + " masuk.";
                }
            }

            // Plan
            List<string> lines = new List<string>();
            int index = 1;
            long totalBytes = mainBytes;
            foreach (MoveStep step in steps)
            {
                if (!step.IsEviction) continue;
                lines.Add("Langkah " + index + "  \u00b7  Pindah keluar " + step.Game.Title + " (" + PathUtil.FormatBytes(step.Game.SizeBytes) + "):  " + step.SourcePath + "  \u2192  " + step.DestinationPath);
                totalBytes += step.Game.SizeBytes;
                index++;
            }
            lines.Add("Langkah " + index + "  \u00b7  Pindah " + _moveGame.Title + " (" + PathUtil.FormatBytes(mainBytes) + "):  " + _moveGame.InstallPath + "  \u2192  " + steps[steps.Count - 1].DestinationPath);
            PlanList.ItemsSource = lines;
            PlanEstimateText.Text = steps.Count + " langkah  \u00b7  " + PathUtil.FormatBytes(totalBytes) + " akan dipindah" +
                                    (junction ? "  \u00b7  junction dikekalkan di lokasi lama" : "  \u00b7  tanpa junction (lokasi lama dipadam)");

            // Hint
            string hint;
            if (problem != null) hint = problem;
            else if (!enough) hint = "Ruang tidak cukup \u2014 pilih game untuk dipindah keluar dahulu atau pilih drive lain.";
            else hint = "Folder asal tidak disentuh sehingga salinan di tujuan disahkan sepenuhnya.";
            if (problem == null && enough && !junction)
            {
                hint += " Tanpa junction, launcher asal mungkin perlu ditetapkan semula kepada lokasi baharu.";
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
                        errorMessage = "Tiada keputusan daripada enjin pemindahan.";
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
                        errorMessage = string.IsNullOrEmpty(result.Message) ? "Pemindahan tidak berjaya." : result.Message;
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
                    evicted.Add("\u2022 " + cs.Step.Game.Title + "  \u2192  " + cs.Result.DestinationPath + (cs.Result.JunctionCreated ? "  (junction di " + cs.Step.SourcePath + ")" : "  (tanpa junction)"));
                }
                if (evicted.Count > 0)
                {
                    noteParts.Add("Dipindahkan keluar dahulu untuk buat ruang:" + Environment.NewLine + string.Join(Environment.NewLine, evicted));
                }
            }
            else if (_completedSteps.Count > 0)
            {
                List<string> done = new List<string>();
                foreach (CompletedStep cs in _completedSteps)
                {
                    done.Add("\u2022 " + cs.Step.Game.Title + "  \u2192  " + cs.Result.DestinationPath + (cs.Result.JunctionCreated ? "  (junction di " + cs.Step.SourcePath + ")" : "  (tanpa junction)"));
                }
                noteParts.Add("Langkah yang telah selesai (tidak dibatalkan):" + Environment.NewLine + string.Join(Environment.NewLine, done));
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
                ResultTitle.Text = "Pemindahan selesai!";
                ResultSubtitle.Text = steps.Count > 1
                    ? steps.Count + " pemindahan berjaya. " + mainGame.Title + " kini berada di " + lastResult.DestinationPath + "."
                    : (string.IsNullOrEmpty(lastResult.Message) ? "Game berjaya dipindahkan." : lastResult.Message);
                ResultFromText.Text = lastResult.SourcePath;
                ResultToText.Text = lastResult.DestinationPath;
                ResultSizeText.Text = PathUtil.FormatBytes(lastResult.TotalBytes) + " \u00b7 " + PathUtil.FormatCount(lastResult.TotalFiles) + " fail";
                ResultTimeText.Text = FormatElapsed(lastResult.Elapsed);
                ResultJunctionText.Text = lastResult.JunctionCreated
                    ? "Junction dibuat di " + lastResult.SourcePath + " \u2014 launcher dan shortcut lama masih berfungsi"
                    : "Tiada junction \u2014 lokasi lama telah dipadam";
                ResultDetailsPanel.Visibility = Visibility.Visible;
                ResultPrimaryButton.Content = "Buka folder tujuan";
                ResultSecondaryButton.Content = "Kembali";
                ResultSecondaryButton.Visibility = Visibility.Visible;
            }
            else if (kind == ResultKind.Cancelled)
            {
                SetResultIcon(MakeBrush(58, 46, 23), MakeBrush(107, 83, 41), "\uE7BA", CancelIcon);
                ResultTitle.Text = "Pemindahan dibatalkan";
                // The engine message already starts with "Pemindahan dibatalkan."; keep only its extra details.
                string detail = "Folder asal tidak diubah.";
                if (cancelledResult != null && !string.IsNullOrEmpty(cancelledResult.Message))
                {
                    string msg = cancelledResult.Message.Trim();
                    string lead = "Pemindahan dibatalkan.";
                    if (msg.StartsWith(lead, StringComparison.OrdinalIgnoreCase)) msg = msg.Substring(lead.Length).Trim();
                    if (msg.Length > 0) detail = msg;
                }
                string cancelledPrefix = failedIndex >= 0 && failedIndex < steps.Count
                    ? "Pemindahan " + steps[failedIndex].Game.Title + " dibatalkan."
                    : "Pemindahan dibatalkan.";
                ResultSubtitle.Text = cancelledPrefix + " " + detail;
                ResultDetailsPanel.Visibility = Visibility.Collapsed;
                ResultPrimaryButton.Content = "Kembali";
            }
            else
            {
                SetResultIcon(WarnBg, WarnBorder, "\uE711", ErrorIcon);
                ResultTitle.Text = "Pemindahan tidak berjaya";
                ResultSubtitle.Text = string.IsNullOrEmpty(errorMessage) ? "Ralat tidak diketahui." : errorMessage;
                ResultDetailsPanel.Visibility = Visibility.Collapsed;
                ResultPrimaryButton.Content = "Kembali";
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
            if (elapsed.TotalSeconds < 1) return elapsed.TotalSeconds.ToString("0.0") + " saat";
            return PathUtil.FormatDuration(elapsed);
        }

        // ==================================================================
        // Progress overlay
        // ==================================================================

        private void ShowStepProgress(MoveStep step, int number, int total, bool junction)
        {
            ProgressKicker.Text = "LANGKAH " + number + " DARIPADA " + total;
            ProgressStepText.Text = step.Game.Title + (step.IsEviction ? "  \u00b7  pindah keluar dahulu" : "  \u00b7  game utama");
            ProgressTitle.Text = "Memindahkan " + step.Game.Title;
            ProgressPaths.Text = step.SourcePath + "   \u2192   " + step.DestinationPath +
                                 (junction ? "   \u00b7   Junction akan dibuat" : "   \u00b7   Tanpa junction");
            ProgressPercent.Text = "0%";
            MainProgressFillColumn.Width = new GridLength(0, GridUnitType.Star);
            MainProgressRestColumn.Width = new GridLength(1, GridUnitType.Star);
            ProgressPhaseText.Text = "Menyemak...";
            ProgressSubPhaseText.Text = "Menyemak folder dan ruang kosong";
            ProgressCopiedText.Text = "0 B / " + PathUtil.FormatBytes(step.Game.SizeBytes);
            ProgressFilesText.Text = "0 / \u2026 fail";
            ProgressSpeedText.Text = "\u2014";
            ProgressEtaText.Text = "\u2014";
            ProgressMessageText.Text = "Menyemak folder dan ruang kosong...";
            CancelButton.Content = "Batalkan";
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
            ProgressFilesText.Text = PathUtil.FormatCount(p.FilesCopied) + " / " + PathUtil.FormatCount(p.TotalFiles) + " fail";
            ProgressSpeedText.Text = p.BytesPerSecond > 0 ? PathUtil.FormatBytes((long)p.BytesPerSecond) + "/s" : "\u2014";
            ProgressEtaText.Text = p.Eta.HasValue && p.Phase == MovePhase.Copying ? PathUtil.FormatDuration(p.Eta.Value) : "\u2014";
            ProgressMessageText.Text = p.Message ?? string.Empty;

            switch (p.Phase)
            {
                case MovePhase.Preparing:
                    ProgressPhaseText.Text = "Menyemak...";
                    ProgressSubPhaseText.Text = "Menyemak folder dan ruang kosong";
                    break;
                case MovePhase.Copying:
                    ProgressPhaseText.Text = "Menyalin fail";
                    ProgressSubPhaseText.Text = "Jangan tutup aplikasi";
                    break;
                case MovePhase.Verifying:
                    ProgressPhaseText.Text = "Mengesahkan salinan";
                    ProgressSubPhaseText.Text = "Membandingkan fail dan saiz";
                    break;
                case MovePhase.Finalizing:
                    ProgressPhaseText.Text = "Memuktamadkan";
                    ProgressSubPhaseText.Text = "Mengemas kini lokasi folder";
                    CancelButton.IsEnabled = false;
                    break;
                case MovePhase.Done:
                    ProgressPhaseText.Text = "Selesai";
                    ProgressSubPhaseText.Text = "Memuat semula senarai";
                    CancelButton.IsEnabled = false;
                    break;
                case MovePhase.Cancelled:
                    ProgressPhaseText.Text = "Dibatalkan";
                    ProgressSubPhaseText.Text = "Folder asal tidak diubah";
                    CancelButton.IsEnabled = false;
                    break;
            }
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            if (_moveCts == null || _moveCts.IsCancellationRequested) return;
            CancelButton.IsEnabled = false;
            CancelButton.Content = "Membatalkan...";
            ProgressMessageText.Text = "Membatalkan pemindahan...";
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
                        MessageBox.Show(this, "Tidak dapat membuka folder:\n" + ex.Message, "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
                else
                {
                    MessageBox.Show(this, "Folder tujuan tidak dijumpai:\n" + destination, "Anime Games Launcher", MessageBoxButton.OK, MessageBoxImage.Warning);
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
                    "Pemindahan masih berjalan.\n\nBatalkan pemindahan dan tutup Anime Games Launcher?",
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
