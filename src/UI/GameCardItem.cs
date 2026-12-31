using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AnimeGamesLauncher.Core;

namespace AnimeGamesLauncher.UI
{
    /// <summary>
    /// View model for one game card on the library screen.
    /// </summary>
    public sealed class GameCardItem : INotifyPropertyChanged
    {
        private static readonly Brush NotInstalledBg = UiUtil.Brush(36, 49, 74);
        private static readonly Brush NotInstalledFg = UiUtil.Brush(183, 196, 220);
        private static readonly Brush InstalledBg = UiUtil.Brush(18, 66, 50);
        private static readonly Brush InstalledFg = UiUtil.Brush(126, 236, 193);
        private static readonly Brush LinkedBg = UiUtil.Brush(74, 53, 19);
        private static readonly Brush LinkedFg = UiUtil.Brush(255, 214, 138);
        private static readonly Brush RunningBg = UiUtil.Brush(21, 66, 100);
        private static readonly Brush RunningFg = UiUtil.Brush(164, 220, 255);

        private DetectedGame _detected;
        private long _sizeBytes;
        private bool _sizeKnown;
        private bool _isRunning;
        private bool _launcherMode;

        public GameCardItem(GameDefinition definition)
        {
            Definition = definition;
            BannerBrush = UiUtil.Gradient(definition.Color1, definition.Color2);
            EmblemRingBrush = UiUtil.Hex(definition.Color1);
            BannerImage = LoadArtwork(definition.Id);
            _detected = new DetectedGame { Definition = definition, IsInstalled = false };
        }

        /// <summary>Official key artwork shown at the top of the card (embedded resource Assets/games/&lt;id&gt;.jpg).</summary>
        public ImageSource BannerImage { get; private set; }

        /// <summary>Artwork is shown at full strength when installed and dimmed when the game is not installed.</summary>
        public double ArtworkOpacity { get { return _detected.IsInstalled ? 1.0 : 0.55; } }

