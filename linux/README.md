# Anime Games Launcher untuk Linux

Versi Linux (Avalonia 11 / .NET 8) bagi Anime Games Launcher. Antara muka, ciri dan fail tetapan adalah sama dengan versi Windows: 8 kad game, pilihan bahasa **Bahasa Melayu / English**, suis **Buka melalui launcher**, dialog **Pindah** dengan cadangan drive, aliran **buat ruang**, skrin kemajuan dan keputusan.

Perbezaan utama daripada versi Windows:

| Perkara | Windows | Linux |
| --- | --- | --- |
| Pautan di lokasi lama | Junction NTFS | **Symlink** (`ln -s`) |
| Melancarkan game | Proses Windows terus | **Steam** (`steam steam://rungameid/<appid>`), atau **Wine** (`wine` / `wine64`) untuk launcher/game `.exe`, atau **arahan tersuai** anda sendiri |
| Drive | Huruf drive (`C:`, `D:`) | Titik mount sebenar daripada `/proc/self/mountinfo` (contoh `/`, `/mnt/games`, `/run/media/<pengguna>/<label>`) |
| Tetapan | `%APPDATA%\AnimeGamesLauncher\settings.ini` | `${XDG_CONFIG_HOME:-~/.config}/AnimeGamesLauncher/settings.ini` |
| Folder tujuan lalai | Akar drive | `~/Games` untuk drive rumah, `<mount>/AnimeGamesLauncher` untuk drive lain |

## Kandungan

