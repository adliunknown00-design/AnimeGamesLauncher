using System;
using System.Collections.Generic;
using System.ComponentModel;
using AnimeGamesLauncher.Core;
using Avalonia.Media;

namespace AnimeGamesLauncher.Linux.UI
{
    public sealed class DestinationOption
    {
        public string DriveRoot { get; set; }
        public string TargetBase { get; set; }
        public string DriveName { get; set; }
        public string Label { get; set; }
        public long FreeBytes { get; set; }
        public bool IsRecommended { get; set; }

        public override string ToString()
        {
            return Label;
        }
    }

    /// <summary>
    /// A game currently living on the chosen target drive that can be moved away first
    /// to make room (or simply to rearrange the library) before the main game is moved in.
    /// </summary>
    public sealed class EvictionItem : INotifyPropertyChanged
    {
        private static readonly IBrush NoDestinationBrush = UiUtil.Brush(255, 154, 162);
        private static readonly IBrush PendingBrush = UiUtil.Brush(147, 162, 188);

        private bool _isChecked;
        private DestinationOption _selectedDestination;

        public EvictionItem(GameCardItem game, long folderBytes, bool sizeKnown, long marginBytes, IList<DriveEntry> otherDrives, LinuxEnvironment env)
        {
            Game = game;
            Name = game.Title;
            RatioBrush = game.BannerBrush;
            Emblem = game.Emblem;
            SizeKnown = sizeKnown;
            SizeBytes = sizeKnown ? folderBytes : 0;
            SizeText = sizeKnown ? LinuxPath.FormatBytes(folderBytes) : "\u2026";
            PathText = game.InstallPath + (game.LinkPaths.Count > 0 ? Loc.Format("Eviction_LinkSuffix", string.Join(", ", game.LinkPaths)) : string.Empty);

            Destinations = new List<DestinationOption>();
            if (!sizeKnown)
            {
                CanCheck = false;
                PlanText = Loc.Get("Eviction_CountingSize");
                PlanForeground = PendingBrush;
                return;
            }

            List<DriveEntry> sorted = new List<DriveEntry>(otherDrives);
            sorted.Sort((a, b) => b.FreeBytes.CompareTo(a.FreeBytes));
            bool recommendedAssigned = false;
            foreach (DriveEntry drive in sorted)
            {
                // Symlinks onto network shares are fragile, so only local drives are offered.
                if (drive.IsNetwork) continue;
                if (drive.FreeBytes < folderBytes + marginBytes) continue;
                string targetBase;
                try { targetBase = LinuxDrives.GetTargetBase(drive, env); }
                catch { targetBase = drive.RootPath; }
                DestinationOption option = new DestinationOption();
                option.DriveRoot = drive.RootPath;
                option.TargetBase = targetBase;
                option.DriveName = drive.Name;
                option.FreeBytes = drive.FreeBytes;
                option.Label = Loc.Format("Eviction_Option", drive.Name, LinuxPath.FormatBytes(drive.FreeBytes)) + (recommendedAssigned ? string.Empty : Loc.Get("Eviction_RecommendedSuffix"));
                option.IsRecommended = !recommendedAssigned;
                recommendedAssigned = true;
                Destinations.Add(option);
            }

            if (Destinations.Count > 0)
            {
                _selectedDestination = Destinations[0];
                CanCheck = true;
                PlanText = Destinations[0].Label;
            }
            else
            {
                CanCheck = false;
                PlanText = Loc.Get("Eviction_NoDrive");
                PlanForeground = NoDestinationBrush;
            }
        }

        public GameCardItem Game { get; private set; }
        public string Name { get; private set; }
        public string Emblem { get; private set; }
        public IBrush RatioBrush { get; private set; }
        public string SizeText { get; private set; }
        public bool SizeKnown { get; private set; }
        public long SizeBytes { get; private set; }
        public string PathText { get; private set; }
        public string PlanText { get; private set; }
        public IBrush PlanForeground { get; private set; }
        public IList<DestinationOption> Destinations { get; private set; }
        public bool CanCheck { get; private set; }
        public bool CheckboxVisible { get { return CanCheck; } }
        public bool NotCheckableVisible { get { return !CanCheck; } }
        public bool HasDestinations { get { return Destinations.Count > 0; } }

        public bool IsChecked
        {
            get { return _isChecked; }
            set
            {
                if (_isChecked == value) return;
                _isChecked = value;
                PropertyChanged(this, new PropertyChangedEventArgs("IsChecked"));
                Changed();
            }
        }

        public DestinationOption SelectedDestination
        {
            get { return _selectedDestination; }
            set
            {
                if (ReferenceEquals(_selectedDestination, value)) return;
                _selectedDestination = value;
                PropertyChanged(this, new PropertyChangedEventArgs("SelectedDestination"));
                Changed();
            }
        }

        public bool IsPlanned
        {
            get { return _isChecked && _selectedDestination != null; }
        }

        public event Action Changed = delegate { };
        public event PropertyChangedEventHandler PropertyChanged = delegate { };
    }
}
