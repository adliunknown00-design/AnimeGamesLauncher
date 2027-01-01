using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using AnimeGamesLauncher.Core;
using AnimeGamesLauncher.Linux.UI;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;

namespace AnimeGamesLauncher.Linux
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

        private static readonly IBrush InfoBg = UiUtil.Brush(18, 32, 58);
        private static readonly IBrush InfoBorder = UiUtil.Brush(36, 59, 102);
        private static readonly IBrush InfoText = UiUtil.Brush(198, 216, 255);
        private static readonly IBrush InfoIcon = UiUtil.Brush(157, 187, 255);
        private static readonly IBrush OkBg = UiUtil.Brush(17, 41, 31);
        private static readonly IBrush OkBorder = UiUtil.Brush(34, 83, 64);
        private static readonly IBrush OkText = UiUtil.Brush(201, 245, 225);
        private static readonly IBrush OkIcon = UiUtil.Brush(92, 230, 174);
        private static readonly IBrush WarnBg = UiUtil.Brush(42, 27, 38);
        private static readonly IBrush WarnBorder = UiUtil.Brush(90, 52, 64);
        private static readonly IBrush WarnText = UiUtil.Brush(255, 217, 176);
        private static readonly IBrush WarnIcon = UiUtil.Brush(255, 190, 92);
        private static readonly IBrush ErrorIcon = UiUtil.Brush(255, 142, 151);
        private static readonly IBrush CancelIcon = UiUtil.Brush(255, 198, 110);

        private readonly LinuxEnvironment _env = LinuxEnvironment.CreateDefault();
        private readonly LinuxSettings _settings;
        private readonly LinuxMoveService _moveService;
        private LinuxLaunchContext _launchCtx = new LinuxLaunchContext();

        private readonly ObservableCollection<GameCardItem> _gameCards = new ObservableCollection<GameCardItem>();
        private readonly ObservableCollection<DriveSummaryItem> _driveSummaries = new ObservableCollection<DriveSummaryItem>();
        private readonly List<DriveEntry> _drives = new List<DriveEntry>();
        private Dictionary<string, string> _customPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private Dictionary<string, string> _launchCommands = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        private bool _junctionPreference = true;
        private bool _updatingJunction;
        private bool _launcherMode = true;
        private bool _updatingLauncherMode;
        private bool _updatingLanguage;

        private CancellationTokenSource _scanCts;
        private bool _checkingRunning;
        private DispatcherTimer _runningTimer;

        // Launch sessions: minimize while the launcher / game runs, return when it closes.
        private readonly HashSet<Guid> _launchSessions = new HashSet<Guid>();
        private readonly CancellationTokenSource _lifetimeCts = new CancellationTokenSource();
        private bool _minimizedForSession;
        private WindowState _stateBeforeLaunch = WindowState.Normal;

        // Background artwork (ZZZ / Honkai: Star Rail crossfade)
        private DispatcherTimer _backgroundTimer;
        private bool _backgroundShowingStarRail;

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
        private bool _closePromptOpen;
        private int _currentStepId;
        private readonly List<CompletedStep> _completedSteps = new List<CompletedStep>();

        // Result overlay state
        private ResultKind _resultKind;
        private string _lastDestination;

        // Small dialogs (Avalonia has no MessageBox)
        private TaskCompletionSource<bool> _messageTcs;
        private GameCardItem _pathDialogCard;
        private GameCardItem _commandDialogCard;

        public MainWindow()
        {
            InitializeComponent();
            _settings = new LinuxSettings(_env);
            _moveService = new LinuxMoveService(_env, () => SafeGetDrives());
            try
            {
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://AnimeGamesLauncher.Linux/Assets/AppIcon.png")));
            }
            catch { }
            PreviewBadge.IsVisible = _env.IsPreview;
            foreach (GameDefinition definition in LinuxGameCatalog.Games)
            {
                _gameCards.Add(new GameCardItem(definition));
            }
            GamesList.ItemsSource = _gameCards;
            DrivesStrip.ItemsSource = _driveSummaries;
        }

        private static bool SameRoot(string a, string b)
        {
            return LinuxPath.EqualsPath(a, b);
        }

        private static string DisplayDriveRoot(string root)
        {
            string trimmed = (root ?? string.Empty).TrimEnd('/');
            return trimmed.Length == 0 ? "/" : trimmed;
        }

        private List<DriveEntry> SafeGetDrives()
        {
            try { return LinuxDrives.GetDrives(_env); }
            catch { return new List<DriveEntry>(); }
        }

        // ==================================================================
        // Startup, scanning and library refresh
        // ==================================================================

        private async void Window_Opened(object sender, EventArgs e)
        {
            FitWindowToScreen();
            _junctionPreference = _settings.LoadJunctionPreference();
            _launcherMode = _settings.LoadLauncherMode();
            ApplyLauncherModeToCards();
            SyncLanguageSelector();
            _runningTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _runningTimer.Tick += RunningTimer_Tick;
            _runningTimer.Start();
            _backgroundTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(14) };
            _backgroundTimer.Tick += BackgroundTimer_Tick;
            _backgroundTimer.Start();
            await RescanAsync(true);
        }

        private void FitWindowToScreen()
        {
            try
            {
                Screen screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
                if (screen == null) return;
                double scale = screen.Scaling > 0 ? screen.Scaling : 1.0;
                double maxW = screen.WorkingArea.Width / scale - 32;
                double maxH = screen.WorkingArea.Height / scale - 48;
                if (maxW > 600 && Width > maxW) Width = maxW;
                if (maxH > 400 && Height > maxH) Height = maxH;
                MinWidth = Math.Min(MinWidth, Width);
                MinHeight = Math.Min(MinHeight, Height);
                int x = screen.WorkingArea.X + Math.Max(0, (int)Math.Round((screen.WorkingArea.Width - Width * scale) / 2.0));
                int y = screen.WorkingArea.Y + Math.Max(0, (int)Math.Round((screen.WorkingArea.Height - Height * scale) / 2.0));
                Position = new PixelPoint(x, y);
            }
            catch { }
        }

        private void BackgroundTimer_Tick(object sender, EventArgs e)
        {
            // BgImageZzz stays underneath; the Star Rail layer fades in and out on top of it.
            _backgroundShowingStarRail = !_backgroundShowingStarRail;
            try
            {
                Animation fade = new Animation();
                fade.Duration = TimeSpan.FromMilliseconds(1400);
                fade.Easing = new CubicEaseInOut();
                KeyFrame frame = new KeyFrame();
                frame.Cue = new Cue(1d);
                frame.Setters.Add(new Avalonia.Styling.Setter(Visual.OpacityProperty, _backgroundShowingStarRail ? 1.0 : 0.0));
                fade.Children.Add(frame);
                _ = fade.RunAsync(BgImageStarRail);
            }
            catch { }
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
            try { drives = await Task.Run(() => SafeGetDrives()); }
            catch { drives = new List<DriveEntry>(); }
            if (token.IsCancellationRequested) return;

            _drives.Clear();
            _drives.AddRange(drives);
            if (recomputeSizes)
            {
                foreach (GameCardItem card in _gameCards) card.ResetSize();
            }

            try { _customPaths = _settings.LoadCustomPaths(); }
            catch { _customPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }
            try { _launchCommands = _settings.LoadLaunchCommands(); }
            catch { _launchCommands = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); }

            List<GameCardItem> snapshot = _gameCards.ToList();
            Dictionary<string, string> customCopy = new Dictionary<string, string>(_customPaths, StringComparer.OrdinalIgnoreCase);
            List<DriveEntry> drivesCopy = new List<DriveEntry>(_drives);
            LinuxEnvironment env = _env;

            Dictionary<string, DetectedGame> detected = null;
            try
            {
                detected = await Task.Run(() =>
                {
                    Dictionary<string, DetectedGame> map = new Dictionary<string, DetectedGame>(StringComparer.OrdinalIgnoreCase);
                    LinuxSearchContext ctx = LinuxGameCatalog.BuildContext(env, drivesCopy);
                    foreach (GameCardItem card in snapshot)
                    {
                        string custom;
                        customCopy.TryGetValue(card.Id, out custom);
                        map[card.Id] = LinuxGameCatalog.Detect(card.Definition, ctx, custom);
                    }
                    return map;
                }, token);
            }
            catch (OperationCanceledException) { return; }
            catch { detected = null; }
            if (token.IsCancellationRequested) return;

            if (detected != null)
            {
                foreach (GameCardItem card in snapshot)
                {
                    DetectedGame d;
                    if (detected.TryGetValue(card.Id, out d)) card.ApplyDetection(d);
                }
            }
            _launchCtx = LinuxLaunchContext.Detect(_env);
            ApplyPlansToCards();
            UpdateDriveStrip();

            await RefreshRunningStatesAsync();
            if (token.IsCancellationRequested) return;

            // Count folder sizes one at a time in the background; the cards update as each finishes.
            foreach (GameCardItem card in snapshot)
            {
                if (token.IsCancellationRequested) return;
                if (!card.IsInstalled || card.SizeKnown) continue;
                string path = card.InstallPath;
                bool preview = _env.IsPreview;
                bool previewCustom = preview && card.Detected.IsCustomPath;
                bool previewNoSize = preview && !PreviewData.HasSize(card.Id);
                if (preview && (previewCustom || previewNoSize)) continue; // stays "counting" in the sample data

                long bytes;
                try
                {
                    bytes = await Task.Run(() =>
                    {
                        if (preview) return PreviewData.GetSizeBytes(card.Id) ?? 0;
                        return LinuxFolderScanner.Scan(path).TotalBytes;
                    }, token);
                }
                catch (OperationCanceledException) { return; }
                catch { continue; }
                if (token.IsCancellationRequested) return;
                if (card.IsInstalled && LinuxPath.EqualsPath(card.InstallPath, path))
                {
                    card.ApplySize(bytes);
                    UpdateDriveStrip();
                    if (MoveOverlay.IsVisible && _moveGame != null && !_isMoving)
                    {
                        RebuildEvictions(true);
                    }
                }
            }
        }

        private async void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isMoving || MoveOverlay.IsVisible) return;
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
            HeaderStatsText.Text = Loc.Format("Header_StatsDrives", _drives.Count, LinuxPath.FormatBytes(free));
            string library = Loc.Format("Library_StatsInstalled", installed, total);
            if (installed > 0) library += "  \u00b7  " + LinuxPath.FormatBytes(libraryBytes) + (allKnown ? string.Empty : "+");
            LibraryStatsText.Text = library;
        }

        // ==================================================================
        // Launch plans (custom command, Steam, Wine)
        // ==================================================================

        private void RefreshCardPlans(GameCardItem card)
        {
            string cmd;
            _launchCommands.TryGetValue(card.Id, out cmd);
            LaunchPlan primary = LinuxLauncher.BuildPrimary(card.Definition, card.Detected, _launchCtx, _launcherMode, cmd);
            LaunchPlan secondary = LinuxLauncher.BuildSecondary(card.Definition, card.Detected, _launchCtx, _launcherMode, cmd, primary);
            card.SetPlans(primary, secondary, cmd);
        }

        private void ApplyPlansToCards()
        {
            foreach (GameCardItem card in _gameCards) RefreshCardPlans(card);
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
            try { _settings.SaveLanguage(next); }
            catch { }
            RefreshLocalizedUi();
        }

        private void RefreshLocalizedUi()
        {
            _drives.Clear();
            _drives.AddRange(SafeGetDrives());
            foreach (GameCardItem card in _gameCards) card.RefreshLanguage();
            ApplyPlansToCards();
            UpdateDriveStrip();

            if (MoveOverlay.IsVisible && _moveGame != null && !_isMoving)
            {
                _dialogDrives = SafeGetDrives();
                PrepareTargetBases(_dialogDrives);
                MoveTitleText.Text = Loc.Format("Move_Title", _moveGame.Title);
                MoveSubtitleText.Text = Loc.Get("Lx_Move_Subtitle");
                UpdateMoveSourceLink();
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
            if (!_isMoving && MoveOverlay.IsVisible && _moveGame != null)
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
                    if (!roots.Contains(card.InstallPath, LinuxPath.Comparer)) roots.Add(card.InstallPath);
                    // A game may have been started through an old symlink; check those too.
                    foreach (string link in card.LinkPaths)
                    {
                        if (!string.IsNullOrWhiteSpace(link) && !roots.Contains(link, LinuxPath.Comparer)) roots.Add(link);
                    }
                }
                HashSet<string> running = new HashSet<string>(LinuxPath.Comparer);
                if (roots.Count > 0 && !_env.IsPreview)
                {
                    List<string> rootsCopy = new List<string>(roots);
                    running = await Task.Run(() => LinuxProcesses.FindRunningRoots(rootsCopy));
                }
                foreach (GameCardItem card in _gameCards)
                {
                    bool active = false;
                    if (card.IsInstalled && card.InstallPath != null)
                    {
                        if (ContainsPath(running, card.InstallPath)) active = true;
                        else
                        {
                            foreach (string link in card.LinkPaths)
                            {
                                if (!string.IsNullOrWhiteSpace(link) && ContainsPath(running, link)) { active = true; break; }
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

        private static bool ContainsPath(IEnumerable<string> set, string path)
        {
            foreach (string entry in set)
            {
                if (LinuxPath.EqualsPath(entry, path)) return true;
            }
            return false;
        }

        // ==================================================================
        // Card actions: play, secondary, command, locate folder
        // ==================================================================

        private static GameCardItem CardFromSender(object sender)
        {
            Control control = sender as Control;
            return control != null ? control.Tag as GameCardItem : null;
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
            foreach (GameCardItem card in _gameCards)
            {
                card.SetLauncherMode(_launcherMode);
                RefreshCardPlans(card);
            }
        }

        private void LauncherModeToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_updatingLauncherMode) return;
            bool value = LauncherModeToggle.IsChecked == true;
            if (value == _launcherMode) return;
            _launcherMode = value;
            try { _settings.SaveLauncherMode(_launcherMode); }
            catch { }
            ApplyLauncherModeToCards();
        }

        private void PlayButton_Click(object sender, RoutedEventArgs e)
        {
            GameCardItem card = CardFromSender(sender);
            if (card == null || _isMoving || card.IsRunning) return;
            TryLaunch(card, card.PrimaryPlan);
        }

        private void LauncherButton_Click(object sender, RoutedEventArgs e)
        {
            // Ghost button: "Main terus" in wrapper mode, the official launcher in direct mode.
            GameCardItem card = CardFromSender(sender);
            if (card == null || _isMoving || card.IsRunning) return;
            TryLaunch(card, card.SecondaryPlan);
        }

        private void TryLaunch(GameCardItem card, LaunchPlan plan)
        {
            if (card == null || _isMoving || card.IsRunning) return;
            if (plan == null || plan.IsNone)
            {
                string reasons = LinuxLauncher.NoPlanReasons(card.Definition, card.Detected, _launchCtx);
                _ = ShowMessageAsync(Loc.Format("Lx_Msg_NoLaunchMethod", card.Title, reasons), false);
                return;
            }
            if (_env.IsPreview)
            {
                _ = ShowMessageAsync(Loc.Format("Lx_Preview_Command", plan.Command), false);
                return;
            }
            LaunchOutcome outcome = LinuxLauncher.Launch(plan, plan.Folder);
            if (outcome.PreviewSkipped)
            {
                _ = ShowMessageAsync(Loc.Format("Lx_Preview_Command", plan.Command), false);
                return;
            }
            if (!outcome.Started)
            {
                _ = ShowMessageAsync(Loc.Format("Msg_CannotOpen", plan.Summary ?? card.Title, outcome.Error ?? string.Empty), false);
                return;
            }
            BeginLaunchSession(plan);
        }

        private void BeginLaunchSession(LaunchPlan plan)
        {
            // Minimize while the launcher/game is open and watch the game folder for activity:
            // wait up to 45 s for a process to appear in the folder, then until every process has closed.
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

            string folder = plan.Folder;
            CancellationToken token = _lifetimeCts.Token;
            Task.Run(() => WaitForGameExit(folder, token)).ContinueWith(task =>
            {
                if (task.IsFaulted || task.IsCanceled || token.IsCancellationRequested) return;
                Dispatcher.UIThread.Post(() => EndLaunchSession(session));
            });
        }

        private static void WaitForGameExit(string folder, CancellationToken token)
        {
            bool seen = false;
            DateTime deadline = DateTime.UtcNow.AddSeconds(45);
            while (!token.IsCancellationRequested)
            {
                if (!string.IsNullOrWhiteSpace(folder))
                {
                    bool running = LinuxProcesses.IsAnyRunning(new[] { folder });
                    if (running) seen = true;
                    else if (seen) return;
                }
                if (!seen && DateTime.UtcNow >= deadline) return;
                token.WaitHandle.WaitOne(1500);
            }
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
            try
            {
                Topmost = true;
                Topmost = false;
                Activate();
            }
            catch { }
        }

        private void FindFolderButton_Click(object sender, RoutedEventArgs e)
        {
            GameCardItem card = CardFromSender(sender);
            if (card == null || _isMoving || MoveOverlay.IsVisible) return;
            OpenPathDialog(card);
        }

        // ==================================================================
        // Move dialog
        // ==================================================================

        private void MoveButton_Click(object sender, RoutedEventArgs e)
        {
            GameCardItem card = CardFromSender(sender);
            if (card == null || _isMoving || !card.CanMove) return;
            if (MoveOverlay.IsVisible) return;
            OpenMoveDialog(card);
        }

        private void PrepareTargetBases(IEnumerable<DriveEntry> drives)
        {
            foreach (DriveEntry drive in drives)
            {
                if (drive == null || drive.IsNetwork) continue;
                try { LinuxDrives.GetTargetBase(drive, _env); }
                catch { }
            }
        }

        private void UpdateMoveSourceLink()
        {
            if (_moveGame != null && _moveGame.LinkPaths.Count > 0)
            {
                MoveSourceLink.Text = Loc.Format("Lx_Move_ExistingLinks", string.Join("  \u00b7  ", _moveGame.LinkPaths));
                ToolTip.SetTip(MoveSourceLink, string.Join("\n", _moveGame.LinkPaths));
                MoveSourceLink.IsVisible = true;
            }
            else
            {
                MoveSourceLink.Text = string.Empty;
                MoveSourceLink.IsVisible = false;
            }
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
            PrepareTargetBases(_dialogDrives);

            MoveTitleText.Text = Loc.Format("Move_Title", card.Title);
            MoveSubtitleText.Text = Loc.Get("Lx_Move_Subtitle");
            MoveSourceEmblem.Text = card.Emblem;
            MoveSourceName.Text = card.Title;
            MoveSourcePath.Text = card.InstallPath;
            ToolTip.SetTip(MoveSourcePath, card.InstallPath);
            MoveSourceSize.Text = card.SizeText;
            MoveSourceTile.Background = card.BannerBrush;
            UpdateMoveSourceLink();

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
            MoveOverlay.IsVisible = true;
        }

        private void CloseMoveDialog()
        {
            if (_isMoving) return;
            MoveOverlay.IsVisible = false;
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
            long margin = LinuxMoveService.DefaultMarginBytes;
            _dialogDrives = SafeGetDrives();
            PrepareTargetBases(_dialogDrives);
            List<DriveEntry> candidates = _dialogDrives.Where(d => !SameRoot(d.RootPath, sourceRoot)).ToList();
            DriveEntry recommended = LinuxDrives.GetRecommendedDrive(_dialogDrives, sourceRoot, _moveGame.SizeBytes, margin);
            // Network shares are shown (greyed out) but can never be a destination.
            DriveEntry chosen = recommended ?? candidates.FirstOrDefault(d => !d.IsNetwork);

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

        private void TargetDrive_Changed(object sender, RoutedEventArgs e)
        {
            if (_buildingTargets || _moveGame == null) return;
            RadioButton button = sender as RadioButton;
            TargetDriveItem item = button != null ? button.DataContext as TargetDriveItem : null;
            if (item == null || button.IsChecked != true || !item.CanSelect) return;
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
                    MoveJunctionNote.Text = Loc.Get("Lx_Move_LinkNetwork");
                }
                else
                {
                    MoveJunctionToggle.IsEnabled = true;
                    MoveJunctionToggle.IsChecked = _junctionPreference;
                    MoveJunctionNote.Text = Loc.Get("Lx_Move_LinkLocal");
                }
            }
            finally
            {
                _updatingJunction = false;
            }
        }

        private void MoveJunctionToggle_Changed(object sender, RoutedEventArgs e)
        {
            if (_updatingJunction) return;
            bool value = MoveJunctionToggle.IsChecked == true;
            if (value == _junctionPreference) return;
            _junctionPreference = value;
            try { _settings.SaveJunctionPreference(_junctionPreference); }
            catch { }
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
                        EvictionItem ev = new EvictionItem(card, card.SizeKnown ? card.SizeBytes : 0, card.SizeKnown, LinuxMoveService.DefaultMarginBytes, otherDrives, _env);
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
                    EvictionSection.IsVisible = true;
                    EvictionTitle.Text = Loc.Format("Move_EvictionTitle", _moveTarget.Name);
                }
                else
                {
                    EvictionSection.IsVisible = false;
                }
            }
            finally
            {
                _buildingEvictions = false;
            }
            UpdatePlanUi();
        }

        private static string SuggestDestination(string targetBase, string folderName)
        {
            string candidate = LinuxPath.Combine(targetBase, folderName);
            int counter = 2;
            while (LinuxFolderScanner.EntryExists(candidate))
            {
                candidate = LinuxPath.Combine(targetBase, folderName + " (" + counter + ")");
                counter++;
            }
            return candidate;
        }

        private static string DestinationBaseFor(DriveEntry drive)
        {
            if (drive == null) return null;
            return !string.IsNullOrEmpty(drive.TargetBase) ? drive.TargetBase : drive.RootPath;
        }

        /// <summary>
        /// Paths shown in the UI. On a real Linux system paths already use '/'; in the Windows
        /// preview Path.Combine produces '\' separators, which are normalised just for display.
        /// </summary>
        private string ShowPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return path;
            return _env.IsPreview ? path.Replace('\\', '/') : path;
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
                string basePath = !string.IsNullOrEmpty(ev.SelectedDestination.TargetBase) ? ev.SelectedDestination.TargetBase : ev.SelectedDestination.DriveRoot;
                step.DestinationPath = ShowPath(SuggestDestination(basePath, ev.Game.FolderName));
                step.IsEviction = true;
                steps.Add(step);
            }

            MoveStep main = new MoveStep();
            main.Game = _moveGame;
            main.SourcePath = _moveGame.InstallPath;
            main.DestRoot = _moveTarget.RootPath;
            main.DestinationPath = ShowPath(SuggestDestination(DestinationBaseFor(_moveTarget), _moveGame.FolderName));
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

            long margin = LinuxMoveService.DefaultMarginBytes;
            if (_moveGame == null)
            {
                StartMoveButton.IsEnabled = false;
                return;
            }
            if (_moveTarget == null)
            {
                SetSpaceBox(true, false, "\u26A0", Loc.Format("Move_NoOtherDrive", DisplayDriveRoot(_moveGame.DriveRoot)));
                PlanList.ItemsSource = null;
                PlanEstimateText.Text = string.Empty;
                MoveHintText.Text = Loc.Get("Move_NoTarget");
                StartMoveButton.IsEnabled = false;
                return;
            }

            long mainBytes = _moveGame.SizeBytes;
            long need = mainBytes + margin;
            long targetFree = _moveTarget.FreeBytes;
            bool link = MoveJunctionToggle.IsEnabled && MoveJunctionToggle.IsChecked == true;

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
            HashSet<string> destinations = new HashSet<string>(LinuxPath.Comparer);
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
                foreach (var group in steps.Where(s => s.IsEviction).GroupBy(s => s.DestRoot, LinuxPath.Comparer))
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
            long left = targetFree + freed - mainBytes;

            if (enough)
            {
                string text = Loc.Format("Move_Enough", _moveTarget.Name, LinuxPath.FormatBytes(targetFree));
                if (evictCount > 0)
                {
                    text += evictCount == 1
                        ? Loc.Format("Move_EnoughFreedOne", LinuxPath.FormatBytes(freed))
                        : Loc.Format("Move_EnoughFreedMany", LinuxPath.FormatBytes(freed), evictCount);
                }
                text += Loc.Format("Move_Need", LinuxPath.FormatBytes(need), LinuxPath.FormatBytes(margin));
                text += Loc.Format("Move_Remaining", LinuxPath.FormatBytes(left));
                SetSpaceBox(false, true, "\u2713", text);
            }
            else
            {
                string text = Loc.Format("Move_NotEnough", _moveTarget.Name, LinuxPath.FormatBytes(need),
                                         LinuxPath.FormatBytes(margin), LinuxPath.FormatBytes(targetFree));
                if (evictCount > 0)
                {
                    text += evictCount == 1
                        ? Loc.Format("Move_StillShortOne", LinuxPath.FormatBytes(need - (targetFree + freed)))
                        : Loc.Format("Move_StillShortMany", evictCount, LinuxPath.FormatBytes(need - (targetFree + freed)));
                }
                bool hasUnchecked = _evictions.Any(ev => ev.CanCheck && !ev.IsChecked);
                if (hasUnchecked) text += Loc.Get("Move_TickBelow");
                else if (!_evictions.Any(ev => ev.CanCheck)) text += Loc.Format("Move_NoEvictable", _moveTarget.Name);
                SetSpaceBox(true, false, "\u26A0", text);
            }

            if (EvictionSection.IsVisible)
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
                lines.Add(Loc.Format("Move_PlanEvict", index, step.Game.Title, LinuxPath.FormatBytes(step.Game.SizeBytes), step.SourcePath, step.DestinationPath));
                totalBytes += step.Game.SizeBytes;
                index++;
            }
            lines.Add(Loc.Format("Move_PlanMain", index, _moveGame.Title, LinuxPath.FormatBytes(mainBytes), _moveGame.InstallPath, steps[steps.Count - 1].DestinationPath));
            PlanList.ItemsSource = lines;
            string estimate = steps.Count == 1
                ? Loc.Format("Move_EstimateOne", LinuxPath.FormatBytes(totalBytes))
                : Loc.Format("Move_EstimateMany", steps.Count, LinuxPath.FormatBytes(totalBytes));
            PlanEstimateText.Text = estimate +
                                    (link ? Loc.Get("Lx_Move_PlanLinkKept") : Loc.Get("Lx_Move_PlanNoLink"));

            // Hint
            string hint;
            if (problem != null) hint = problem;
            else if (!enough) hint = Loc.Get("Move_HintNoSpace");
            else hint = Loc.Get("Move_HintSafe");
            if (problem == null && enough && !link)
            {
                hint += Loc.Get("Lx_Move_HintNoLinkSuffix");
            }
            MoveHintText.Text = hint;

            StartMoveButton.IsEnabled = problem == null && enough && !_isMoving;
        }

        // ==================================================================
        // Executing the plan
        // ==================================================================

        private static async Task<MoveResult> RunPreviewMoveAsync(MoveStep step, bool link, IProgress<MoveProgress> progress, CancellationToken token)
        {
            long totalBytes = Math.Max(step.Game.SizeBytes, 1);
            int totalFiles = Math.Max(1, (int)Math.Min(4800, totalBytes / (6L * 1024 * 1024)));
            const double speed = 380.0 * 1024 * 1024; // sample SSD throughput
            string message = Loc.Get("Lx_Preview_MoveMessage");
            DateTime started = DateTime.UtcNow;

            if (progress != null)
            {
                progress.Report(new MoveProgress
                {
                    Phase = MovePhase.Preparing, Percent = 0, CopiedBytes = 0, TotalBytes = totalBytes,
                    FilesCopied = 0, TotalFiles = totalFiles, BytesPerSecond = 0, Eta = null, Message = message
                });
            }
            try { await Task.Delay(350, token); }
            catch (OperationCanceledException) { return PreviewCancelled(step, totalBytes, totalFiles, started); }

            const int ticks = 16;
            for (int i = 1; i <= ticks; i++)
            {
                double fraction = (double)i / ticks;
                long copied = (long)(totalBytes * fraction);
                double remaining = (totalBytes - copied) / speed;
                if (progress != null)
                {
                    progress.Report(new MoveProgress
                    {
                        Phase = MovePhase.Copying, Percent = fraction * 92.0, CopiedBytes = copied, TotalBytes = totalBytes,
                        FilesCopied = (int)(totalFiles * fraction), TotalFiles = totalFiles, BytesPerSecond = speed,
                        Eta = TimeSpan.FromSeconds(remaining), Message = message
                    });
                }
                try { await Task.Delay(110, token); }
                catch (OperationCanceledException) { return PreviewCancelled(step, totalBytes, totalFiles, started); }
            }

            if (progress != null)
            {
                progress.Report(new MoveProgress
                {
                    Phase = MovePhase.Verifying, Percent = 95, CopiedBytes = totalBytes, TotalBytes = totalBytes,
                    FilesCopied = totalFiles, TotalFiles = totalFiles, BytesPerSecond = 0, Eta = null, Message = message
                });
            }
            try { await Task.Delay(600, token); }
            catch (OperationCanceledException) { return PreviewCancelled(step, totalBytes, totalFiles, started); }

            if (progress != null)
            {
                progress.Report(new MoveProgress
                {
                    Phase = MovePhase.Finalizing, Percent = 98, CopiedBytes = totalBytes, TotalBytes = totalBytes,
                    FilesCopied = totalFiles, TotalFiles = totalFiles, BytesPerSecond = 0, Eta = null, Message = message
                });
            }
            try { await Task.Delay(450, token); }
            catch (OperationCanceledException) { return PreviewCancelled(step, totalBytes, totalFiles, started); }

            if (progress != null)
            {
                progress.Report(new MoveProgress
                {
                    Phase = MovePhase.Done, Percent = 100, CopiedBytes = totalBytes, TotalBytes = totalBytes,
                    FilesCopied = totalFiles, TotalFiles = totalFiles, BytesPerSecond = 0, Eta = null, Message = message
                });
            }
            MoveResult result = new MoveResult();
            result.Success = true;
            result.SourcePath = step.SourcePath;
            result.DestinationPath = step.DestinationPath;
            result.TotalBytes = totalBytes;
            result.TotalFiles = totalFiles;
            result.Elapsed = DateTime.UtcNow - started;
            result.JunctionCreated = link;
            return result;
        }

        private static MoveResult PreviewCancelled(MoveStep step, long totalBytes, int totalFiles, DateTime started)
        {
            MoveResult cancelled = new MoveResult();
            cancelled.Cancelled = true;
            cancelled.SourcePath = step.SourcePath;
            cancelled.DestinationPath = step.DestinationPath;
            cancelled.TotalBytes = totalBytes;
            cancelled.TotalFiles = totalFiles;
            cancelled.Elapsed = DateTime.UtcNow - started;
            cancelled.Message = Loc.Get("Engine_Cancelled");
            return cancelled;
        }

        private void ApplyPreviewMoveResult(GameCardItem card, MoveResult result)
        {
            if (result == null || !result.Success || result.Cancelled) return;
            DetectedGame d = new DetectedGame();
            d.Definition = card.Definition;
            d.IsInstalled = true;
            d.IsPreview = true;
            d.InstallPath = result.DestinationPath;
            string playExe = card.Definition.PlayExe;
            if (!string.IsNullOrEmpty(playExe))
            {
                string name = LinuxPath.GetFileName(playExe);
                if (!string.IsNullOrEmpty(name)) d.ExePath = LinuxPath.Combine(result.DestinationPath, name);
            }
            // A launcher that lives inside the game folder travels with it; a shared launcher
            // (for example HoYoPlay in its own Wine prefix) stays where it is.
            string oldLauncher = card.LauncherPath;
            if (!string.IsNullOrEmpty(oldLauncher))
            {
                if (LinuxPath.IsSameOrInside(oldLauncher, card.InstallPath))
                {
                    string name = LinuxPath.GetFileName(oldLauncher);
                    if (!string.IsNullOrEmpty(name)) d.LauncherPath = LinuxPath.Combine(result.DestinationPath, name);
                }
                else
                {
                    d.LauncherPath = oldLauncher;
                }
            }
            DriveEntry drive = LinuxDrives.GetDriveForPath(SafeGetDrives(), result.DestinationPath);
            if (drive != null)
            {
                d.DriveRoot = drive.RootPath;
                d.DriveName = drive.Name;
            }
            if (result.JunctionCreated) d.LinkPaths.Add(result.SourcePath);
            card.ApplyDetection(d);
            card.ApplySize(result.TotalBytes);
            RefreshCardPlans(card);
        }

        private void RefreshGameCard(GameCardItem card, MoveResult result)
        {
            try
            {
                if (_env.IsPreview)
                {
                    ApplyPreviewMoveResult(card, result);
                    UpdateDriveStrip();
                    return;
                }
                List<DriveEntry> drives = SafeGetDrives();
                _drives.Clear();
                _drives.AddRange(drives);
                string custom;
                _customPaths.TryGetValue(card.Id, out custom);
                if (string.IsNullOrEmpty(custom)) custom = result.DestinationPath;
                LinuxSearchContext ctx = LinuxGameCatalog.BuildContext(_env, drives);
                DetectedGame detected = LinuxGameCatalog.Detect(card.Definition, ctx, custom);
                if (!detected.IsInstalled)
                {
                    // Should not happen (the destination is saved as the custom path); keep the card usable anyway.
                    detected = new DetectedGame();
                    detected.Definition = card.Definition;
                    detected.IsInstalled = true;
                    detected.InstallPath = result.DestinationPath;
                    detected.IsCustomPath = true;
                    if (result.JunctionCreated) detected.LinkPaths.Add(result.SourcePath);
                    string exe = LinuxPath.Combine(result.DestinationPath, card.Definition.PlayExe ?? string.Empty);
                    detected.ExePath = LinuxFolderScanner.EntryExists(exe) ? exe : null;
                    string launcher = card.Definition.LauncherExe;
                    if (!string.IsNullOrEmpty(launcher))
                    {
                        string launcherPath = LinuxPath.Combine(result.DestinationPath, launcher);
                        detected.LauncherPath = LinuxFolderScanner.EntryExists(launcherPath) ? launcherPath : null;
                    }
                    DriveEntry drive = LinuxDrives.GetDriveForPath(drives, result.DestinationPath);
                    if (drive != null)
                    {
                        detected.DriveRoot = drive.RootPath;
                        detected.DriveName = drive.Name;
                    }
                }
                card.ApplyDetection(detected);
                if (card.IsInstalled && result.TotalBytes > 0) card.ApplySize(result.TotalBytes);
                RefreshCardPlans(card);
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
            bool link = MoveJunctionToggle.IsEnabled && MoveJunctionToggle.IsChecked == true;
            List<MoveStep> steps = BuildSteps();
            if (steps.Count == 0) return;

            _isMoving = true;
            _moveCts = new CancellationTokenSource();
            _completedSteps.Clear();
            _currentStepId = 0;
            _lastDestination = null;
            ResultOverlay.IsVisible = false;
            ResultNoteBox.IsVisible = false;
            MoveOverlay.IsVisible = false;
            ProgressOverlay.IsVisible = true;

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
                    options.CreateJunction = link;
                    options.MarginBytes = LinuxMoveService.DefaultMarginBytes;
                    if (step.Game.LinkPaths != null)
                    {
                        foreach (string oldLink in step.Game.LinkPaths)
                        {
                            if (string.IsNullOrWhiteSpace(oldLink)) continue;
                            options.RepointLinkPaths.Add(oldLink);
                            options.AdditionalWatchPaths.Add(oldLink);
                        }
                    }

                    int stepId = ++_currentStepId;
                    ShowStepProgress(step, i + 1, steps.Count, link);
                    IProgress<MoveProgress> progress = new Progress<MoveProgress>(p =>
                    {
                        if (stepId == _currentStepId) OnMoveProgress(p);
                    });

                    MoveResult result;
                    try
                    {
                        // The Windows preview has no real POSIX disks: simulate the move so every
                        // overlay (progress, result, cancelled) can be checked without touching files.
                        if (_env.IsPreview) result = await RunPreviewMoveAsync(step, link, progress, _moveCts.Token);
                        else result = await _moveService.MoveAsync(options, progress, _moveCts.Token);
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
                    // Remember where the game lives now so it stays discoverable even without a symlink.
                    // (Nothing is persisted in preview mode: the sample data is static.)
                    if (!_env.IsPreview)
                    {
                        try { _settings.SaveCustomPath(step.Game.Id, result.DestinationPath); }
                        catch { }
                    }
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
                ProgressOverlay.IsVisible = false;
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
                EvictionSection.IsVisible = false;
            }
            finally
            {
                _buildingTargets = false;
                _buildingEvictions = false;
            }

            if (_closeAfterCancel)
            {
                _allowClose = true;
                Close();
                return;
            }

            // In preview mode the cards already hold the simulated final state; a rescan would
            // reload the static sample data and undo it.
            if (!_env.IsPreview) await RescanAsync(false);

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
                    evicted.Add("\u2022 " + cs.Step.Game.Title + "  \u2192  " + cs.Result.DestinationPath + (cs.Result.JunctionCreated ? Loc.Format("Lx_Result_StepLink", cs.Step.SourcePath) : Loc.Get("Lx_Result_StepNoLink")));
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
                    done.Add("\u2022 " + cs.Step.Game.Title + "  \u2192  " + cs.Result.DestinationPath + (cs.Result.JunctionCreated ? Loc.Format("Lx_Result_StepLink", cs.Step.SourcePath) : Loc.Get("Lx_Result_StepNoLink")));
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
            ResultNoteBox.IsVisible = !string.IsNullOrEmpty(note);
            ResultSecondaryButton.IsVisible = false;

            if (kind == ResultKind.Success && lastResult != null)
            {
                SetResultIcon(OkBg, OkBorder, "\u2713", OkIcon);
                ResultTitle.Text = Loc.Get("Result_TitleSuccess");
                ResultSubtitle.Text = steps.Count > 1
                    ? Loc.Format("Result_SubtitleMulti", steps.Count, mainGame.Title, lastResult.DestinationPath)
                    : (string.IsNullOrEmpty(lastResult.Message) ? Loc.Get("Result_SubtitleSingle") : lastResult.Message);
                ResultFromText.Text = lastResult.SourcePath;
                ResultToText.Text = lastResult.DestinationPath;
                ResultSizeText.Text = Loc.Format("Result_SizeFiles", LinuxPath.FormatBytes(lastResult.TotalBytes), LinuxPath.FormatCount(lastResult.TotalFiles));
                ResultTimeText.Text = FormatElapsed(lastResult.Elapsed);
                ResultJunctionText.Text = lastResult.JunctionCreated
                    ? Loc.Format("Lx_Result_LinkCreated", lastResult.SourcePath)
                    : Loc.Get("Lx_Result_NoLink");
                ResultDetailsPanel.IsVisible = true;
                ResultPrimaryButton.Content = Loc.Get("Result_OpenDestination");
                ResultSecondaryButton.Content = Loc.Get("Common_Back");
                ResultSecondaryButton.IsVisible = true;
            }
            else if (kind == ResultKind.Cancelled)
            {
                SetResultIcon(UiUtil.Brush(58, 46, 23), UiUtil.Brush(107, 83, 41), "\u26A0", CancelIcon);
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
                ResultDetailsPanel.IsVisible = false;
                ResultPrimaryButton.Content = Loc.Get("Common_Back");
            }
            else
            {
                SetResultIcon(WarnBg, WarnBorder, "\u2715", ErrorIcon);
                ResultTitle.Text = Loc.Get("Result_TitleFailed");
                ResultSubtitle.Text = string.IsNullOrEmpty(errorMessage) ? Loc.Get("Result_UnknownError") : errorMessage;
                ResultDetailsPanel.IsVisible = false;
                ResultPrimaryButton.Content = Loc.Get("Common_Back");
            }
            ResultOverlay.IsVisible = true;
        }

        private void SetResultIcon(IBrush background, IBrush border, string glyph, IBrush foreground)
        {
            ResultIconBorder.Background = background;
            ResultIconBorder.BorderBrush = border;
            ResultIconText.Text = glyph;
            ResultIconText.Foreground = foreground;
        }

        private static string FormatElapsed(TimeSpan elapsed)
        {
            if (elapsed.TotalSeconds < 1) return Loc.Format("Result_ElapsedSeconds", elapsed.TotalSeconds.ToString("0.0"));
            return LinuxPath.FormatDuration(elapsed);
        }

        // ==================================================================
        // Progress overlay
        // ==================================================================

        private void ShowStepProgress(MoveStep step, int number, int total, bool link)
        {
            ProgressKicker.Text = Loc.Format("Progress_Kicker", number, total);
            ProgressStepText.Text = step.Game.Title + (step.IsEviction ? Loc.Get("Progress_StepEvict") : Loc.Get("Progress_StepMain"));
            ProgressTitle.Text = Loc.Format("Progress_Moving", step.Game.Title);
            ProgressPaths.Text = step.SourcePath + "   \u2192   " + step.DestinationPath +
                                 (link ? Loc.Get("Lx_Progress_PathLink") : Loc.Get("Lx_Progress_PathNoLink"));
            ProgressPercent.Text = "0%";
            MainProgressBar.Value = 0;
            ProgressPhaseText.Text = Loc.Get("Progress_Checking");
            ProgressSubPhaseText.Text = Loc.Get("Progress_CheckingDetail");
            ProgressCopiedText.Text = "0 B / " + LinuxPath.FormatBytes(step.Game.SizeBytes);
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
            MainProgressBar.Value = percent;
            int shownPercent = (int)Math.Floor(percent + 0.0001);
            if (shownPercent > 100) shownPercent = 100;
            if (shownPercent < 0) shownPercent = 0;
            ProgressPercent.Text = shownPercent + "%";

            ProgressCopiedText.Text = LinuxPath.FormatBytes(p.CopiedBytes) + " / " + LinuxPath.FormatBytes(p.TotalBytes);
            ProgressFilesText.Text = Loc.Format("Progress_FilesOf", LinuxPath.FormatCount(p.FilesCopied), LinuxPath.FormatCount(p.TotalFiles));
            ProgressSpeedText.Text = p.BytesPerSecond > 0 ? LinuxPath.FormatBytes((long)p.BytesPerSecond) + "/s" : "\u2014";
            ProgressEtaText.Text = p.Eta.HasValue && p.Phase == MovePhase.Copying ? LinuxPath.FormatDuration(p.Eta.Value) : "\u2014";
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
                if (_env.IsPreview)
                {
                    ResultOverlay.IsVisible = false;
                    return;
                }
                if (Directory.Exists(destination))
                {
                    string error;
                    if (!LinuxLauncher.OpenFolder(destination, out error))
                    {
                        _ = ShowMessageAsync(Loc.Format("Result_OpenFolderFailed", error), false);
                    }
                }
                else
                {
                    _ = ShowMessageAsync(Loc.Format("Result_DestinationMissing", destination), false);
                }
                return;
            }
            ResultOverlay.IsVisible = false;
        }

        private void ResultSecondaryButton_Click(object sender, RoutedEventArgs e)
        {
            ResultOverlay.IsVisible = false;
        }

        // ==================================================================
        // Message overlay (replaces MessageBox)
        // ==================================================================

        public void ReportUnexpectedError(Exception exception)
        {
            try
            {
                string detail = exception != null ? exception.Message : "?";
                _ = ShowMessageAsync(Loc.Format("Msg_UnexpectedError", detail), false);
            }
            catch { }
        }

        private Task<bool> ShowMessageAsync(string text, bool yesNo)
        {
            if (_messageTcs != null)
            {
                TaskCompletionSource<bool> previous = _messageTcs;
                _messageTcs = null;
                previous.TrySetResult(false);
            }
            TaskCompletionSource<bool> tcs = new TaskCompletionSource<bool>();
            _messageTcs = tcs;
            MessageText.Text = text ?? string.Empty;
            MessageYesButton.IsVisible = yesNo;
            MessageNoButton.IsVisible = yesNo;
            MessageOkButton.IsVisible = !yesNo;
            MessageOverlay.IsVisible = true;
            try
            {
                if (yesNo) MessageYesButton.Focus();
                else MessageOkButton.Focus();
            }
            catch { }
            return tcs.Task;
        }

        private void CloseMessage(bool result)
        {
            MessageOverlay.IsVisible = false;
            TaskCompletionSource<bool> tcs = _messageTcs;
            _messageTcs = null;
            if (tcs != null) tcs.TrySetResult(result);
        }

        private void MessageOk_Click(object sender, RoutedEventArgs e)
        {
            CloseMessage(true);
        }

        private void MessageYes_Click(object sender, RoutedEventArgs e)
        {
            CloseMessage(true);
        }

        private void MessageNo_Click(object sender, RoutedEventArgs e)
        {
            CloseMessage(false);
        }

        // ==================================================================
        // Path dialog (replaces the WinForms folder browser)
        // ==================================================================

        private string ExpandHome(string path)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            string home = _env.IsPreview ? PreviewData.PreviewHome : _env.HomeDir;
            if (path == "~") return home;
            if (path.StartsWith("~/", StringComparison.Ordinal)) return LinuxPath.Combine(home, path.Substring(2));
            return path;
        }

        private void OpenPathDialog(GameCardItem card)
        {
            _pathDialogCard = card;
            PathDialogTitle.Text = Loc.Format("Lx_PathDialog_Title", card.Title);
            PathDialogHelp.Text = Loc.Format("Lx_PathDialog_Help", card.Title, string.Join(Loc.Get("Common_Or"), card.Definition.MarkerFiles));
            PathDialogInput.Text = card.IsInstalled ? card.InstallPath : string.Empty;
            PathOverlay.IsVisible = true;
            PathDialogInput.Focus();
            PathDialogInput.SelectAll();
        }

        private void ClosePathDialog()
        {
            PathOverlay.IsVisible = false;
            _pathDialogCard = null;
        }

        private void PathDialogCancel_Click(object sender, RoutedEventArgs e)
        {
            ClosePathDialog();
        }

        private async void PathDialogBrowse_Click(object sender, RoutedEventArgs e)
        {
            GameCardItem card = _pathDialogCard;
            if (card == null) return;
            IStorageFolder startFolder = null;
            try
            {
                string start = ExpandHome((PathDialogInput.Text ?? string.Empty).Trim());
                if (start.Length > 0 && !_env.IsPreview && Directory.Exists(start))
                {
                    startFolder = await StorageProvider.TryGetFolderFromPathAsync(start);
                }
            }
            catch { }
            try
            {
                IReadOnlyList<IStorageFolder> folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = Loc.Format("Lx_PathDialog_Title", card.Title),
                    AllowMultiple = false,
                    SuggestedStartLocation = startFolder
                });
                if (folders == null || folders.Count == 0) return;
                string local = folders[0].TryGetLocalPath();
                if (!string.IsNullOrEmpty(local)) PathDialogInput.Text = local;
            }
            catch (Exception ex)
            {
                _ = ShowMessageAsync(Loc.Format("Msg_CannotOpen", "folder picker", ex.Message), false);
            }
        }

        private async void PathDialogUse_Click(object sender, RoutedEventArgs e)
        {
            GameCardItem card = _pathDialogCard;
            if (card == null) return;
            string raw = (PathDialogInput.Text ?? string.Empty).Trim();
            string expanded = ExpandHome(raw);

            if (expanded.Length == 0 || !expanded.StartsWith("/", StringComparison.Ordinal))
            {
                _ = ShowMessageAsync(Loc.Format("Msg_InvalidFolderPath", raw), false);
                return;
            }

            if (_env.IsPreview)
            {
                // Preview data never touches the disk: accept any POSIX path that is not the root.
                string trimmed = expanded.TrimEnd('/');
                if (trimmed.Length == 0)
                {
                    _ = ShowMessageAsync(Loc.Get("Msg_ChooseFolderNotDrive"), false);
                    return;
                }
                await AcceptCustomPathAsync(card, trimmed);
                return;
            }

            string normalized;
            try { normalized = LinuxPath.NormalizeDirectory(expanded); }
            catch (Exception ex)
            {
                _ = ShowMessageAsync(Loc.Format("Msg_InvalidFolderPath", ex.Message), false);
                return;
            }
            if (!normalized.StartsWith("/", StringComparison.Ordinal))
            {
                _ = ShowMessageAsync(Loc.Format("Msg_InvalidFolderPath", raw), false);
                return;
            }
            if (LinuxPath.IsRoot(normalized))
            {
                _ = ShowMessageAsync(Loc.Get("Msg_ChooseFolderNotDrive"), false);
                return;
            }
            string marker;
            if (!LinuxGameCatalog.IsValidGameFolder(card.Definition, normalized, out marker))
            {
                _ = ShowMessageAsync(Loc.Format("Msg_NotValidGameFolder", card.Title, string.Join(Loc.Get("Common_Or"), card.Definition.MarkerFiles)), false);
                return;
            }
            await AcceptCustomPathAsync(card, normalized);
        }

        private async Task AcceptCustomPathAsync(GameCardItem card, string path)
        {
            try { _settings.SaveCustomPath(card.Id, path); }
            catch { }
            _customPaths[card.Id] = path;
            ClosePathDialog();
            await RescanAsync(false);
        }

        // ==================================================================
        // Launch command dialog
        // ==================================================================

        private void CommandButton_Click(object sender, RoutedEventArgs e)
        {
            GameCardItem card = CardFromSender(sender);
            if (card == null || _isMoving || MoveOverlay.IsVisible || !card.IsInstalled) return;
            OpenCommandDialog(card);
        }

        private void OpenCommandDialog(GameCardItem card)
        {
            _commandDialogCard = card;
            CommandDialogTitle.Text = Loc.Format("Lx_Command_Title", card.Title);
            string saved;
            if (!_launchCommands.TryGetValue(card.Id, out saved)) saved = string.Empty;
            CommandDialogInput.Text = saved;
            LaunchPlan auto = LinuxLauncher.BuildAutomatic(card.Definition, card.Detected, _launchCtx, _launcherMode);
            string autoText = auto != null && !auto.IsNone ? auto.Summary : Loc.Get("Lx_Command_AutoNone");
            CommandAutoText.Text = Loc.Format("Lx_Command_AutoLabel", autoText);
            CommandOverlay.IsVisible = true;
            CommandDialogInput.Focus();
            CommandDialogInput.SelectAll();
        }

        private void CloseCommandDialog()
        {
            CommandOverlay.IsVisible = false;
            _commandDialogCard = null;
        }

        private void CommandClose_Click(object sender, RoutedEventArgs e)
        {
            CloseCommandDialog();
        }

        private void CommandClear_Click(object sender, RoutedEventArgs e)
        {
            CommandDialogInput.Text = string.Empty;
            CommandDialogInput.Focus();
        }

        private void CommandSave_Click(object sender, RoutedEventArgs e)
        {
            GameCardItem card = _commandDialogCard;
            if (card == null) return;
            string command = (CommandDialogInput.Text ?? string.Empty).Trim();
            try { _settings.SaveLaunchCommand(card.Id, command); }
            catch { }
            if (command.Length == 0) _launchCommands.Remove(card.Id);
            else _launchCommands[card.Id] = command;
            CloseCommandDialog();
            RefreshCardPlans(card);
        }

        // ==================================================================
        // Closing safely
        // ==================================================================

        private void Window_Closing(object sender, WindowClosingEventArgs e)
        {
            if (_allowClose)
            {
                ShutdownWatchers();
                return;
            }

            if (_isMoving)
            {
                e.Cancel = true;
                if (!_closePromptOpen)
                {
                    _closePromptOpen = true;
                    Dispatcher.UIThread.Post(async () =>
                    {
                        bool yes = false;
                        try { yes = await ShowMessageAsync(Loc.Get("Msg_MoveStillRunning"), true); }
                        finally { _closePromptOpen = false; }
                        if (yes)
                        {
                            _closeAfterCancel = true;
                            try { if (_moveCts != null) _moveCts.Cancel(); } catch { }
                        }
                    });
                }
                return;
            }

            ShutdownWatchers();
        }

        private void ShutdownWatchers()
        {
            if (_runningTimer != null) { _runningTimer.Stop(); _runningTimer = null; }
            if (_backgroundTimer != null) { _backgroundTimer.Stop(); _backgroundTimer = null; }
            try { _lifetimeCts.Cancel(); } catch { }
            CancelScan();
        }
    }
}