        private static ImageSource LoadArtwork(string id)
        {
            try
            {
                BitmapImage image = new BitmapImage();
                image.BeginInit();
                image.UriSource = new Uri("pack://application:,,,/Assets/games/" + id + ".jpg", UriKind.Absolute);
                image.DecodePixelWidth = 640; // the card banner is 314 wide; this keeps memory low
                image.CacheOption = BitmapCacheOption.OnLoad;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch
            {
                // Fall back to the plain gradient banner if an artwork file is ever missing.
                return null;
            }
        }

        public GameDefinition Definition { get; private set; }
        public string Id { get { return Definition.Id; } }
        public string PlayAutomationId { get { return "Play_" + Definition.Id; } }
        public string MoveAutomationId { get { return "Move_" + Definition.Id; } }
        public string LauncherAutomationId { get { return "Launcher_" + Definition.Id; } }
        public string FindAutomationId { get { return "Find_" + Definition.Id; } }
        public string Title { get { return Definition.Title; } }
        public string Publisher { get { return Definition.Publisher; } }
        public string Emblem { get { return Definition.Emblem; } }
        public string LauncherLabel { get { return Definition.LauncherLabel; } }
        public LinearGradientBrush BannerBrush { get; private set; }
        public SolidColorBrush EmblemRingBrush { get; private set; }

        public DetectedGame Detected { get { return _detected; } }
        public bool IsInstalled { get { return _detected.IsInstalled; } }
        public bool IsRunning { get { return _isRunning; } }
        public bool SizeKnown { get { return _sizeKnown; } }
        public long SizeBytes { get { return _sizeBytes; } }
        public string InstallPath { get { return _detected.IsInstalled ? _detected.InstallPath : null; } }
        public string DriveRoot { get { return _detected.DriveRoot; } }
        public string FolderName { get { return _detected.FolderName; } }
        public IList<string> LinkPaths { get { return _detected.LinkPaths; } }
        public string ExePath { get { return _detected.ExePath; } }
        public string LauncherPath { get { return _detected.LauncherPath; } }

        public Visibility PlayIconVisibility { get { return CanPlay ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility InstalledVisibility { get { return IsInstalled ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility NotInstalledVisibility { get { return IsInstalled ? Visibility.Collapsed : Visibility.Visible; } }
        public Visibility LinkVisibility { get { return _detected.IsInstalled && _detected.LinkPaths.Count > 0 ? Visibility.Visible : Visibility.Collapsed; } }
        public Visibility LauncherVisibility { get { return SecondaryActionVisibility; } }
        public Visibility CardLinkVisibility { get { return LinkVisibility; } }

        public string LinkText
        {
            get
            {
                if (!_detected.IsInstalled || _detected.LinkPaths.Count == 0) return string.Empty;
                return "Pautan: " + string.Join("  ·  ", _detected.LinkPaths);
            }
        }

        public string LinkToolTip
        {
            get
            {
                if (_detected.LinkPaths.Count == 0) return null;
                return "Junction lama yang masih menunjuk ke lokasi sebenar:\n" + string.Join("\n", _detected.LinkPaths);
            }
        }

        public string PathText
        {
            get { return _detected.IsInstalled ? _detected.InstallPath : "Tidak dijumpai di drive tempatan"; }
        }

        public string PathToolTip
        {
            get { return _detected.IsInstalled ? _detected.InstallPath : null; }
        }

        public string SizeText
        {
            get
            {
                if (!_detected.IsInstalled) return "—";
                if (!_sizeKnown) return "Mengira saiz…";
                return PathUtil.FormatBytes(_sizeBytes);
            }
        }

        public string StatusText
        {
            get
            {
                if (!_detected.IsInstalled) return "Belum dipasang";
                if (_isRunning) return "Sedang berjalan";
                if (_detected.LinkPaths.Count > 0) return "Pautan junction";
                return "Dipasang";
            }
        }

        public Brush StatusBackground
        {
            get
            {
                if (!_detected.IsInstalled) return NotInstalledBg;
                if (_isRunning) return RunningBg;
                if (_detected.LinkPaths.Count > 0) return LinkedBg;
                return InstalledBg;
            }
        }

        public Brush StatusForeground
        {
            get
            {
                if (!_detected.IsInstalled) return NotInstalledFg;
                if (_isRunning) return RunningFg;
                if (_detected.LinkPaths.Count > 0) return LinkedFg;
                return InstalledFg;
            }
        }

        /// <summary>True when the primary button should open the official launcher instead of the game exe.</summary>
        public bool UsesLauncher { get { return _launcherMode && HasLauncher; } }
        public bool LauncherMode { get { return _launcherMode; } }
        public bool HasLauncher { get { return !string.IsNullOrEmpty(_detected.LauncherPath) && File.Exists(_detected.LauncherPath); } }
        public bool HasGameExe { get { return _detected.IsInstalled && !string.IsNullOrEmpty(_detected.ExePath) && File.Exists(_detected.ExePath); } }

        /// <summary>Short launcher caption for the primary button: "Buka Launcher Silver Palace" becomes "Buka Silver Palace".</summary>
        public string PrimaryActionText
        {
            get
            {
                if (_isRunning) return "Sedang berjalan";
                if (!UsesLauncher) return "Main";
                string label = Definition.LauncherLabel ?? "Buka launcher";
                return label.Replace("Buka Launcher ", "Buka ");
            }
        }

        public string PlayButtonText { get { return PrimaryActionText; } }

        public string PlayIconGlyph { get { return UsesLauncher ? "\uE8A7" : "\uE768"; } }

        public string PlayToolTip
        {
            get
            {
                if (!UsesLauncher) return "Lancarkan game";
                return (Definition.LauncherLabel ?? "Buka launcher") + " \u2014 untuk main, pasang atau kemas kini game";
            }
        }

        /// <summary>Primary (play) button: opens the launcher in wrapper mode, otherwise the game exe.</summary>
        public bool CanPlay
        {
            get
            {
                if (_isRunning) return false;
                if (UsesLauncher) return true; // the launcher can also install or update the game
                return HasGameExe;
            }
        }

        /// <summary>Direct exe launch: always available when the game exe exists and the game is not running.</summary>
        public bool CanPlayDirect { get { return !_isRunning && HasGameExe; } }

        /// <summary>Ghost button: "Main terus" in wrapper mode, the launcher caption in direct mode.</summary>
        public string SecondaryActionText { get { return _launcherMode ? "Main terus" : (Definition.LauncherLabel ?? "Buka launcher"); } }

        public Visibility SecondaryActionVisibility
        {
            get
            {
                if (_launcherMode) return CanPlayDirect ? Visibility.Visible : Visibility.Collapsed;
                return HasLauncher && !_isRunning ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        public string SecondaryToolTip
        {
            get
            {
                if (_launcherMode) return "Lancar terus fail exe game tanpa melalui launcher (kemas kini dibuat melalui launcher sahaja)";
                return "Buka launcher rasmi game ini";
            }
        }

        public void SetLauncherMode(bool launcherMode)
        {
            if (_launcherMode == launcherMode) return;
            _launcherMode = launcherMode;
            Raise("LauncherMode");
            Raise("UsesLauncher");
            RaisePrimaryActions();
        }

        public bool CanMove
        {
            get { return _detected.IsInstalled && _sizeKnown && !_isRunning && _sizeBytes > 0; }
        }

        public string FindFolderButtonText { get { return _detected.IsInstalled ? "Tukar lokasi…" : "Cari folder…"; } }

        public void ApplyDetection(DetectedGame detected)
        {
            DetectedGame next = detected ?? new DetectedGame { Definition = Definition, IsInstalled = false };
            bool pathChanged = !_detected.IsInstalled || !next.IsInstalled ||
                               !string.Equals(_detected.InstallPath, next.InstallPath, StringComparison.OrdinalIgnoreCase);
            _detected = next;
            if (!_detected.IsInstalled)
            {
                _sizeKnown = false;
                _sizeBytes = 0;
                _isRunning = false;
            }
            else if (pathChanged)
            {
                // A different folder: the old size no longer describes it.
                _sizeKnown = false;
                _sizeBytes = 0;
            }
            RaiseAll();
        }

        /// <summary>Forget the cached size so it is counted again.</summary>
        public void ResetSize()
        {
            if (!_sizeKnown && _sizeBytes == 0) return;
            _sizeKnown = false;
            _sizeBytes = 0;
            RaiseAll();
        }

        public void ApplySize(long bytes)
        {
            _sizeBytes = bytes;
            _sizeKnown = true;
            RaiseAll();
        }

        public void SetRunning(bool running)
        {
            if (_isRunning == running) return;
            _isRunning = running;
            Raise("IsRunning");
            Raise("StatusText");
            Raise("StatusBackground");
            Raise("StatusForeground");
            RaisePrimaryActions();
            Raise("CanMove");
        }

        private void RaisePrimaryActions()
        {
            string[] names =
            {
                "PrimaryActionText", "PlayButtonText", "PlayIconGlyph", "PlayIconVisibility", "PlayToolTip",
                "CanPlay", "CanPlayDirect", "SecondaryActionText", "SecondaryActionVisibility",
                "SecondaryToolTip", "LauncherVisibility"
            };
            foreach (string name in names) Raise(name);
        }

        private void RaiseAll()
        {
            string[] names =
            {
                "Detected", "IsInstalled", "InstallPath", "DriveRoot", "FolderName", "LinkPaths", "ExePath", "LauncherPath",
                "HasLauncher", "HasGameExe", "UsesLauncher",
                "InstalledVisibility", "NotInstalledVisibility", "LinkVisibility", "CardLinkVisibility",
                "LinkText", "LinkToolTip", "PathText", "PathToolTip", "SizeText", "StatusText", "StatusBackground", "StatusForeground",
                "FindFolderButtonText", "SizeKnown", "SizeBytes", "CanMove", "ArtworkOpacity"
            };
            foreach (string name in names) Raise(name);
            RaisePrimaryActions();
        }

        private void Raise(string name)
        {
            PropertyChanged(this, new PropertyChangedEventArgs(name));
        }

        public event PropertyChangedEventHandler PropertyChanged = delegate { };
    }
}
