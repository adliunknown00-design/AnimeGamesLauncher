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

        private bool _isSelected;

        public TargetDriveItem(DriveEntry drive, bool isSelected, bool isRecommended, long folderBytes, long marginBytes)
        {
            Drive = drive;
            RootPath = drive.RootPath;
            Name = drive.Name;
            Label = drive.VolumeLabel;
            FreeText = PathUtil.FormatBytes(drive.FreeBytes) + " kosong";
            UsedPercent = Math.Max(0, Math.Min(100, drive.UsedPercent));
            CanSelect = true;
            _isSelected = isSelected;

            long required = folderBytes + marginBytes;
            bool fits = drive.FreeBytes >= required;
            DetailLine = PathUtil.FormatBytes(drive.TotalBytes) + " jumlah";

            if (isRecommended)
            {
                BadgeText = "Disyorkan";
                BadgeBackground = RecommendedBg;
                BadgeForeground = RecommendedFg;
            }
            else if (!fits)
            {
                BadgeText = "Ruang tidak cukup";
                BadgeBackground = NotEnoughBg;
                BadgeForeground = NotEnoughFg;
            }
            else if (drive.IsNetwork)
            {
                BadgeText = "Rangkaian";
                BadgeBackground = EnoughBg;
                BadgeForeground = EnoughFg;
            }
            else if (UsedPercent < 1.0 && drive.TotalBytes > 0)
            {
                BadgeText = "Kosong";
                BadgeBackground = EmptyBg;
                BadgeForeground = EmptyFg;
            }
            else
            {
                BadgeText = "Ruang cukup";
                BadgeBackground = EnoughBg;
                BadgeForeground = EnoughFg;
            }
            Fits = fits;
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
                PropertyChanged(this, new PropertyChangedEventArgs("IsSelected"));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged = delegate { };
    }
}
