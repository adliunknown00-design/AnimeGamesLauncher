using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using AnimeGamesLauncher.Core;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AnimeGamesLauncher.Linux.UI
{
    /// <summary>
    /// View model for one game card on the library screen (Linux edition).
    /// The launch plans come from <see cref="LinuxLauncher"/>: a custom command, Steam, Wine + launcher or Wine + exe.
    /// </summary>
    public sealed class GameCardItem : INotifyPropertyChanged
    {
        private static readonly IBrush NotInstalledBg = UiUtil.Brush(36, 49, 74);
        private static readonly IBrush NotInstalledFg = UiUtil.Brush(183, 196, 220);
        private static readonly IBrush InstalledBg = UiUtil.Brush(18, 66, 50);
        private static readonly IBrush InstalledFg = UiUtil.Brush(126, 236, 193);
        private static readonly IBrush LinkedBg = UiUtil.Brush(74, 53, 19);
        private static readonly IBrush LinkedFg = UiUtil.Brush(255, 214, 138);
        private static readonly IBrush RunningBg = UiUtil.Brush(21, 66, 100);
        private static readonly IBrush RunningFg = UiUtil.Brush(164, 220, 255);

        private DetectedGame _detected;
        private long _sizeBytes;
        private bool _sizeKnown;
        private bool _isRunning;
        private bool _launcherMode;
        private LaunchPlan _primaryPlan;
        private LaunchPlan _secondaryPlan;
        private string _customCommand = string.Empty;

        public GameCardItem(GameDefinition definition)
        {
            Definition = definition;
            BannerBrush = UiUtil.Gradient(definition.Color1, definition.Color2);
            EmblemRingBrush = UiUtil.Hex(definition.Color1);
            BannerImage = LoadArtwork(definition.Id);
            _detected = new DetectedGame { Definition = definition, IsInstalled = false };
        }

        /// <summary>Official key artwork shown at the top of the card (embedded resource Assets/games/&lt;id&gt;.jpg).</summary>
        public Bitmap BannerImage { get; private set; }

        /// <summary>Artwork is shown at full strength when installed and dimmed when the game is not installed.</summary>
        public double ArtworkOpacity { get { return _detected.IsInstalled ? 1.0 : 0.55; } }

        private static Bitmap LoadArtwork(string id)
        {
            try
            {
                using (Stream stream = AssetLoader.Open(new Uri("avares://AnimeGamesLauncher.Linux/Assets/games/" + id + ".jpg")))
                {
                    // The card banner is 314 wide; this keeps memory low.
                    return Bitmap.DecodeToWidth(stream, 640);
                }
            }
            catch
            {
                // Fall back to the plain gradient banner if an artwork file is ever missing.
                return null;
            }
        }

        public GameDefinition Definition { get; private set; }
        public string Id { get { return Definition.Id; } }
        public string Title { get { return Definition.Title; } }
        public string Publisher { get { return Definition.Publisher; } }
        public string Emblem { get { return Definition.Emblem; } }

        public string LauncherLabel
        {
            get
            {
                if (Loc.IsEnglish && !string.IsNullOrEmpty(Definition.LauncherLabelEn)) return Definition.LauncherLabelEn;
                return Definition.LauncherLabel;
            }
        }

        public IBrush BannerBrush { get; private set; }
        public IBrush EmblemRingBrush { get; private set; }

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
        public string SteamAppId { get { return _detected.SteamAppId; } }

        public LaunchPlan PrimaryPlan { get { return _primaryPlan; } }
        public LaunchPlan SecondaryPlan { get { return _secondaryPlan; } }
        public bool HasCustomCommand { get { return !string.IsNullOrWhiteSpace(_customCommand); } }

        public bool PlayIconVisible { get { return CanPlay; } }
        public bool InstalledVisible { get { return IsInstalled; } }
        public bool NotInstalledVisible { get { return !IsInstalled; } }
        public bool LinkVisible { get { return _detected.IsInstalled && _detected.LinkPaths.Count > 0; } }
        public bool CommandVisible { get { return _detected.IsInstalled; } }

        public string LinkText
        {
            get
            {
                if (!_detected.IsInstalled || _detected.LinkPaths.Count == 0) return string.Empty;
                return Loc.Format("Lx_Card_LinkText", string.Join("  \u00b7  ", _detected.LinkPaths));
            }
        }

        public string LinkToolTip
        {
            get
            {
                if (_detected.LinkPaths.Count == 0) return null;
                return Loc.Format("Lx_Card_LinkTip", string.Join("\n", _detected.LinkPaths));
            }
        }

        public string PathText
        {
            get { return _detected.IsInstalled ? _detected.InstallPath : Loc.Get("Lx_Card_NotFound"); }
        }

        public string PathToolTip
        {
            get { return _detected.IsInstalled ? _detected.InstallPath : null; }
        }

        public string SizeText
        {
            get
            {
                if (!_detected.IsInstalled) return "\u2014";
                if (!_sizeKnown) return Loc.Get("Card_CountingSize");
                return LinuxPath.FormatBytes(_sizeBytes);
            }
        }

        public string StatusText
        {
            get
            {
                if (!_detected.IsInstalled) return Loc.Get("Card_StatusNotInstalled");
                if (_isRunning) return Loc.Get("Card_StatusRunning");
                if (_detected.LinkPaths.Count > 0) return Loc.Get("Lx_Card_LinkBadge");
                return Loc.Get("Card_StatusInstalled");
            }
        }

        public IBrush StatusBackground
        {
            get
            {
                if (!_detected.IsInstalled) return NotInstalledBg;
                if (_isRunning) return RunningBg;
                if (_detected.LinkPaths.Count > 0) return LinkedBg;
                return InstalledBg;
            }
        }

        public IBrush StatusForeground
        {
            get
            {
                if (!_detected.IsInstalled) return NotInstalledFg;
                if (_isRunning) return RunningFg;
                if (_detected.LinkPaths.Count > 0) return LinkedFg;
                return InstalledFg;
            }
        }

        /// <summary>Main button opens the official launcher (wrapper mode, Wine launcher plan) instead of the game itself.</summary>
        public bool UsesLauncher
        {
            get { return _launcherMode && _primaryPlan != null && _primaryPlan.Kind == LaunchKind.WineLauncher; }
        }

        public bool LauncherMode { get { return _launcherMode; } }

        /// <summary>Short launcher caption for the primary button: "Buka Launcher Silver Palace" becomes "Buka Silver Palace".</summary>
        private string LauncherCaption()
        {
            string label = LauncherLabel ?? Loc.Get("Card_OpenLauncher");
            if (Loc.IsEnglish)
            {
                if (label.StartsWith("Open Launcher ", StringComparison.OrdinalIgnoreCase))
                    return "Open " + label.Substring("Open Launcher ".Length);
                if (label.StartsWith("Open ", StringComparison.OrdinalIgnoreCase) &&
                    label.EndsWith(" Launcher", StringComparison.OrdinalIgnoreCase))
                    return label.Substring(0, label.Length - " Launcher".Length);
                return label;
            }
            return label.Replace("Buka Launcher ", "Buka ");
        }

        public string PrimaryActionText
        {
            get
            {
                if (_isRunning) return Loc.Get("Card_StatusRunning");
                if (_primaryPlan == null || _primaryPlan.IsNone) return Loc.Get("Card_Play");
                if (UsesLauncher) return LauncherCaption();
                return Loc.Get("Card_Play");
            }
        }

        public string PlayButtonText { get { return PrimaryActionText; } }

        /// <summary>Primary (play) button: enabled when the game is installed, not running and a launch method exists.</summary>
        public bool CanPlay
        {
            get
            {
                if (!_detected.IsInstalled || _isRunning) return false;
                return _primaryPlan != null && !_primaryPlan.IsNone;
            }
        }

        public string PlayToolTip
        {
            get
            {
                if (_isRunning) return Loc.Get("Card_StatusRunning");
                if (_primaryPlan != null && !_primaryPlan.IsNone)
                {
                    return string.IsNullOrEmpty(_primaryPlan.Command) ? Loc.Get("Card_PlayTip") : _primaryPlan.Command;
                }
                if (!_detected.IsInstalled) return Loc.Get("Card_StatusNotInstalled");
                return Loc.Get("Card_PlayTip");
            }
        }

        /// <summary>Ghost button: "Main terus" in wrapper mode, the launcher caption in direct mode.</summary>
        public string SecondaryActionText
        {
            get
            {
                if (_launcherMode) return Loc.Get("Card_PlayDirect");
                return LauncherLabel ?? Loc.Get("Card_OpenLauncher");
            }
        }

        public bool SecondaryVisible
        {
            get
            {
                if (!_detected.IsInstalled || _isRunning) return false;
                return _secondaryPlan != null && !_secondaryPlan.IsNone;
            }
        }

        public string SecondaryToolTip
        {
            get
            {
                if (_secondaryPlan != null && !_secondaryPlan.IsNone && !string.IsNullOrEmpty(_secondaryPlan.Command))
                {
                    string caption = _launcherMode ? Loc.Get("Card_PlayDirectTip") : Loc.Get("Card_OpenLauncherTip");
                    return caption + "\n" + _secondaryPlan.Command;
                }
                return _launcherMode ? Loc.Get("Card_PlayDirectTip") : Loc.Get("Card_OpenLauncherTip");
            }
        }

        public string CommandButtonText { get { return Loc.Get("Lx_Card_Command"); } }

        public string CommandToolTip
        {
            get
            {
                if (HasCustomCommand) return Loc.Format("Lx_Card_CommandSetTip", _customCommand.Trim());
                return Loc.Format("Lx_Card_CommandTip", Title);
            }
        }

        public string FindFolderButtonText { get { return Loc.Get(_detected.IsInstalled ? "Card_ChangeLocation" : "Card_FindFolder"); } }

        public bool CanMove
        {
            get { return _detected.IsInstalled && _sizeKnown && !_isRunning && _sizeBytes > 0; }
        }

        /// <summary>Re-read every localized caption after the interface language changes.</summary>
        public void RefreshLanguage()
        {
            RaiseAll();
            Raise("LauncherLabel");
        }

        public void SetLauncherMode(bool launcherMode)
        {
            if (_launcherMode == launcherMode) return;
            _launcherMode = launcherMode;
            Raise("LauncherMode");
            Raise("UsesLauncher");
            RaisePrimaryActions();
        }

        /// <summary>Install the launch plans computed by the main window (primary, optional secondary, custom command).</summary>
        public void SetPlans(LaunchPlan primary, LaunchPlan secondary, string customCommand)
        {
            _primaryPlan = primary;
            _secondaryPlan = secondary;
            _customCommand = customCommand ?? string.Empty;
            Raise("PrimaryPlan");
            Raise("SecondaryPlan");
            Raise("HasCustomCommand");
            Raise("UsesLauncher");
            Raise("CommandButtonText");
            Raise("CommandToolTip");
            Raise("PlayToolTip");
            Raise("SecondaryToolTip");
            RaisePrimaryActions();
        }

        public void ApplyDetection(DetectedGame detected)
        {
            DetectedGame next = detected ?? new DetectedGame { Definition = Definition, IsInstalled = false };
            bool pathChanged = !_detected.IsInstalled || !next.IsInstalled ||
                               !LinuxPath.EqualsPath(_detected.InstallPath, next.InstallPath);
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
                "PrimaryActionText", "PlayButtonText", "PlayIconVisible", "PlayToolTip",
                "CanPlay", "SecondaryActionText", "SecondaryVisible",
                "SecondaryToolTip"
            };
            foreach (string name in names) Raise(name);
        }

        private void RaiseAll()
        {
            string[] names =
            {
                "Detected", "IsInstalled", "InstallPath", "DriveRoot", "FolderName", "LinkPaths", "ExePath", "LauncherPath", "SteamAppId",
                "InstalledVisible", "NotInstalledVisible", "LinkVisible", "CommandVisible",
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
