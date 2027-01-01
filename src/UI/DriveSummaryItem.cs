using System;
using System.Windows;
using AnimeGamesLauncher.Core;

namespace AnimeGamesLauncher.UI
{
    /// <summary>
    /// Compact drive card shown in the drive strip at the top of the library screen.
    /// </summary>
    public sealed class DriveSummaryItem
    {
        public DriveEntry Drive { get; private set; }
        public string Name { get; private set; }
        public string Label { get; private set; }
        public string FreeText { get; private set; }
        public string TotalText { get; private set; }
        public string GamesText { get; private set; }
        public double UsedPercent { get; private set; }
        public GridLength UsedWidth { get { return new GridLength(Math.Max(0.0001, UsedPercent), GridUnitType.Star); } }
        public GridLength FreeWidth { get { return new GridLength(Math.Max(0.0001, 100.0 - UsedPercent), GridUnitType.Star); } }
        public string FooterText { get { return GamesText; } }
        public string BadgeText { get; private set; }
        public Visibility BadgeVisibility { get; private set; }

        public DriveSummaryItem(DriveEntry drive, bool isMostSpacious, int gameCount, long gameBytes)
        {
            Drive = drive;
            Name = drive.Name;
            Label = drive.VolumeLabel;
            FreeText = PathUtil.FormatBytes(drive.FreeBytes) + Loc.Get("Drive_FreeSuffix");
            TotalText = Loc.Format("Drive_OfTotal", PathUtil.FormatBytes(drive.TotalBytes));
            UsedPercent = Math.Max(0, Math.Min(100, drive.UsedPercent));
            GamesText = gameCount > 0
                ? Loc.Format(gameCount == 1 ? "Drive_GamesOne" : "Drive_GamesMany", gameCount, PathUtil.FormatBytes(gameBytes))
                : Loc.Get("Drive_NoGames");
            if (isMostSpacious)
            {
                BadgeText = Loc.Get("Drive_MostSpacious");
                BadgeVisibility = Visibility.Visible;
            }
            else
            {
                BadgeText = string.Empty;
                BadgeVisibility = Visibility.Collapsed;
            }
        }
    }
}
