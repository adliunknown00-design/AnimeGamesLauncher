using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Media;
using AnimeGamesLauncher.Core;

namespace AnimeGamesLauncher.UI
{
    /// <summary>
    /// One selectable target drive inside the move dialog.
    /// </summary>
    public sealed class TargetDriveItem : INotifyPropertyChanged
    {
        private static readonly Brush RecommendedBg = UiUtil.Brush(61, 220, 151);
        private static readonly Brush RecommendedFg = UiUtil.Brush(4, 43, 31);
        private static readonly Brush NotEnoughBg = UiUtil.Brush(58, 29, 39);
        private static readonly Brush NotEnoughFg = UiUtil.Brush(255, 194, 200);
        private static readonly Brush EmptyBg = UiUtil.Brush(19, 54, 74);
        private static readonly Brush EmptyFg = UiUtil.Brush(159, 224, 255);
        private static readonly Brush EnoughBg = UiUtil.Brush(23, 52, 82);
        private static readonly Brush EnoughFg = UiUtil.Brush(184, 220, 255);

        private readonly bool _isRecommended;
        private readonly bool _fits;
        private readonly bool _isEmpty;
        private bool _isSelected;

        public TargetDriveItem(DriveEntry drive, bool isSelected, bool isRecommended, long folderBytes, long marginBytes)
        {
            Drive = drive;
            RootPath = drive.RootPath;
            Name = drive.Name;
            Label = drive.VolumeLabel;
            UsedPercent = Math.Max(0, Math.Min(100, drive.UsedPercent));
            CanSelect = true;
            _isSelected = isSelected;
            _isRecommended = isRecommended;

            long required = folderBytes + marginBytes;
            _fits = drive.FreeBytes >= required;
            _isEmpty = UsedPercent < 1.0 && drive.TotalBytes > 0;
            Fits = _fits;
            RefreshLanguage();
        }

        /// <summary>Recomputes the localized texts and badge after a language change.</summary>
        public void RefreshLanguage()
        {
            Label = Drive.VolumeLabel;
            FreeText = PathUtil.FormatBytes(Drive.FreeBytes) + Loc.Get("Target_FreeSuffix");
            DetailLine = Loc.Format("Target_Total", PathUtil.FormatBytes(Drive.TotalBytes));

            if (_isRecommended)
            {
                BadgeText = Loc.Get("Target_Recommended");
                BadgeBackground = RecommendedBg;
                BadgeForeground = RecommendedFg;
            }
            else if (!_fits)
            {
                BadgeText = Loc.Get("Target_NotEnough");
                BadgeBackground = NotEnoughBg;
                BadgeForeground = NotEnoughFg;
            }
            else if (Drive.IsNetwork)
            {
                BadgeText = Loc.Get("Target_Network");
                BadgeBackground = EnoughBg;
                BadgeForeground = EnoughFg;
            }
            else if (_isEmpty)
            {
                BadgeText = Loc.Get("Target_Empty");
                BadgeBackground = EmptyBg;
                BadgeForeground = EmptyFg;
            }
            else
            {
                BadgeText = Loc.Get("Target_Enough");
                BadgeBackground = EnoughBg;
                BadgeForeground = EnoughFg;
            }

            Raise("Label");
            Raise("FreeText");
            Raise("DetailLine");
            Raise("BadgeText");
            Raise("BadgeBackground");
            Raise("BadgeForeground");
        }

        public DriveEntry Drive { get; private set; }
        public string RootPath { get; private set; }
        public string Name { get; private set; }
        public string AutomationId { get { return "Target_" + Name.Replace(":", string.Empty); } }
        public string Label { get; private set; }
        public string FreeText { get; private set; }
        public string DetailLine { get; private set; }
        public double UsedPercent { get; private set; }
        public bool Fits { get; private set; }
        public GridLength UsedWidth { get { return new GridLength(Math.Max(0.0001, UsedPercent), GridUnitType.Star); } }
        public GridLength FreeWidth { get { return new GridLength(Math.Max(0.0001, 100.0 - UsedPercent), GridUnitType.Star); } }
        public string BadgeText { get; private set; }
        public Brush BadgeBackground { get; private set; }
        public Brush BadgeForeground { get; private set; }
        public bool CanSelect { get; private set; }

        public bool IsSelected
        {
            get { return _isSelected; }
            set
            {
                if (_isSelected == value) return;
                _isSelected = value;
                Raise("IsSelected");
            }
        }

        private void Raise(string name)
        {
            PropertyChanged(this, new PropertyChangedEventArgs(name));
        }

        public event PropertyChangedEventHandler PropertyChanged = delegate { };
    }
}
