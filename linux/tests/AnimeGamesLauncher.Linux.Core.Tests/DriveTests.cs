using AnimeGamesLauncher.Core;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace AnimeGamesLauncher.Linux.Core.Tests
{
    internal static class DriveTests
    {
        // Typical /proc/self/mountinfo of a CachyOS desktop (btrfs root, ext4 games SSD,
        // exFAT USB stick, CIFS NAS share, snap squashfs, docker overlay, flatpak, tmpfs...).
        private static readonly string[] SampleMountInfo =
        {
            "29 1 0:26 / / rw,relatime shared:1 - btrfs /dev/nvme0n1p2 rw,compress=zstd:3,subvolid=5,subvol=/",
            "30 29 0:27 / /boot rw,relatime shared:2 - vfat /dev/nvme0n1p1 rw,fmask=0077",
            "31 29 0:28 / /efi rw,relatime shared:3 - vfat /dev/nvme0n1p1 rw",
            "40 29 0:5 / /proc rw,nosuid,nodev,noexec,relatime shared:4 - proc proc rw",
            "41 29 0:6 / /sys rw,nosuid,nodev,noexec,relatime shared:5 - sysfs sysfs rw",
            "42 29 0:30 / /tmp rw,nosuid,nodev shared:6 - tmpfs tmpfs rw",
            "43 29 0:7 / /dev rw,nosuid shared:7 - devtmpfs devtmpfs rw",
            "44 29 0:8 / /run rw,nosuid shared:8 - tmpfs tmpfs rw",
            "45 29 0:9 / /run/user/1000 rw,nosuid,nodev shared:9 - tmpfs tmpfs rw,mode=700,uid=1000",
            "46 29 0:10 / /var/lib/docker/overlay2/abc/merged rw,relatime shared:10 - overlay overlay rw",
            "47 29 0:11 / /var/lib/flatpak rw - btrfs /dev/nvme0n1p2 rw,subvol=/var/lib/flatpak",
            "48 29 0:12 / /snap/core/1 ro,nodev - squashfs /dev/loop0 ro",
            "50 29 0:31 / /mnt/games rw,relatime shared:11 - ext4 /dev/sda1 rw",
            "51 29 0:32 / /run/media/adli/TOSHIBA rw,nosuid,nodev shared:12 - exfat /dev/sdb1 rw,uid=1000",
            "52 29 0:33 / /mnt/nas rw,relatime shared:13 - cifs //192.168.1.5/share rw,vers=3.0",
            "53 29 0:34 / /mnt/My\\040Games rw,relatime shared:14 - ext4 /dev/sdc1 rw",
            "54 29 0:35 / /srv/data rw,relatime shared:15 - xfs /dev/sdd1 rw",
            "55 29 0:36 / /usr ro,relatime shared:16 - btrfs /dev/nvme0n1p2 ro",
            "56 29 0:37 / /boot/efi rw - vfat /dev/nvme0n1p1 rw"
        };

        public static void Run()
        {
            T.Section("LinuxDrives / mountinfo");

            T.Run("Mountinfo unescapes spaces and tabs", () =>
            {
                T.Eq("/mnt/My Games", LinuxDrives.UnescapeMountField("/mnt/My\\040Games"));
                T.Eq("/mnt/a\tb\\c", LinuxDrives.UnescapeMountField("/mnt/a\\011b\\134c"));
                T.Eq("/plain", LinuxDrives.UnescapeMountField("/plain"));
            });

            T.Run("SelectMounts keeps home + user storage and skips system/pseudo mounts", () =>
            {
                List<LinuxDrives.MountDrive> mounts = LinuxDrives.SelectMounts(SampleMountInfo, "/home/adli");
                string[] points = mounts.Select(m => m.MountPoint).ToArray();
                string expected = string.Join("|", new[]
                {
                    "/", "/mnt/My Games", "/mnt/games", "/mnt/nas", "/run/media/adli/TOSHIBA", "/srv/data"
                });
                T.Eq(expected, string.Join("|", points));
            });

            T.Run("Home drive is flagged and sorted first", () =>
            {
                List<LinuxDrives.MountDrive> mounts = LinuxDrives.SelectMounts(SampleMountInfo, "/home/adli");
                T.True(mounts[0].IsHome, "first mount is home");
                T.Eq("/", mounts[0].MountPoint);
                T.Eq(DriveType.Fixed, mounts[0].DriveType);
                T.Eq(1, mounts.Count(m => m.IsHome), "exactly one home mount");
            });

            T.Run("Drive types: fixed, removable and network", () =>
            {
                List<LinuxDrives.MountDrive> mounts = LinuxDrives.SelectMounts(SampleMountInfo, "/home/adli");
                Func<string, LinuxDrives.MountDrive> byPoint = p => mounts.First(m => m.MountPoint == p);
                T.Eq(DriveType.Fixed, byPoint("/mnt/games").DriveType);
                T.Eq(DriveType.Fixed, byPoint("/mnt/My Games").DriveType);
                T.Eq(DriveType.Removable, byPoint("/run/media/adli/TOSHIBA").DriveType);
                T.Eq(DriveType.Network, byPoint("/mnt/nas").DriveType);
                T.Eq(DriveType.Fixed, byPoint("/srv/data").DriveType);
            });

            T.Run("ntfs and fuseblk mounts count as removable; nfs/sshfs as network", () =>
            {
                string[] lines =
                {
                    "29 1 0:26 / / rw - btrfs /dev/nvme0n1p2 rw",
                    "60 29 0:40 / /mnt/win rw - ntfs3 /dev/nvme0n1p4 rw",
                    "61 29 0:41 / /mnt/backup rw - nfs4 nas:/backup rw",
                    "62 29 0:42 / /mnt/pi rw - fuse.sshfs adli@pi:/ rw",
                    "63 29 0:43 / /media/adli/WD rw - fuseblk /dev/sde1 rw"
                };
                List<LinuxDrives.MountDrive> mounts = LinuxDrives.SelectMounts(lines, "/home/adli");
                Func<string, LinuxDrives.MountDrive> byPoint = p => mounts.First(m => m.MountPoint == p);
                T.Eq(DriveType.Removable, byPoint("/mnt/win").DriveType);
                T.Eq(DriveType.Network, byPoint("/mnt/backup").DriveType);
                T.Eq(DriveType.Network, byPoint("/mnt/pi").DriveType);
                T.Eq(DriveType.Removable, byPoint("/media/adli/WD").DriveType);
            });

            T.Run("Last mount for the same mount point wins", () =>
            {
                string[] lines =
                {
                    "29 1 0:26 / / rw - btrfs /dev/nvme0n1p2 rw",
                    "60 29 0:40 / /mnt/games rw - ext4 /dev/sda1 rw",
                    "61 29 0:41 / /mnt/games rw - ntfs3 /dev/sdb2 rw"
                };
                List<LinuxDrives.MountDrive> mounts = LinuxDrives.SelectMounts(lines, "/home/adli");
                LinuxDrives.MountDrive games = mounts.First(m => m.MountPoint == "/mnt/games");
                T.Eq("ntfs3", games.FileSystem);
                T.Eq("/dev/sdb2", games.Source);
                T.Eq(1, mounts.Count(m => m.MountPoint == "/mnt/games"));
            });

            T.Run("Home on its own /home partition is the home drive; / is not listed as storage", () =>
            {
                string[] lines =
                {
                    "29 1 0:26 / / rw - btrfs /dev/nvme0n1p2 rw",
                    "30 29 0:27 / /home rw - btrfs /dev/nvme0n1p4 rw",
                    "31 29 0:28 / /boot rw - vfat /dev/nvme0n1p1 rw"
                };
                List<LinuxDrives.MountDrive> mounts = LinuxDrives.SelectMounts(lines, "/home/adli");
                T.Eq(1, mounts.Count, "only /home");
                T.Eq("/home", mounts[0].MountPoint);
                T.True(mounts[0].IsHome, "/home is home");
                T.Eq(DriveType.Fixed, mounts[0].DriveType);
            });

            T.Run("Bazzite-like layout: /var/home user folder on btrfs root", () =>
            {
                string[] lines =
                {
                    "29 1 0:26 / / rw - btrfs /dev/nvme0n1p2 rw,subvol=/",
                    "30 29 0:27 / /var rw - btrfs /dev/nvme0n1p2 rw,subvol=/var",
                    "31 29 0:28 / /var/home rw - btrfs /dev/nvme0n1p2 rw,subvol=/var/home",
                    "50 29 0:31 / /var/mnt/games rw - ext4 /dev/sda1 rw"
                };
                // Bazzite mounts removable drives under /var/mnt (flatpak/dolphin) or /run/media.
                List<LinuxDrives.MountDrive> mounts = LinuxDrives.SelectMounts(lines, "/var/home/adli");
                LinuxDrives.MountDrive home = mounts.FirstOrDefault(m => m.IsHome);
                T.True(home != null, "home mount found");
                T.Eq("/var/home", home.MountPoint);
                T.Eq("/var/mnt/games", mounts.First(m => m.MountPoint == "/var/mnt/games").MountPoint);
                string[] bazziteUsb =
                {
                    "29 1 0:26 / / rw - btrfs /dev/nvme0n1p2 rw,subvol=/",
                    "30 29 0:27 / /var rw - btrfs /dev/nvme0n1p2 rw,subvol=/var",
                    "51 29 0:32 / /var/mnt/TOSHIBA rw - exfat /dev/sdb1 rw"
                };
                List<LinuxDrives.MountDrive> usb = LinuxDrives.SelectMounts(bazziteUsb, "/var/home/adli");
                LinuxDrives.MountDrive stick = usb.FirstOrDefault(m => m.MountPoint == "/var/mnt/TOSHIBA");
                T.True(stick != null, "/var/mnt/... is listed on Bazzite");
                T.Eq(DriveType.Removable, stick.DriveType);
                T.False(stick.IsHome, "USB is not the home drive");
            });

            T.Run("Empty or malformed lines are ignored", () =>
            {
                string[] lines = { "", "   ", "garbage line", "1 2 3 4 5", "29 1 0:26 / / rw - btrfs /dev/a rw" };
                List<LinuxDrives.MountDrive> mounts = LinuxDrives.SelectMounts(lines, "/home/adli");
                T.Eq(1, mounts.Count);
                T.Eq("/", mounts[0].MountPoint);
            });

            T.Run("Preview drives: 4 fabricated drives with size and target base", () =>
            {
                LinuxEnvironment env = LinuxEnvironment.CreateDefault();
                env.IsPreview = true;
                List<DriveEntry> drives = LinuxDrives.GetDrives(env);
                T.Eq(4, drives.Count);
                T.True(drives[0].IsHomeDrive, "first is home");
                T.Eq(Loc.Get("Lx_Drive_System"), drives[0].Name);
                T.True(drives[0].TargetBase.EndsWith("/Games", StringComparison.Ordinal), "home target base ~/Games");
                T.Eq("/mnt/games", drives[1].Name);
                T.True(drives[1].IsFixed, "games SSD is fixed");
                T.Eq("/run/media/adli/TOSHIBA", drives[2].Name);
                T.True(drives[2].IsRemovable, "USB is removable");
                T.Eq("/mnt/nas", drives[3].Name);
                T.True(drives[3].IsNetwork, "NAS is network");
                T.True(drives[1].VolumeLabel.Contains("ext4"), "label mentions filesystem: " + drives[1].VolumeLabel);
                T.True(drives[1].FreeBytes > 0 && drives[1].TotalBytes > drives[1].FreeBytes, "size values set");
                T.True(drives[1].FreePercent > 60 && drives[1].FreePercent < 64, "free percent 62%: " + drives[1].FreePercent);
            });

            T.Section("LinuxDrives / helpers");

            T.Run("GetDriveForPath picks the most specific mount", () =>
            {
                List<DriveEntry> drives = new List<DriveEntry>
                {
                    new DriveEntry { RootPath = "/", Name = Loc.Get("Lx_Drive_System"), DriveType = DriveType.Fixed },
                    new DriveEntry { RootPath = "/mnt/games", Name = "/mnt/games", DriveType = DriveType.Fixed },
                    new DriveEntry { RootPath = "/mnt/games/extra", Name = "/mnt/games/extra", DriveType = DriveType.Fixed }
                };
                T.Eq("/", LinuxDrives.GetDriveForPath(drives, "/home/adli/Games/Star Rail Games").RootPath, "home falls back to /");
                T.Eq("/mnt/games", LinuxDrives.GetDriveForPath(drives, "/mnt/games/Genshin Impact game").RootPath);
                T.Eq("/mnt/games/extra", LinuxDrives.GetDriveForPath(drives, "/mnt/games/extra/Game").RootPath);
                T.Eq("/", LinuxDrives.GetDriveForPath(drives, "/mnt/games2/Game").RootPath);
            });

            T.Run("GetRecommendedDrive skips network, source drive and drives without room, then picks most free", () =>
            {
                List<DriveEntry> drives = new List<DriveEntry>
                {
                    new DriveEntry { RootPath = "/", FreeBytes = 250, DriveType = DriveType.Fixed },
                    new DriveEntry { RootPath = "/mnt/games", FreeBytes = 900, DriveType = DriveType.Fixed },
                    new DriveEntry { RootPath = "/run/media/adli/USB", FreeBytes = 400, DriveType = DriveType.Removable },
                    new DriveEntry { RootPath = "/mnt/nas", FreeBytes = 9000, DriveType = DriveType.Network },
                    new DriveEntry { RootPath = "/small", FreeBytes = 50, DriveType = DriveType.Fixed }
                };
                const long folder = 150;
                const long margin = 100; // needs 250
                DriveEntry pick = LinuxDrives.GetRecommendedDrive(drives, "/mnt/games", folder, margin);
                T.Eq("/run/media/adli/USB", pick.RootPath);
                T.Eq("/run/media/adli/USB", LinuxDrives.GetRecommendedDrive(drives, "/mnt/games", 100, 100).RootPath, "both / and USB qualify; USB has more");
                T.Eq("/mnt/games", LinuxDrives.GetRecommendedDrive(drives, "/run/media/adli/USB", 100, 100).RootPath, "with USB as the source excluded, the games SSD wins");
                List<DriveEntry> two = new List<DriveEntry>
                {
                    new DriveEntry { RootPath = "/", FreeBytes = 250, DriveType = DriveType.Fixed },
                    new DriveEntry { RootPath = "/small", FreeBytes = 50, DriveType = DriveType.Fixed }
                };
                T.Eq("/", LinuxDrives.GetRecommendedDrive(two, "/somewhere", 100, 100).RootPath, "/ wins over small");
                T.True(LinuxDrives.GetRecommendedDrive(drives, "/mnt/games", 5000, 100) == null, "nothing fits");
            });

            T.Run("Preview recommend picks the local drive with the most free space, never the NAS", () =>
            {
                LinuxEnvironment env = LinuxEnvironment.CreateDefault();
                env.IsPreview = true;
                List<DriveEntry> drives = LinuxDrives.GetDrives(env);
                // USB (1630 GB free) > games SSD (642 GB) > system drive (118 GB); the NAS has more but is a network share.
                DriveEntry pick = LinuxDrives.GetRecommendedDrive(drives, "/", 92L * 1024 * 1024 * 1024, 256L * 1024 * 1024);
                T.Eq("/run/media/adli/TOSHIBA", pick.RootPath);
                List<DriveEntry> withoutUsb = drives.Where(d => !d.IsRemovable).ToList();
                DriveEntry pick2 = LinuxDrives.GetRecommendedDrive(withoutUsb, "/", 92L * 1024 * 1024 * 1024, 256L * 1024 * 1024);
                T.Eq("/mnt/games", pick2.RootPath);
            });

            T.Run("TargetBase defaults: ~/Games for home, existing Games folder, else AnimeGamesLauncher", () =>
            {
                using (TempDir tmp = new TempDir())
                {
                    LinuxEnvironment env = new LinuxEnvironment { HomeDir = tmp.Sub("home"), UserName = "adli" };
                    System.IO.Directory.CreateDirectory(env.HomeDir);

                    DriveEntry home = new DriveEntry { RootPath = tmp.Sub("home"), IsHomeDrive = true, DriveType = DriveType.Fixed };
                    T.Eq(System.IO.Path.Combine(env.HomeDir, "Games"), LinuxDrives.GetTargetBase(home, env));

                    string driveRoot = tmp.Sub("usb");
                    System.IO.Directory.CreateDirectory(System.IO.Path.Combine(driveRoot, "Games"));
                    DriveEntry usb = new DriveEntry { RootPath = driveRoot, DriveType = DriveType.Removable };
                    T.Eq(System.IO.Path.Combine(driveRoot, "Games"), LinuxDrives.GetTargetBase(usb, env));

                    string driveRoot2 = tmp.Sub("ssd");
                    System.IO.Directory.CreateDirectory(driveRoot2);
                    DriveEntry ssd = new DriveEntry { RootPath = driveRoot2, DriveType = DriveType.Fixed };
                    T.Eq(System.IO.Path.Combine(driveRoot2, "AnimeGamesLauncher"), LinuxDrives.GetTargetBase(ssd, env));
                    T.True(System.IO.Directory.Exists(System.IO.Path.Combine(driveRoot2, "AnimeGamesLauncher")), "target folder created");

                    DriveEntry net = new DriveEntry { RootPath = "/mnt/nas", DriveType = DriveType.Network };
                    T.Eq("/mnt/nas", LinuxDrives.GetTargetBase(net, env));
                }
            });
        }
    }
}