- [Keperluan](#keperluan)
- [Pemasangan](#pemasangan)
  - [Arkib mudah alih (`install.sh`) - disyorkan untuk Bazzite](#arkib-mudah-alih-installsh---disyorkan-untuk-bazzite)
  - [Arch / CachyOS (`PKGBUILD`)](#arch--cachyos-pkgbuild)
  - [Jalankan terus tanpa memasang](#jalankan-terus-tanpa-memasang)
- [Cara guna di Linux](#cara-guna-di-linux)
  - [Melancarkan game](#melancarkan-game)
  - [Memindahkan game](#memindahkan-game)
  - [Arahan tersuai](#arahan-tersuai)
- [Persekitaran pembangun dan pratonton](#persekitaran-pembangun-dan-pratonton)
- [Tetapan](#tetapan)
- [Bina daripada sumber](#bina-daripada-sumber)
- [Ujian](#ujian)
- [Struktur folder](#struktur-folder)
- [Had dan perkara yang perlu diketahui](#had-dan-perkara-yang-perlu-diketahui)

## Keperluan

- Linux x86_64 dengan desktop (X11 atau Wayland melalui XWayland - kedua-duanya digunakan oleh Avalonia).
- **Tiada .NET perlu dipasang**: arkib rilis ialah aplikasi *self-contained* (`.NET 8` dan pustaka asli dibundel dalam satu fail).
- Pustaka sistem biasa untuk aplikasi GUI: `glibc`, `ICU`, `fontconfig`, `freetype2`, `harfbuzz`, `libX11`, `libICE`, `libSM`, `libXext`, `libXrandr`, `libXi`, `libXcursor`, `libXrender`, `libGL`/`libEGL`. Semuanya sudah ada pada pemasangan desktop CachyOS, Bazzite dan distro utama lain.
- Untuk melancarkan game Windows: **Wine** atau **Steam/Proton** (lihat [Melancarkan game](#melancarkan-game)).

## Pemasangan

Muat turun **`AnimeGamesLauncher-Linux-1.3.0-x86_64.tar.gz`** daripada halaman [Releases](https://github.com/adliunknown00-design/AnimeGamesLauncher/releases).

### Arkib mudah alih (`install.sh`) - disyorkan untuk Bazzite

```sh
tar -xzf AnimeGamesLauncher-Linux-1.3.0-x86_64.tar.gz
cd anime-games-launcher-1.3.0
./install.sh                # pemasangan untuk pengguna semasa (tiada root)
```

Pemasangan pengguna (lalai) meletakkan fail di `~/.local`, jadi ia berfungsi pada sistem fail **read-only** seperti **Bazzite** / Silverblue tanpa `rpm-ostree`:

| Fail | Lokasi |
| --- | --- |
| Aplikasi | `~/.local/opt/anime-games-launcher/anime-games-launcher` |
| Arahan terminal | `~/.local/bin/anime-games-launcher` (pautan simbolik) |
| Entri menu | `~/.local/share/applications/anime-games-launcher.desktop` |
| Ikon | `~/.local/share/icons/hicolor/256x256/apps/anime-games-launcher.png` |

- Selepas memasang, cari **Anime Games Launcher** dalam menu aplikasi, atau jalankan `anime-games-launcher` (jika `~/.local/bin` ada dalam `PATH`; jika tidak, jalankan `~/.local/opt/anime-games-launcher/anime-games-launcher`).
- Pada **Bazzite KDE/GNOME**: menu aplikasi boleh diurus melalui *Discover* atau `ujust` tidak diperlukan - fail `.desktop` di `~/.local/share/applications` terus muncul dalam menu.
- Naik taraf: ekstrak arkib baharu dan jalankan `./install.sh` sekali lagi (fail lama diganti; tetapan dikekalkan).
- Nyahpasang: `./install.sh --uninstall` (tetapan dalam `~/.config/AnimeGamesLauncher` **dikekalkan**; padam folder itu secara manual untuk reset).
- Pemasangan sistem (semua pengguna, perlu root): `sudo ./install.sh --system` meletakkan aplikasi di `/opt/anime-games-launcher` dan entri di `/usr/share`.

### Arch / CachyOS (`PKGBUILD`)

Untuk Arch, CachyOS, EndeavourOS, Manjaro dan distro berasaskan Arch lain:

```sh
cd linux/packaging/arch
makepkg -si
```

Pakej `anime-games-launcher-bin` memuat turun arkib rilis yang sama, memasang aplikasi ke `/opt/anime-games-launcher`, pautan `/usr/bin/anime-games-launcher`, entri menu dan ikon. Senarai `depends` dalam PKGBUILD meliputi pustaka GUI yang diperlukan. Untuk naik taraf versi, kemas kini `pkgver` dan `sha256sums` (dicetak oleh `linux/build-release.sh`) dalam `linux/packaging/arch/PKGBUILD`.

> Nota: `makepkg` memerlukan asas `base-devel` (`sudo pacman -S --needed base-devel`). Pakej ini belum dihantar ke AUR; ia dibina dari folder `packaging/arch` dalam repo ini.

### Jalankan terus tanpa memasang

```sh
tar -xzf AnimeGamesLauncher-Linux-1.3.0-x86_64.tar.gz
./anime-games-launcher-1.3.0/anime-games-launcher
```

## Cara guna di Linux

### Melancarkan game

Butang utama kad (mod **Buka melalui launcher** ON) dan butang **Main terus** memilih arahan secara automatik mengikut keutamaan ini:

1. **Arahan tersuai** yang anda simpan melalui butang **Arahan...** pada kad (jika ada). Arahan ini dijalankan dengan `/bin/sh -c` dan boleh menggunakan `%folder%`, `%exe%` dan `%launcher%` (diganti dengan laluan penuh yang telah di-quote).
2. **Steam** - jika folder game berada di dalam pustaka Steam (`.../steamapps/common/<folder>`) dan `steam` ada dalam `PATH` (atau Steam Flatpak `com.valvesoftware.Steam` dikesan). Arahan: `steam steam://rungameid/<appid>`. Pada Linux, Steam sendiri yang menjalankan game melalui Proton.
3. **Wine + launcher rasmi** (butang utama) atau **Wine + exe game** (Main terus) - jika `wine` atau `wine64` ada dalam `PATH`. Jika launcher berada dalam prefix Wine (`.../drive_c/...`), `WINEPREFIX` yang sepadan ditetapkan secara automatik.

Butang **Arahan...** memaparkan arahan automatik yang akan digunakan (atau punca tiada arahan, contohnya jika Wine/Steam tiada), dan membolehkan anda menyimpan arahan sendiri. Butang **Main terus** sentiasa wujud di bawah butang utama.

Selepas arahan dilancarkan, Anime Games Launcher mengecil dan muncul semula apabila proses game/launcher tamat (dipantau melalui `/proc`).

> Pada Windows (mod pratonton) tiada shell Linux, jadi butang lancar hanya memaparkan arahan yang akan dijalankan - tiada proses sebenar dimulakan. **Ini belum diuji dengan game sebenar di Linux**; lihat [Had](#had-dan-perkara-yang-perlu-diketahui).

### Memindahkan game

Dialog **Pindah** berfungsi seperti versi Windows, dengan perbezaan Linux:

- **Drive tujuan** = titik mount lain yang cukup ruang (sistem fail pseudo seperti `/proc`, `/sys`, `/dev`, `/run/user`, mount loop/snap dan partition sistem `/boot`, `/boot/efi`, `/efi` ditapis keluar). Kad drive menunjukkan ruang kosong sebenar, sistem fail dan lencana *Disyorkan* / *Ruang tidak cukup*.
- **Kekalkan lokasi asal (symlink)** (lalai ON) mencipta **symlink** di lokasi lama yang menunjuk ke lokasi baharu, supaya pelancar Wine, Steam (jika folder dikaitkan), Heroic, Lutris dan shortcut sedia ada terus berfungsi. Jika game sudah mempunyai symlink lama, semuanya dipaut semula ke destinasi baharu.
- Aliran **"Buat ruang di X dahulu (pilihan)"** - game lain di drive tujuan boleh dipindahkan keluar dahulu sebelum game utama masuk (langkah berurutan dalam satu klik **Mula Pindah**).
- Pemindahan sebenar: **salin -> sahkan (bilangan fail, saiz, kandungan) -> padam sumber / tukar kepada symlink**. Sumber tidak disentuh sehingga salinan disahkan. Jika dibatalkan sebelum peringkat pemuktamad, salinan separa di destinasi dipadam dan sumber kekal.
- **Pindahan rentas sistem fail mahupun dalam sistem fail sama** menggunakan aliran yang sama: fail disalin ke destinasi, kandungan disahkan sepenuhnya, kemudian sumber dipadam (atau ditukar kepada symlink). Tiada `rename` rentas direktori digunakan untuk data game.
- Jika game masih berjalan (proses dengan exe dalam folder game, termasuk melalui symlink lama), pindahan disekat untuk game itu.
- Selepas berjaya, lokasi baharu disimpan ke `settings.ini` (`custom.<id>=...`) supaya game kekal dikesan walaupun tanpa symlink.

### Arahan tersuai

Contoh arahan yang berguna (butang **Arahan...**):

```sh
# Lancar melalui Heroic / Lutris atau skrip sendiri
heroic://launch/...
# Wine dengan prefix tertentu
env WINEPREFIX="$HOME/.wine-hoyoplay" wine "%launcher%"
# Flatpak Steam dengan app id tertentu
flatpak run com.valvesoftware.Steam steam://rungameid/2358720
```

## Persekitaran pembangun dan pratonton

Pada mesin tanpa Linux (contohnya semasa membangunkan di Windows), aplikasi yang sama boleh dijalankan dalam **mod pratonton**:

- Di Windows, mod pratonton diaktifkan secara automatik (`AGL_PREVIEW=1` memaksa mod ini pada mana-mana OS).
- Dalam mod pratonton: drive dan 8 game adalah **data contoh** (bukan cakera sebenar), tiada fail disentuh. Butang **Pindah** menjalankan **simulasi** (skrin kemajuan, keputusan, batal, silang-tutup semasa pindah) tanpa menyalin fail. Butang lancar memaparkan arahan yang dirancang dan tidak menjalankan apa-apa. Tetapan ditulis ke `%APPDATA%\AnimeGamesLauncher-Linux\settings.ini` di Windows.
- Di Linux sebenar mod pratonton hanya aktif jika `AGL_PREVIEW=1` ditetapkan; tanpa itu aplikasi menggunakan `/proc`, mount sebenar dan fail sebenar.

## Tetapan

Fail: `${XDG_CONFIG_HOME:-~/.config}/AnimeGamesLauncher/settings.ini` (atau `AGL_LINUX_CONFIG_DIR` jika ditetapkan).

```ini
# Anime Games Launcher settings (Linux)
custom.genshin=/home/adli/Games/Genshin Impact game
language=ms
launch_mode=launcher
junction=1
```

| Kunci | Maksud |
| --- | --- |
| `custom.<gameId>` | Laluan folder pilihan untuk game berkenaan (`genshin`, `starrail`, `zzz`, `petitplanet`, `nte`, `wutheringwaves`, `silverpalace`, `endfield`). Diutamakan semasa pengesanan; disimpan automatik selepas pindah berjaya. |
| `language` | `ms` (Bahasa Melayu, lalai) atau `en` (English). |
| `launch_mode` | `launcher` (lalai - butang utama membuka launcher rasmi) atau `direct` (butang utama melancarkan game terus). |
| `junction` | Keutamaan suis **Kekalkan lokasi asal (symlink)**: `1` = ON (lalai), `0` = OFF. |

Arahan tersuai disimpan sebagai `launch.<gameId>=...` dalam fail yang sama.

## Bina daripada sumber

Prasyarat: **.NET 8 SDK** (`dotnet` dalam `PATH`, atau tetapkan `DOTNET=/laluan/ke/dotnet`).

```sh
cd linux
dotnet build src/AnimeGamesLauncher.Linux/AnimeGamesLauncher.Linux.csproj      # bina aplikasi
dotnet run --project tests/AnimeGamesLauncher.Linux.Core.Tests                  # ujian teras (72 ujian)
./build-release.sh                                                              # arkib rilis ke dist-linux/
```

`build-release.sh` menjalankan `dotnet publish -r linux-x64 --self-contained true -p:PublishSingleFile=true` dan menghasilkan `dist-linux/AnimeGamesLauncher-Linux-<versi>-x86_64.tar.gz` (aplikasi, `install.sh`, `.desktop`, ikon, `LICENSE`) beserta SHA-256. Skrip ini boleh dijalankan dengan `bash` di Linux, WSL, Git Bash atau macOS. Versi dibaca daripada `<Version>` dalam `src/AnimeGamesLauncher.Linux/AnimeGamesLauncher.Linux.csproj` jika tidak diberi sebagai argumen.

## Ujian

| Skrip | Kegunaan |
| --- | --- |
| `dotnet run --project tests/AnimeGamesLauncher.Linux.Core.Tests` | Ujian teras Linux (72 ujian, tanpa dependensi luar): laluan, drive dan cadangan drive, katalog dan pengesanan 8 game, rencana lancar (Steam/Wine/arahan tersuai), pindah (salin -> sahkan -> padam/symlink, batal, semakan ruang, buat ruang), tetapan, imbasan folder. Berjalan pada mana-mana OS (di Windows, laluan POSIX dinormalkan kepada pemacu semasa). |
| Mod pratonton UI | Lihat [Persekitaran pembangun dan pratonton](#persekitaran-pembangun-dan-pratonton). Pada Windows, UI Avalonia penuh boleh dijalankan dengan data contoh untuk menyemak susun atur, dialog dan aliran. |

**Belum diuji secara automatik pada Linux sebenar** (lihat di bawah).

## Struktur folder

```
linux\
  install.sh                         Pemasang (per-pengguna lalai; --system; --uninstall)
  build-release.sh                   Bina arkib rilis (self-contained single file)
  README.md                          Dokumen ini
  packaging\
    anime-games-launcher.desktop     Entri menu (rujukan; install.sh menjana versi sendiri)
    anime-games-launcher.png         Ikon 256x256 (salinan src/Assets/AppIcon.png)
    arch\PKGBUILD                    Pakej Arch / CachyOS (anime-games-launcher-bin)
  src\
    AnimeGamesLauncher.Linux.Core\   Pustaka teras (net8.0), tanpa UI:
      LinuxPath.cs                   Laluan POSIX, petikan shell, Kbytes, pautan simbolik
      LinuxDrives.cs                 Mount sebenar (/proc/self/mountinfo), statvfs, cadangan drive
      LinuxGameCatalog.cs            Katalog & pengesanan 8 game, folder Steam, resolusi symlink
      LinuxFolderScanner.cs          Imbasan saiz folder & semakan kewujudan
      LinuxMoveService.cs            Enjin pindah: sahkan -> salin -> sahkan -> padam/symlink
      LinuxProcesses.cs              Proses berjalan melalui /proc
      LinuxLauncher.cs               Rencana lancar (Steam / Wine / arahan tersuai) & buka folder
      LinuxSettings.cs               settings.ini
      PreviewData.cs                 Data contoh untuk mod pratonton
      Models.cs                      Model & LinuxEnvironment
    AnimeGamesLauncher.Linux\        Aplikasi desktop Avalonia 11.3.24 (net8.0):
      Program.cs, App.axaml(.cs)     Permulaan aplikasi, tema & gaya (palet sama dengan Windows)
      MainWindow.axaml(.cs)          UI penuh: pustaka, dialog Pindah, kemajuan, keputusan, arahan, laluan
      UI\                            View model & LocExtension
      Assets\                        Ikon dan karya seni (dipaut dari src/Assets - satu sumber)
  tests\
    AnimeGamesLauncher.Linux.Core.Tests\   Ujian teras (konsol)
```

`src/Core/Loc.cs` (jadual teks Bahasa Melayu/English) dikongsi dengan versi Windows melalui pautan `<Compile Include="..\..\..\src\Core\Loc.cs">` - satu sumber untuk kedua-dua aplikasi.

## Had dan perkara yang perlu diketahui

- **Belum diuji pada Linux sebenar oleh pembangun.** Kod telah dibina dan ujian teras (72) lulus, UI telah disemak dalam mod pratonton di Windows, tetapi aplikasi rilis belum dijalankan pada CachyOS/Bazzite atau mana-mana Linux sebenar dalam persekitaran pembangunan (tiada VM/WSL/Docker yang tersedia). Sila uji di VM anda dan laporkan sebarang isu.
- **Pengesanan folder game** menggunakan lokasi lazim Linux: folder Steam (`steamapps/common`, termasuk pustaka tambahan), `~/Games` dan subfoldernya (`Games/HoYoPlay`, `Games/Heroic`, `HoYoPlay`, `KuroGames Launcher`, `GRYPHLINK`, ...), folder prefix Wine dan Proton (`~/.wine/drive_c/...`, `compatdata/*/pfx/drive_c/...` dengan `Program Files/...`), serta titik mount lain (`/mnt`, `/media`, `/run/media/<pengguna>`, `/games`, `/data`, `/opt/games`, `/srv/games`). Jika game berada di tempat lain, gunakan **Tukar lokasi...** pada kad.
- **Junction Windows tidak dipindahkan maknanya ke Linux**: versi Linux mencipta **symlink** dan mengesan symlink sedia ada. Game yang dipindah dari Windows ke Linux perlu diletakkan semula melalui **Tukar lokasi...**.
- **Wine**: anime games ini ialah aplikasi Windows; tanpa Wine atau Steam/Proton, butang lancar automatik tidak tersedia sehingga anda menyimpan arahan tersuai (contohnya untuk Heroic/Lutris). Aplikasi tidak memasang Wine atau Proton secara automatik.
- **Symlink dan mount**: untuk symlink berfungsi selepas reboot, drive tujuan mesti di-mount pada laluan yang sama (contohnya melalui `/etc/fstab` atau automount desktop). Jika tidak, pautan lama akan rosak - pindahkan game kembali atau tukar lokasi.
- **Sistem fail**: pindahan berfungsi pada ext4, btrfs, xfs, exFAT, NTFS-3G dan lain-lain kerana ia menyalin fail biasa (bukan `rename` rentas sistem fail). Simpan akaun bit exFAT/FAT32 untuk folder yang sangat besar tidak menjadi masalah kerana hanya salinan fail dibuat, tetapi metadata pemilik/izin mungkin berbeza selepas pindah.
- **Folder sistem**: titik mount pseudo dan partition sistem ditapis daripada senarai drive tujuan (lihat [Memindahkan game](#memindahkan-game)); `/` (drive sistem) boleh dipilih dan cadangan destinasi lalainya ialah `~/Games`.
- **Teori tidak diuji**: mod `--system` (`sudo ./install.sh --system`), `PKGBUILD` `makepkg -si`, pelancaran melalui Steam/Proton sebenar dan Wine sebenar dengan game sebenar. Skrip `install.sh` telah diuji dengan `sh` (Git Bash) untuk pemasangan, naik taraf dan nyahpasang ke `$HOME` sementara.
