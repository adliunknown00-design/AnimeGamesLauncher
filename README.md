# Anime Games Launcher

Pelancar desktop Windows untuk mengurus, melancarkan dan memindahkan **8 game anime** antara drive dengan selamat. Ia dibina daripada projek Game Mover (folder berasingan, tidak diubah) dan mengguna pakai prinsip yang sama:

> **Salin → sahkan → padam / junction.** Fail game asal tidak disentuh sehingga salinan di lokasi baharu disahkan sepenuhnya.

[Kod sumber di GitHub](https://github.com/adliunknown00-design/AnimeGamesLauncher) · [Muat turun pemasang (Releases)](https://github.com/adliunknown00-design/AnimeGamesLauncher/releases)

![Tetingkap utama Anime Games Launcher dalam Bahasa Melayu](docs/library.png)

![Antara muka Anime Games Launcher dalam English](docs/library-en.png)

## Kandungan

- [Game yang disokong](#game-yang-disokong)
- [Ciri-ciri](#ciri-ciri)
- [Pemasangan (installer)](#pemasangan-installer)
- [Versi Linux (CachyOS, Bazzite dan distro lain)](#versi-linux-cachyos-bazzite-dan-distro-lain)
- [Cara guna](#cara-guna)
- [Aliran "buat ruang" (contoh Silver Palace)](#aliran-buat-ruang-contoh-silver-palace)
- [Prinsip keselamatan](#prinsip-keselamatan)
- [Tetapan](#tetapan)
- [Keperluan sistem](#keperluan-sistem)
- [Bina daripada sumber](#bina-daripada-sumber)
- [Ujian](#ujian)
- [Struktur projek](#struktur-projek)
- [Had dan perkara yang perlu diketahui](#had-dan-perkara-yang-perlu-diketahui)
- [Lesen](#lesen)

## Game yang disokong

| Game | Penerbit | Penanda folder (mesti ada) | Launcher (butang utama bila "Buka melalui launcher" ON) | Exe game (butang **Main terus**) |
| --- | --- | --- | --- | --- |
| Genshin Impact | HoYoPlay | `GenshinImpact.exe` | HoYoPlay | `GenshinImpact.exe` |
| Honkai: Star Rail | HoYoPlay | `StarRail.exe` | HoYoPlay | `StarRail.exe` |
| Zenless Zone Zero | HoYoPlay | `ZenlessZoneZero.exe` | HoYoPlay | `ZenlessZoneZero.exe` |
| Petit Planet | HoYoPlay | `PetitPlanet.exe` | HoYoPlay | `PetitPlanet.exe` |
| Neverness To Everness | NTE | `NTEGlobalLauncher.exe` atau `Client\WindowsNoEditor\HT\Binaries\Win64\HTGame.exe` | `NTEGlobalLauncher.exe` | `HTGame.exe` |
| Wuthering Waves | Kuro Games | `Wuthering Waves.exe` / `WutheringWaves.exe` / `Client\Binaries\Win64\Client-Win64-Shipping.exe` | Launcher Kuro | `Wuthering Waves.exe` |
| Silver Palace | Silver Palace | `SilverPalaceClient.exe` | Launcher Silver Palace | `Silver Palace\SilverPalaceClient.exe` |
| Arknights: Endfield | Gryphline | `Endfield.exe` | Launcher Gryphline | `Endfield.exe` |

Setiap game dikesan secara automatik di semua drive setempat pada lokasi lazim (contoh `E:\Games\ZenlessZoneZero Game`, `E:\SilverPalaceGamesGlobal`, `E:\Neverness To Everness`, `E:\EndField Game`, `C:\Program Files\HoYoPlay\Genshin Impact game`, `D:\Star Rail Games`). Jika dipasang di tempat lain, klik **"Cari folder…"/"Tukar lokasi…"** pada kad game dan pilih foldernya.

> **Nota:** Folder pelancar sahaja (contoh `D:\GRYPHLINK`, `D:\KuroGames Launcher`, `E:\Games\SilverPalaceLauncherGlobal`, `D:\Games\Wuthering Waves Game\launcherDownload`) **tidak** dikira sebagai game yang dipasang. Wuthering Waves hanya muncul "Dipasang" apabila fail exe game itu sendiri wujud.

## Ciri-ciri

- **8 kad game** dengan status (Dipasang / Belum dipasang), lokasi sebenar, saiz folder, lencana "Pautan junction" jika ada pautan lama, dan status "Sedang berjalan".
- **Pilihan bahasa (Bahasa Melayu / English)** – pemilih bahasa di penjuru kanan atas menukar keseluruhan antara muka antara **Bahasa Melayu** (lalai) dan **English** serta-merta, termasuk kad game, dialog Pindah, skrin kemajuan dan keputusan. Pilihan disimpan dalam `settings.ini` (`language=ms` atau `language=en`).
- **Mod pembalut (wrapper) – lalai ON.** Suis **"Buka melalui launcher"** di penjuru kanan atas menentukan butang utama kad:
  - **ON (lalai):** butang utama setiap kad membuka **launcher rasmi** (HoYoPlay, Launcher Kuro, Launcher Gryphline, Launcher Silver Palace, Launcher NTE) supaya kemas kini dan pemasangan diurus oleh launcher itu sendiri – contohnya kad Genshin Impact memaparkan **Buka HoYoPlay**, kad Endfield **Buka Gryphline**. Butang kecil di bawahnya, **Main terus**, masih boleh melancarkan exe game terus tanpa melalui launcher. Jika game belum dipasang tetapi launcher ada, butang utama tetap aktif untuk memasang game melalui launcher.
  - **OFF:** butang utama kembali menjadi **Main** (lancar exe game terus) dan butang kecil menjadi **Buka HoYoPlay / Buka Launcher …**. Ini tingkah laku versi 1.0.
  - Pilihan suis disimpan serta-merta ke `settings.ini` (`launch_mode`). Jika proses game dikesan berjalan, butang menjadi **Sedang berjalan** dan dinyahdayakan.
  - Nota: jika game dipindah tanpa junction, launcher rasmi mungkin masih merujuk lokasi lama; kekalkan suis junction ON supaya launcher terus berfungsi.
- **Latar belakang & karya seni game** – latar tetingkap memaparkan karya seni **Zenless Zone Zero** dan **Honkai: Star Rail** yang bersilang pudar (crossfade) setiap 14 saat, dengan panel lut cahaya supaya karya seni kelihatan tanpa mengganggu pembacaan. Setiap **kotak pilihan game** pula memaparkan karya seni rasmi game itu sendiri di bahagian atas kad (Genshin Impact, Honkai: Star Rail, Zenless Zone Zero, Petit Planet, Neverness To Everness, Wuthering Waves, Silver Palace, Arknights: Endfield); kad game yang belum dipasang dipaparkan lebih malap.
- **Kembali selepas launcher ditutup** – apabila anda membuka launcher rasmi (atau terus game), Anime Games Launcher mengecil ke taskbar dan **muncul semula secara automatik** sebaik launcher/game itu ditutup. Aplikasi memantau keseluruhan pokok proses (contoh `launcher.exe` → `HYP.exe` / `Games.exe`, `NTEGlobalLauncher.exe` → `NTEGlobalGame.exe`), jadi tetingkap tidak kembali terlalu awal walaupun pelancar bootstrap keluar serta-merta. Tetingkap yang dimaksimumkan kembali dimaksimumkan; jika anda sendiri telah memulihkan tetingkap ketika launcher masih terbuka, ia tidak akan diubah.
- **Pindah** – pindahkan mana-mana game ke mana-mana drive lain yang cukup ruang:
  - memilih drive tujuan (kad drive menunjukkan ruang kosong, lencana *Disyorkan* untuk drive paling lapang, atau *Ruang tidak cukup*);
  - **Kekalkan lokasi asal (junction)** (lalai ON) mencipta junction NTFS di lokasi lama supaya pelancar asal dan shortcut sedia ada terus berfungsi;
  - senarai **"Buat ruang di X: dahulu (pilihan)"** – game lain yang sudah ada di drive tujuan boleh ditanda untuk dipindahkan ke drive lain **sebelum** game utama masuk;
  - semakan ruang `kosong + dijangka dikosongkan ≥ saiz + 256 MB simpanan`, semakan kumpulan per-drive untuk game yang dipindahkan keluar, dan semakan game yang masih berjalan;
  - butang **Mula Pindah** melaksanakan langkah berurutan dengan skrin kemajuan "LANGKAH X DARIPADA Y", kelajuan salinan, baki masa dan butang **Batalkan**;
  - selepas setiap pindahan berjaya, lokasi baharu disimpan ke `settings.ini` supaya game kekal dikesan walaupun tanpa junction.
- **Imbas semula** – mengimbas semula drive, game dan saiz folder.
- **Skrin keputusan** – memaparkan sumber, tujuan, saiz/fail, masa, status junction, nota langkah "buat ruang" yang selesai dan sebarang amaran; butang **"Buka folder tujuan"** membuka Explorer di lokasi baharu.

## Pemasangan (installer)

Cara paling mudah untuk memasang di PC: jalankan **`AnimeGamesLauncher-Setup-1.2.2.exe`** (dalam folder `dist\` selepas dibina, atau dari halaman [Releases](https://github.com/adliunknown00-design/AnimeGamesLauncher/releases) di GitHub).

- Pemasangan **untuk pengguna semasa** di `%LOCALAPPDATA%\Programs\AnimeGamesLauncher` – tidak memerlukan hak administrator semasa memasang.
- Mencipta pintasan di **Menu Mula** (folder *Anime Games Launcher*, termasuk *Nyahpasang Anime Games Launcher*) dan **Desktop**.
- Didaftarkan dalam **Aplikasi & ciri** Windows (Add or Remove Programs) untuk nyahpasang.
- Halaman akhir pemasang menawarkan **Lancarkan Anime Games Launcher**; Windows akan meminta kebenaran administrator (UAC) kerana aplikasi memerlukan hak admin untuk memindahkan game dan mencipta junction.
- Pemasang enggan meneruskan jika `AnimeGamesLauncher.exe` sedang berjalan – tutup aplikasi dahulu, kemudian jalankan pemasang sekali lagi (pemasang juga boleh memuat naik taraf pemasangan sedia ada).
- **Nyahpasang** (melalui Menu Mula, Aplikasi & ciri, atau `Uninstall.exe /S` untuk senyap) memadam fail program dan pintasan sahaja. Tetapan anda di `%APPDATA%\AnimeGamesLauncher\settings.ini` **dikekalkan** supaya game yang dipindah kekal diingati jika dipasang semula; padam folder itu secara manual jika mahu reset.
- Pemasang dibina dengan **NSIS 3** daripada `installer\AnimeGamesLauncher.nsi` melalui `.\build.ps1 -Installer`.

## Versi Linux (CachyOS, Bazzite dan distro lain)

Terdapat juga versi **Linux** yang setara (Avalonia 11 / .NET 8, folder `linux\`): antara muka, pilihan bahasa, suis **Buka melalui launcher**, kad game, dialog **Pindah**, aliran **buat ruang**, skrin kemajuan dan keputusan adalah sama. Perbezaan utama:

- **Self-contained**: tiada .NET perlu dipasang; satu fail binari x86_64 dalam arkib rilis `AnimeGamesLauncher-Linux-1.3.0-x86_64.tar.gz`.
- **Pemasangan pengguna** (lalai, tiada root - sesuai untuk **Bazzite** yang sistem failnya read-only): ekstrak arkib dan jalankan `./install.sh`. Fail pergi ke `~/.local/opt/anime-games-launcher`, `~/.local/bin`, `~/.local/share/applications` dan `~/.local/share/icons`. Naik taraf: jalankan `install.sh` semula. Nyahpasang: `./install.sh --uninstall`.
- **Arch / CachyOS**: `cd linux/packaging/arch && makepkg -si` (pakej `anime-games-launcher-bin` daripada `linux/packaging/arch/PKGBUILD`).
- **Pindah game**: salin -> sahkan -> padam/tukar kepada **symlink** (menggantikan junction NTFS). Drive ialah titik mount Linux sebenar; destinasi lalai `~/Games` (drive rumah) atau `<mount>/AnimeGamesLauncher`.
- **Lancar game**: **Steam** (`steam steam://rungameid/<appid>`, termasuk Steam Flatpak) atau **Wine** (`wine`/`wine64`, dengan `WINEPREFIX` automatik) untuk launcher/game `.exe`, atau **arahan tersuai** melalui butang **Arahan...**. Butang utama mod launcher menggunakan launcher rasmi (contoh HoYoPlay) melalui Wine; **Main terus** menggunakan exe game.
- **Tetapan**: `${XDG_CONFIG_HOME:-~/.config}/AnimeGamesLauncher/settings.ini` (kunci sama seperti Windows: `custom.<id>`, `language`, `launch_mode`, `junction`, serta `launch.<id>` untuk arahan tersuai).

Dokumen penuh, senarai keperluan, ujian dan had versi Linux ada di **[linux/README.md](linux/README.md)**.

> **Notis kejujuran:** versi Linux telah dibina (0 amaran) dan 72 ujian terasnya lulus, serta UI-nya telah disemak dalam mod pratonton (data contoh, pindahan disimulasikan) di Windows. Pembangun **belum sempat menjalankannya pada Linux sebenar** (tiada VM/WSL/Docker di mesin pembangunan); sila uji di VM CachyOS/Bazzite dan laporkan sebarang isu.

## Cara guna

1. Pasang menggunakan pemasang di atas (atau terus jalankan `dist\AnimeGamesLauncher.exe`; Windows akan meminta kebenaran administrator – ini perlu untuk membaca/menulis dalam `C:\Program Files\...` dan mencipta junction).
2. Tunggu senarai game dan saiz selesai diimbas. Kad yang saiznya masih "…" belum boleh dipindahkan.
3. Untuk bermain atau mengemas kini: klik butang utama kad (**Buka HoYoPlay / Buka Gryphline / Buka NTE / …**) untuk membuka launcher rasmi dan uruskan kemas kini di sana. Untuk melancarkan game terus tanpa launcher, klik **Main terus**; matikan suis **Buka melalui launcher** jika anda mahu semua butang utama kembali menjadi **Main**. Anime Games Launcher akan mengecil ketika launcher/game berjalan dan muncul semula sendiri apabila anda menutupnya.
4. Untuk memindahkan game: klik **Pindah** pada kad → pilih drive tujuan → semak ruang dan senarai langkah → klik **Mula Pindah**.
5. Tutup game (dan elakkan kemas kini pelancar) semasa pindahan berjalan. Jangan tutup aplikasi ketika menyalin; jika ditutup, pilih **Batalkan** dahulu.

## Aliran "buat ruang" (contoh Silver Palace)

Katakan Silver Palace berada di `E:` (44.3 GB) dan anda mahu memindahkannya ke `C:` atau `D:`:

1. Klik **Pindah** pada kad **Silver Palace**.
2. Pilih sasaran **C:** atau **D:**.
   - **C:** sudah mempunyai **Genshin Impact** (151 GB) manakala **D:** mempunyai **Honkai: Star Rail** (87.6 GB).
   - Jika ruang tidak cukup, kotak maklumat ruang akan memberitahu berapa banyak lagi perlu dikosongkan dan menggesa anda menanda game di bawah.
3. Di bahagian **"Buat ruang di C:/D: dahulu (pilihan)"**, tandakan game yang mahu dipindahkan keluar (contoh Genshin Impact atau Honkai: Star Rail) dan pilih drive destinasinya daripada dropdown (hanya drive setempat lain yang cukup ruang ditawarkan, dengan cadangan "*Disyorkan*" pada drive paling lapang).
4. Senarai **Rancangan pemindahan** akan menunjukkan langkah berurutan, contohnya:
   - `Langkah 1 · Pindah keluar Genshin Impact (151 GB): C:\Program Files\HoYoPlay\Genshin Impact game → E:\Genshin Impact game`
   - `Langkah 2 · Pindah Silver Palace (44.3 GB): E:\SilverPalaceGamesGlobal → C:\SilverPalaceGamesGlobal`
5. Klik **Mula Pindah**. Langkah 1 (buat ruang) diselesaikan dahulu, kemudian barulah langkah 2 (Silver Palace) bermula. Jika langkah pertama gagal atau dibatalkan, langkah seterusnya tidak dijalankan.
6. Skrin keputusan menyenaraikan pemindahan yang berjaya (termasuk yang dipindahkan keluar dahulu untuk buat ruang) dan sebarang amaran.

| Dialog Pindah — sasaran C: | Dialog Pindah — sasaran D: |
| --- | --- |
| ![Dialog sasaran C](docs/dialog-pindah-c.png) | ![Dialog sasaran D](docs/dialog-pindah-d.png) |

| Dua langkah: buat ruang dahulu, kemudian pindah | Kemajuan pemindahan |
| --- | --- |
| ![Rancangan dua langkah](docs/buat-ruang.png) | ![Skrin kemajuan](docs/kemajuan.png) |

![Skrin keputusan](docs/keputusan.png)

## Prinsip keselamatan

- **Salin dahulu.** Folder sumber tidak diubah semasa fasa menyalin (`robocopy`). Ia hanya dipadam (atau ditukar menjadi junction) selepas salinan disahkan sepenuhnya (bilangan fail, saiz dan kandungan).
- **Batalkan bila-bila masa sebelum peringkat pemuktamad.** Salinan separa di destinasi dipadam dan folder asal kekal seperti sedia ada.
- **Junction (lalai ON).** Junction NTFS di lokasi lama menunjuk ke lokasi baharu. Jika game sebelum ini sudah mempunyai pautan junction lama (contoh selepas dipindah sebelum ini), pautan itu turut dipaut semula ke destinasi baharu.
  - Jika junction dimatikan, amaran akan dipaparkan: pelancar asal mungkin perlu ditetapkan semula kepada lokasi baharu.
  - Junction tidak disokong untuk drive rangkaian; suis junction dimatikan secara automatik apabila sasaran ialah drive rangkaian.
- **Semakan proses berjalan.** Pindahan disekat jika exe game (termasuk melalui pautan junction lama) sedang berjalan.
- **Tiada sentuhan pada folder lain.** Hanya folder game yang dipilih (dan game yang ditanda untuk dipindahkan keluar) disentuh; pelancar atau folder lain tidak diusik.
- **Tetapan disimpan ke `%APPDATA%\AnimeGamesLauncher\settings.ini`** supaya game yang dipindah tanpa junction atau ke lokasi tersuai masih dikesan selepas aplikasi dimulakan semula.

## Tetapan

Fail: `%APPDATA%\AnimeGamesLauncher\settings.ini` (dicipta automatik apabila perlu).

```ini
# Anime Games Launcher settings
custom.silverpalace=D:\SilverPalaceGamesGlobal
junction=1
launch_mode=launcher
language=ms
```

| Kunci | Maksud |
| --- | --- |
| `custom.<gameId>` | Laluan folder pilihan pengguna untuk game berkenaan (`genshin`, `starrail`, `zzz`, `petitplanet`, `nte`, `wutheringwaves`, `silverpalace`, `endfield`). Laluan ini diutamakan semasa pengesanan. |
| `junction` | Keutamaan suis junction (`1` = ON, `0` = OFF). |
| `launch_mode` | Mod butang utama: `launcher` (lalai – buka launcher rasmi) atau `direct` (lancar exe game terus). |
| `language` | Bahasa antara muka: `ms` (Bahasa Melayu, lalai) atau `en` (English). |

## Keperluan sistem

- Windows 10/11 64-bit.
- .NET Framework 4.7.2 atau lebih baharu (Windows 11 sudah ada 4.8).
- Hak administrator (manifest `requireAdministrator`) untuk capaian ke folder sistem dan penciptaan junction.
- Drive sumber dan tujuan berformat NTFS untuk junction (FAT32/exFAT tidak menyokong junction).

## Bina daripada sumber

Prasyarat: **Visual Studio Build Tools 2022** dengan workload *.NET desktop build tools* (MSBuild + Roslyn `csc.exe`). Tiada .NET SDK diperlukan. Untuk membina pemasang, **NSIS 3** (`makensis.exe`, lazimnya di `C:\Program Files (x86)\NSIS\`) juga diperlukan.

```powershell
cd "C:\Users\WINDOWS 11\AnimeGamesLauncher"
.\build.ps1              # bina dist\AnimeGamesLauncher.exe
.\build.ps1 -Installer   # bina aplikasi + pemasang dist\AnimeGamesLauncher-Setup-x.y.z.exe (NSIS)
.\build.ps1 -Test        # bina + jalankan ujian teras (tests\CoreTests.cs)
.\build.ps1 -UiBuild     # bina juga salinan ujian tanpa manifest admin di tests\ui-build\ (untuk skrip UIAutomation)
```

- `-Installer` membaca versi daripada `src\Properties\AssemblyInfo.cs` dan menghantar `APP_VERSION` / `APP_VERSION_4` kepada NSIS.
- `-Test` mengkompil `src\Core\*.cs` + `tests\CoreTests.cs` dengan Roslyn dan menjalankannya. Ujian menggunakan folder sementara `E:\AGLTest_*` / `D:\AGLTest_*` bersaiz kecil dan membersihkannya sendiri.
- `-UiBuild` menggunakan `tools\app.uitest.manifest` (`asInvoker`) supaya skrip UI Automation boleh memandu tetingkap dari prompt biasa. `dist\AnimeGamesLauncher.exe` yang sebenar sentiasa menggunakan `src\app.manifest` (`requireAdministrator`).
- Tutup `AnimeGamesLauncher.exe` sebelum membina semula supaya `dist\AnimeGamesLauncher.exe` tidak terkunci.

## Ujian

| Skrip | Kegunaan |
| --- | --- |
| `build.ps1 -Test` | 11 ujian teras: pemformatan, senarai drive, pindah dengan/tanpa junction, pengesahan ralat, batal, tolak sumber junction, folder kosong, definisi katalog, pengesanan katalog sintetik, pematian semula junction lama. Turut mencetak pengesanan langsung pada PC ini. |
| `tools\ui-test-real.ps1` | Panduan bukan pemusnah pada pustaka sebenar: mengesahkan game dikean, membuka dialog Pindah Silver Palace, menyemak sasaran C: dan D:, senarai "buat ruang" dan menutup dialog. **Tidak** mengklik Mula Pindah. Tangkapan skrin ke `tools\ui\`. |
| `tools\ui-test-e2e.ps1` | Ujian hujung-ke-hujung aliran **buat ruang** menggunakan folder game dummy (didaftarkan melalui `settings.ini`): pindah dummy Silver Palace `E:` → `D:` sambil memindahkan dummy Petit Planet `D:` → `G:` dahulu. Mengesahkan skrin keputusan, fail, junction dan `settings.ini`, kemudian memulihkan `settings.ini` dan memadam semua artifak. |
| `tools\ui-test-modes.ps1` | Menguji **pindah tanpa junction** (folder lama dipadam, keutamaan disimpan) dan **Batalkan semasa menyalin** (sumber utuh, destinasi separa dipadam). Juga membersihkan semua artifak. |
| `tools\ui-test-wrapper.ps1` | Menguji **mod pembalut (launcher)**: suis `Buka melalui launcher` ON secara lalai, butang utama membuka launcher (HoYoPlay untuk Genshin sebenar, dummy `NTEGlobalLauncher.exe` untuk NTE dummy), **Main terus** melancar exe game terus, menukar suis OFF/ON menyimpan `launch_mode` dan menukar kapsyen butang, serta tetingkap mengecil ketika dilancarkan dan muncul semula selepas ditutup (20 semakan). Guna exe dummy yang hanya menulis fail penanda; tiada launcher/game sebenar dilancarkan. |
| `tools\ui-test-return.ps1` | Menguji ciri **kembali selepas launcher ditutup** (10 semakan): dummy `NTEGlobalLauncher.exe` memulakan proses anak `NTEHelper.exe` yang kekal hidup selepas ia keluar, dan tetingkap harus kekal mengecil sehingga **kedua-duanya** tamat, kemudian muncul semula sendiri. Turut menguji **Main terus** dan tetingkap yang dimaksimumkan kembali dimaksimumkan. |
| `tools\ui-test-language.ps1` | Menguji **pilihan bahasa** (67 semakan): lalai Bahasa Melayu, tukar ke English di header (semua teks XAML, kad, butang dan dialog Pindah bertukar), `language=en` disimpan, mulakan semula aplikasi mengekalkan English, kemudian tukar kembali ke Bahasa Melayu (`language=ms`). Memulihkan `settings.ini`. |
| `tools\shot.ps1` | Mengambil tangkapan skrin tetingkap utama. |

Semua ujian UI memerlukan `.\build.ps1 -UiBuild` dahulu dan dijalankan dari prompt PowerShell biasa (tidak perlu elevated).

## Struktur projek

```
AnimeGamesLauncher\
├─ build.ps1                      Skrip bina (MSBuild + Roslyn + NSIS)
├─ LICENSE                        Lesen MIT
├─ .gitignore                     Fail binaan/tempatan yang tidak dijejak git
├─ dist\                          Hasil binaan (tidak dijejak): AnimeGamesLauncher.exe,
│                                 AnimeGamesLauncher.exe.config, AnimeGamesLauncher-Setup-x.y.z.exe
├─ docs\                          Tangkapan skrin untuk README
├─ installer\
│  └─ AnimeGamesLauncher.nsi      Skrip pemasang NSIS (per-user, pintasan, nyahpasang)
├─ src\
│  ├─ AnimeGamesLauncher.csproj   .NET Framework 4.7.2, WPF
│  ├─ App.xaml / App.xaml.cs      Tema gelap navy + aksen biru-ungu
│  ├─ MainWindow.xaml(.cs)        UI dan logik aplikasi
│  ├─ app.manifest                requireAdministrator
│  ├─ Assets\Launcher.ico, AppIcon.png, bg-zzz.jpg, bg-starrail.jpg, games\*.jpg
│  ├─ Core\
│  │  ├─ GameCatalog.cs           8 definisi game + pengesanan (termasuk resolusi junction)
│  │  ├─ GameMoveService.cs       Enjin pindah: sahkan → salin → sahkan → padam/junction
│  │  ├─ FolderScanner.cs         Imbasan saiz & pemadaman selamat (tidak ikut reparse point)
│  │  ├─ PathUtil.cs              Normalisasi laluan, FormatBytes, ResolveFinalPath (Win32)
│  │  ├─ ProcessFamily.cs         Pantau pokok proses (launcher → anak → game) untuk ciri kembali
│  │  ├─ DriveService.cs          Senarai drive & cadangan drive
│  │  ├─ LauncherSettings.cs      settings.ini (laluan tersuai, keutamaan junction, mod launcher, bahasa)
│  │  ├─ Loc.cs                   Jadual teks Bahasa Melayu (lalai) & English, Loc.Get / Loc.Format
│  │  └─ Models.cs                DriveEntry, GameMoveOptions, MoveResult, MoveProgress…
│  └─ UI\                         View model: GameCardItem, DriveSummaryItem, TargetDriveItem, EvictionItem, UiUtil
│                                 serta LocExtension.cs ({ui:Loc Key} untuk pengikatan XAML)
├─ linux\                         Versi Linux (Avalonia 11 / .NET 8): src\, tests\, packaging\, install.sh, build-release.sh, README.md
├─ tests\CoreTests.cs             Ujian teras
└─ tools\                         Skrip ikon, tangkapan skrin dan ujian UI
```

## Had dan perkara yang perlu diketahui

- **Tidak rasmi.** Anime Games Launcher bukan produk HoYoPlay, Kuro Games, Gryphline, Silver Palace atau NTE. Ia hanya mengurus fail pada PC anda.
- **Pindahan sebenar melibatkan data besar.** Genshin Impact (151 GB) atau NTE (95.6 GB) mengambil masa bergantung pada kelajuan drive. Pastikan ruang mencukupi (aplikasi menyemak `saiz + 256 MB`) dan jangan matikan PC ketika menyalin.
- **Junction dan pengesanan.** Game yang dipindah dengan junction dilaporkan pada laluan sebenar baharu (dengan pautan lama disenaraikan sebagai "Junction sedia ada"). Jika sesuatu game mempunyai lebih daripada satu pautan junction lama, semuanya dipaut semula.
- **Wuthering Waves** hanya dikesan jika folder game yang mengandungi exe Wuthering Waves wujud; pelancar Kuro sahaja tidak mencukupi.
- **Folder rangkaian** boleh dipilih sebagai sasaran tetapi tanpa junction (dan amaran dipaparkan).
- **Imbasan saiz** berjalan di latar belakang satu demi satu; butang Pindah untuk game yang saiznya belum diketahui dilumpuhkan sehingga imbasan selesai.
- Untuk memulihkan game ke lokasi asal, gunakan aliran **Pindah** yang sama (pilih drive asal). Junction lama akan dipaut semula dengan selamat.

## Lesen

Diterbitkan di bawah [MIT License](LICENSE) © 2026 adliunknown00-design.

Anda bebas menggunakan, menyalin, mengubah suai, menggabungkan, menerbitkan, mengedar, memberi lesen kecil dan/atau menjual salinan perisian ini, dengan syarat notis hak cipta dan kebenaran ini disertakan dalam semua salinan. Perisian disediakan **"sebagaimana adanya"** tanpa sebarang waranti, nyata atau tersirat.

Nota: lesen ini meliputi kod sumber Anime Games Launcher sahaja, bukan game, launcher rasmi (HoYoPlay, Kuro, Gryphline, Silver Palace, NTE) atau tanda dagangan pihak ketiga. Gambar latar (`bg-zzz.jpg`, `bg-starrail.jpg`) dan karya seni kad (`Assets\games\*.jpg`) ialah karya seni rasmi masing-masing pemilik hak cipta – **Zenless Zone Zero**, **Honkai: Star Rail**, **Genshin Impact** dan **Petit Planet** © HoYoverse / miHoYo; **Wuthering Waves** © Kuro Games; **Arknights: Endfield** © Gryphline / Hypergryph; **Neverness To Everness** dan **Silver Palace** © pemilik masing-masing – digunakan sebagai latar peminat dan bukan di bawah lesen MIT.
