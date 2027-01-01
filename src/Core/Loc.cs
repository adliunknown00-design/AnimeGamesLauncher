using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;

namespace AnimeGamesLauncher.Core
{
    /// <summary>
    /// Tiny two-language string table. Bahasa Melayu ("ms") is the default; English ("en") is optional.
    /// Code calls Loc.Get("Key") / Loc.Format("Key", args); XAML binds to Loc.Current["Key"] and updates live.
    /// </summary>
    public sealed class Loc : INotifyPropertyChanged
    {
        public const string Malay = "ms";
        public const string English = "en";

        private static readonly Dictionary<string, string[]> Table = BuildTable();
        private static Dictionary<string, string[]> _building;
        private static readonly Loc Single = new Loc();

        private string _language = Malay;

        /// <summary>Instance used as the binding source for the XAML markup extension.</summary>
        public static Loc Current { get { return Single; } }

        public static string Language { get { return Single._language; } }

        public static bool IsEnglish { get { return Single._language == English; } }

        /// <summary>Raised after the language actually changes.</summary>
        public static event EventHandler LanguageChanged;

        public event PropertyChangedEventHandler PropertyChanged = delegate { };

        /// <summary>Indexer used by XAML: Binding("[(Key)]", Source=Loc.Current).</summary>
        public string this[string key] { get { return Get(key); } }

        public static string Normalize(string language)
        {
            if (string.IsNullOrWhiteSpace(language)) return Malay;
            string value = language.Trim().ToLowerInvariant();
            if (value == "en" || value == "en-us" || value == "en-gb" || value == "english") return English;
            return Malay;
        }

        public static void SetLanguage(string language)
        {
            string next = Normalize(language);
            if (next == Single._language) return;
            Single._language = next;
            // WPF listens for "Item[]", Avalonia's INotifyPropertyChanged accessor listens for the
            // indexer's CLR name "Item". Raising both keeps every binding in both apps live.
            try { Single.PropertyChanged(Single, new PropertyChangedEventArgs("Item[]")); } catch { }
            try { Single.PropertyChanged(Single, new PropertyChangedEventArgs("Item")); } catch { }
            EventHandler handler = LanguageChanged;
            if (handler != null) handler(null, EventArgs.Empty);
        }

        public static string Get(string key)
        {
            string[] values;
            if (key != null && Table.TryGetValue(key, out values))
            {
                return Single._language == English ? values[1] : values[0];
            }
            return key ?? string.Empty;
        }

        public static string Format(string key, params object[] args)
        {
            return string.Format(CultureInfo.InvariantCulture, Get(key), args);
        }

        private static void Add(string key, string malay, string english)
        {
            _building[key] = new[] { malay, english };
        }

        private static Dictionary<string, string[]> BuildTable()
        {
            Dictionary<string, string[]> t = new Dictionary<string, string[]>(StringComparer.Ordinal);
            _building = t;

            // ---------- Common ----------
            Add("Common_Close", "Tutup", "Close");
            Add("Common_Back", "Kembali", "Back");
            Add("Common_Or", " atau ", " or ");
            Add("Common_And", " dan ", " and ");
            Add("Common_Yes", "Ya", "Yes");
            Add("Common_No", "Tidak", "No");
            Add("Common_OK", "OK", "OK");

            // ---------- Header / library / footer ----------
            Add("Header_Subtitle",
                "Akses, main dan pindah game anime anda antara drive dengan selamat",
                "Access, play and move your anime games safely between drives");
            Add("Header_LauncherMode", "Buka melalui launcher", "Open via launcher");
            Add("Header_LauncherModeTip",
                "Buka launcher rasmi (HoYoPlay, Gryphline, Kuro, Silver Palace, NTE) apabila butang utama ditekan, supaya kemas kini game diurus oleh launcher. Matikan untuk terus melancarkan fail exe game.",
                "Open the official launcher (HoYoPlay, Gryphline, Kuro, Silver Palace, NTE) when the main button is pressed, so game updates are handled by the launcher. Turn off to launch the game executable directly.");
            Add("Header_Refresh", "Imbas semula", "Rescan");
            Add("Header_RefreshTip", "Imbas semula drive, lokasi game dan ruang kosong", "Rescan drives, game locations and free space");
            Add("Header_LanguageTip", "Tukar bahasa antara muka", "Change the interface language");
            Add("Header_StatsDrives", "{0} drive  \u00b7  {1} kosong", "{0} drives  \u00b7  {1} free");

            Add("Library_Title", "Perpustakaan game", "Game library");
            Add("Library_Hint",
                "Klik Pindah untuk pindah game atau buat ruang di drive C: / D: dahulu",
                "Click Move to move a game or make room on drive C: / D: first");
            Add("Library_StatsInstalled", "{0} daripada {1} game dipasang", "{0} of {1} games installed");

            Add("Footer_NotePrefix",
                "Lokasi game dikesan automatik di semua drive tempatan. Pilihan ",
                "Game locations are detected automatically on all local drives. The ");
            Add("Footer_NoteJunction", "Kekalkan lokasi asal (junction)", "Keep original location (junction)");
            Add("Footer_NoteSuffix",
                " memastikan launcher asal (HoYoPlay, Gryphline, Kuro, Silver Palace, NTE) terus menjumpai game selepas dipindahkan. Tutup game sebelum memindahkannya.",
                " option keeps the official launcher (HoYoPlay, Gryphline, Kuro, Silver Palace, NTE) finding the game after it is moved. Close the game before moving it.");

            // ---------- Card (XAML + GameCardItem) ----------
            Add("Card_Location", "LOKASI", "LOCATION");
            Add("Card_Size", "SAIZ", "SIZE");
            Add("Card_Move", "Pindah", "Move");
            Add("Card_MoveTip", "Pindah game ini ke drive lain atau buat ruang dahulu", "Move this game to another drive or make room first");
            Add("Card_FindFolderTip", "Pilih folder game secara manual jika ia dipasang di lokasi lain", "Choose the game folder manually if it is installed in another location");
            Add("Card_LinkText", "Pautan: {0}", "Link: {0}");
            Add("Card_LinkTip", "Junction lama yang masih menunjuk ke lokasi sebenar:\n{0}", "Old junctions that still point to the real location:\n{0}");
            Add("Card_NotFound", "Tidak dijumpai di drive tempatan", "Not found on local drives");
            Add("Card_CountingSize", "Mengira saiz\u2026", "Calculating size\u2026");
            Add("Card_StatusNotInstalled", "Belum dipasang", "Not installed");
            Add("Card_StatusRunning", "Sedang berjalan", "Running");
            Add("Card_StatusLinked", "Pautan junction", "Junction link");
            Add("Card_StatusInstalled", "Dipasang", "Installed");
            Add("Card_Play", "Main", "Play");
            Add("Card_OpenLauncher", "Buka launcher", "Open launcher");
            Add("Card_PlayTip", "Lancarkan game", "Launch the game");
            Add("Card_LauncherTip", "{0} \u2014 untuk main, pasang atau kemas kini game", "{0} \u2014 to play, install or update the game");
            Add("Card_PlayDirect", "Main terus", "Play directly");
            Add("Card_PlayDirectTip",
                "Lancar terus fail exe game tanpa melalui launcher (kemas kini dibuat melalui launcher sahaja)",
                "Launch the game executable directly without the launcher (updates are handled through the launcher only)");
            Add("Card_OpenLauncherTip", "Buka launcher rasmi game ini", "Open this game's official launcher");
            Add("Card_ChangeLocation", "Tukar lokasi\u2026", "Change location\u2026");
            Add("Card_FindFolder", "Cari folder\u2026", "Find folder\u2026");

            // ---------- Drive summary / target / eviction ----------
            Add("Drive_FreeSuffix", " kosong", " free");
            Add("Drive_OfTotal", "daripada {0}", "of {0}");
            Add("Drive_GamesOne", "{0} game  \u00b7  {1}", "{0} game  \u00b7  {1}");
            Add("Drive_GamesMany", "{0} game  \u00b7  {1}", "{0} games  \u00b7  {1}");
            Add("Drive_NoGames", "Tiada game di sini", "No games here");
            Add("Drive_MostSpacious", "Paling lapang", "Most spacious");
            Add("Drive_DefaultFixedLabel", "Cakera Tempatan", "Local Disk");
            Add("Drive_DefaultNoLabel", "Tanpa Label", "No Label");
            Add("Drive_TypeFixed", "Pemacu tetap", "Fixed drive");
            Add("Drive_TypeRemovable", "Pemacu boleh alih", "Removable drive");
            Add("Drive_TypeNetwork", "Drive rangkaian", "Network drive");
            Add("Drive_TypeRam", "Cakera RAM", "RAM disk");
            Add("Drive_TypeOther", "Pemacu", "Drive");

            Add("Target_FreeSuffix", " kosong", " free");
            Add("Target_Total", "{0} jumlah", "{0} total");
            Add("Target_Recommended", "Disyorkan", "Recommended");
            Add("Target_NotEnough", "Ruang tidak cukup", "Not enough space");
            Add("Target_Network", "Rangkaian", "Network");
            Add("Target_Empty", "Kosong", "Empty");
            Add("Target_Enough", "Ruang cukup", "Enough space");

            Add("Eviction_LinkSuffix", "  (pautan: {0})", "  (link: {0})");
            Add("Eviction_CountingSize", "Mengira saiz\u2026", "Calculating size\u2026");
            Add("Eviction_Option", "{0}  \u00b7  {1} kosong", "{0}  \u00b7  {1} free");
            Add("Eviction_RecommendedSuffix", "  (Disyorkan)", "  (Recommended)");
            Add("Eviction_NoDrive", "Tiada drive lain yang cukup ruang", "No other drive has enough space");

            // ---------- Move dialog ----------
            Add("Move_Kicker", "PINDAH GAME", "MOVE GAME");
            Add("Move_Title", "Pindah {0}", "Move {0}");
            Add("Move_Subtitle",
                "Pilih drive tujuan. Game disalin dan disahkan sepenuhnya di lokasi baharu sebelum folder asal ditukar. Jika drive tujuan sudah mempunyai game lain, anda boleh memindahkannya keluar dahulu untuk mengosongkan ruang.",
                "Choose a destination drive. The game is copied and fully verified in the new location before the original folder is changed. If the destination drive already has other games, you can move them out first to free up space.");
            Add("Move_TargetTitle", "1  \u00b7  Pilih drive tujuan", "1  \u00b7  Choose destination drive");
            Add("Move_TargetSubtitle",
                "Game disalin dahulu dan disahkan sepadan, kemudian lokasi asal ditukar menjadi junction.",
                "The game is copied and verified first, then the original location is turned into a junction.");
            Add("Move_ExistingJunctions", "Junction sedia ada: {0}", "Existing junctions: {0}");
            Add("Move_JunctionNetwork",
                "Junction tidak disokong untuk drive rangkaian. Fail akan dipindah tanpa pautan di lokasi asal, jadi launcher asal (HoYoPlay, Gryphline, Kuro, Silver Palace, NTE) mungkin perlu ditetapkan semula kepada lokasi game yang baharu.",
                "Junctions are not supported on network drives. Files will be moved without a link at the original location, so the official launcher (HoYoPlay, Gryphline, Kuro, Silver Palace, NTE) may need to be pointed to the game's new location.");
            Add("Move_JunctionLocal",
                "Sangat disyorkan. Junction (pintu palsu NTFS) dikekalkan di lokasi asal supaya launcher asal (HoYoPlay, Gryphline, Kuro, Silver Palace, NTE) dan shortcut sedia ada terus menjumpai game tanpa tetapan semula.",
                "Highly recommended. A junction (NTFS folder link) is kept at the original location so the official launcher (HoYoPlay, Gryphline, Kuro, Silver Palace, NTE) and existing shortcuts keep finding the game without reconfiguring.");
            Add("Move_KeepJunction", "Kekalkan lokasi asal (junction)", "Keep original location (junction)");
            Add("Move_PlanTitle", "Rancangan pemindahan", "Move plan");
            Add("Move_Start", "Mula Pindah", "Start Move");
            Add("Move_EvictionTitle", "Buat ruang di {0} dahulu (pilihan)", "Make room on {0} first (optional)");
            Add("Move_NoOtherDrive", "Tiada drive lain selain {0}. Sambungkan atau pasang drive lain dahulu.", "No other drive besides {0}. Connect or add another drive first.");
            Add("Move_NoTarget", "Tiada drive tujuan yang tersedia.", "No destination drive available.");
            Add("Move_SameDestination", "Dua game menggunakan lokasi tujuan yang sama: {0}. Pilih drive tujuan lain.", "Two games use the same destination: {0}. Choose another destination drive.");
            Add("Move_GameRunning", "{0} sedang berjalan. Tutup game itu dahulu sebelum memindahkannya.", "{0} is running. Close it before moving it.");
            Add("Move_EvictionsTooBig",
                "Ruang di {0} tidak cukup untuk memindahkan {1} ke sana serentak. Pilih drive tujuan lain untuk game tersebut.",
                "There is not enough space on {0} to move {1} there at the same time. Choose another destination drive for those games.");
            Add("Move_Enough", "Cukup ruang di {0}. {1} kosong", "Enough space on {0}. {1} free");
            Add("Move_EnoughFreedOne", " + {0} dikosongkan daripada 1 game", " + {0} freed by moving out 1 game");
            Add("Move_EnoughFreedMany", " + {0} dikosongkan daripada {1} game", " + {0} freed by moving out {1} games");
            Add("Move_Need", "  \u00b7  perlu {0} (termasuk simpanan {1})", "  \u00b7  needs {0} (including {1} reserve)");
            Add("Move_Remaining", "  \u00b7  baki selepas pindah \u2248 {0}.", "  \u00b7  remaining after move \u2248 {0}.");
            Add("Move_NotEnough", "Ruang tidak cukup di {0}. Perlu {1} (termasuk simpanan {2}), kosong {3}.", "Not enough space on {0}. Needs {1} (including {2} reserve), only {3} free.");
            Add("Move_StillShortOne", " Selepas memindahkan 1 game keluar, masih kurang {0}.", " After moving 1 game out, still short by {0}.");
            Add("Move_StillShortMany", " Selepas memindahkan {0} game keluar, masih kurang {1}.", " After moving {0} games out, still short by {1}.");
            Add("Move_TickBelow", " Tandakan game di bawah untuk dipindah keluar dahulu.", " Tick the games below to move them out first.");
            Add("Move_NoEvictable", " Tiada game lain di {0} yang boleh dipindahkan keluar.", " No other games on {0} can be moved out.");
            Add("Move_EvictCaptionEnough",
                "Ruang di {0} sudah cukup, tetapi anda masih boleh memindahkan game lain di {0} keluar dahulu untuk mengosongkan drive ini sebelum {1} dipindah masuk.",
                "There is already enough space on {0}, but you can still move other games on {0} out first to free up this drive before {1} is moved in.");
            Add("Move_EvictCaptionShort",
                "Ruang di {0} tidak cukup untuk {1}. Tandakan game lain di {0} yang mahu dipindahkan ke drive lain dahulu \u2014 ia akan dipindah sebelum {1} masuk.",
                "There is not enough space on {0} for {1}. Tick other games on {0} to move to another drive first \u2014 they will be moved before {1} is moved in.");
            Add("Move_PlanEvict", "Langkah {0}  \u00b7  Pindah keluar {1} ({2}):  {3}  \u2192  {4}", "Step {0}  \u00b7  Move out {1} ({2}):  {3}  \u2192  {4}");
            Add("Move_PlanMain", "Langkah {0}  \u00b7  Pindah {1} ({2}):  {3}  \u2192  {4}", "Step {0}  \u00b7  Move {1} ({2}):  {3}  \u2192  {4}");
            Add("Move_EstimateOne", "1 langkah  \u00b7  {0} akan dipindah", "1 step  \u00b7  {0} will be moved");
            Add("Move_EstimateMany", "{0} langkah  \u00b7  {1} akan dipindah", "{0} steps  \u00b7  {1} will be moved");
            Add("Move_PlanJunctionKept", "  \u00b7  junction dikekalkan di lokasi lama", "  \u00b7  junction kept at the old location");
            Add("Move_PlanNoJunction", "  \u00b7  tanpa junction (lokasi lama dipadam)", "  \u00b7  no junction (old location deleted)");
            Add("Move_HintNoSpace", "Ruang tidak cukup \u2014 pilih game untuk dipindah keluar dahulu atau pilih drive lain.", "Not enough space \u2014 pick games to move out first or choose another drive.");
            Add("Move_HintSafe", "Folder asal tidak disentuh sehingga salinan di tujuan disahkan sepenuhnya.", "The original folder is not touched until the copy at the destination is fully verified.");
            Add("Move_HintNoJunctionSuffix", " Tanpa junction, launcher asal mungkin perlu ditetapkan semula kepada lokasi baharu.", " Without a junction, the official launcher may need to be pointed to the new location.");

            // ---------- Progress overlay ----------
            Add("Progress_Kicker", "LANGKAH {0} DARIPADA {1}", "STEP {0} OF {1}");
            Add("Progress_KickerSample", "LANGKAH 1 DARIPADA 1", "STEP 1 OF 1");
            Add("Progress_StepEvict", "  \u00b7  pindah keluar dahulu", "  \u00b7  moved out first");
            Add("Progress_StepMain", "  \u00b7  game utama", "  \u00b7  main game");
            Add("Progress_Moving", "Memindahkan {0}", "Moving {0}");
            Add("Progress_PathJunction", "   \u00b7   Junction akan dibuat", "   \u00b7   Junction will be created");
            Add("Progress_PathNoJunction", "   \u00b7   Tanpa junction", "   \u00b7   No junction");
            Add("Progress_Checking", "Menyemak...", "Checking...");
            Add("Progress_CheckingDetail", "Menyemak folder dan ruang kosong", "Checking folders and free space");
            Add("Progress_CheckingMessage", "Menyemak folder dan ruang kosong...", "Checking folders and free space...");
            Add("Progress_FilesSample", "0 / \u2026 fail", "0 / \u2026 files");
            Add("Progress_FilesOf", "{0} / {1} fail", "{0} / {1} files");
            Add("Progress_Cancel", "Batalkan", "Cancel");
            Add("Progress_Cancelling", "Membatalkan...", "Cancelling...");
            Add("Progress_CancellingMessage", "Membatalkan pemindahan...", "Cancelling the move...");
            Add("Progress_LabelCopied", "DISALIN", "COPIED");
            Add("Progress_LabelSpeed", "KELAJUAN", "SPEED");
            Add("Progress_LabelEta", "BAKI MASA", "TIME LEFT");
            Add("Progress_SpeedNote", "purata semasa", "current average");
            Add("Progress_EtaNote", "anggaran", "estimate");
            Add("Progress_Note",
                "Folder asal tidak diubah sehingga salinan disahkan. Anda boleh batalkan semasa proses menyalin; folder game tersebut kekal di tempat asal.",
                "The original folder is not changed until the copy is verified. You can cancel while copying; the game folder stays where it was.");
            Add("Progress_PhaseCopying", "Menyalin fail", "Copying files");
            Add("Progress_PhaseCopyingHint", "Jangan tutup aplikasi", "Do not close the app");
            Add("Progress_PhaseVerifying", "Mengesahkan salinan", "Verifying the copy");
            Add("Progress_PhaseVerifyingHint", "Membandingkan fail dan saiz", "Comparing files and sizes");
            Add("Progress_PhaseFinalizing", "Memuktamadkan", "Finalizing");
            Add("Progress_PhaseFinalizingHint", "Mengemas kini lokasi folder", "Updating the folder location");
            Add("Progress_PhaseDone", "Selesai", "Done");
            Add("Progress_PhaseDoneHint", "Memuat semula senarai", "Reloading the list");
            Add("Progress_PhaseCancelled", "Dibatalkan", "Cancelled");
            Add("Progress_PhaseCancelledHint", "Folder asal tidak diubah", "Original folder not changed");

            // ---------- Result overlay ----------
            Add("Result_From", "Dari", "From");
            Add("Result_To", "Ke", "To");
            Add("Result_Size", "Saiz", "Size");
            Add("Result_Time", "Masa", "Time");
            Add("Result_Link", "Pautan", "Link");
            Add("Result_OpenDestination", "Buka folder tujuan", "Open destination folder");
            Add("Result_TitleSuccess", "Pemindahan selesai!", "Move complete!");
            Add("Result_SubtitleMulti", "{0} pemindahan berjaya. {1} kini berada di {2}.", "{0} moves completed successfully. {1} is now at {2}.");
            Add("Result_SubtitleSingle", "Game berjaya dipindahkan.", "The game was moved successfully.");
            Add("Result_SizeFiles", "{0} \u00b7 {1} fail", "{0} \u00b7 {1} files");
            Add("Result_JunctionCreated", "Junction dibuat di {0} \u2014 launcher dan shortcut lama masih berfungsi", "Junction created at {0} \u2014 the launcher and old shortcuts still work");
            Add("Result_NoJunction", "Tiada junction \u2014 lokasi lama telah dipadam", "No junction \u2014 the old location was deleted");
            Add("Result_TitleCancelled", "Pemindahan dibatalkan", "Move cancelled");
            Add("Result_CancelDetail", "Folder asal tidak diubah.", "The original folder was not changed.");
            Add("Result_CancelLead", "Pemindahan dibatalkan.", "Move cancelled.");
            Add("Result_CancelPrefixGame", "Pemindahan {0} dibatalkan.", "Moving {0} was cancelled.");
            Add("Result_CancelPrefix", "Pemindahan dibatalkan.", "Move cancelled.");
            Add("Result_TitleFailed", "Pemindahan tidak berjaya", "Move failed");
            Add("Result_UnknownError", "Ralat tidak diketahui.", "Unknown error.");
            Add("Result_StepJunction", "  (junction di {0})", "  (junction at {0})");
            Add("Result_StepNoJunction", "  (tanpa junction)", "  (no junction)");
            Add("Result_NoteEvicted", "Dipindahkan keluar dahulu untuk buat ruang:", "Moved out first to make room:");
            Add("Result_NoteDone", "Langkah yang telah selesai (tidak dibatalkan):", "Steps already completed (not cancelled):");
            Add("Result_ElapsedSeconds", "{0} saat", "{0} s");
            Add("Result_OpenFolderFailed", "Tidak dapat membuka folder:\n{0}", "Could not open the folder:\n{0}");
            Add("Result_DestinationMissing", "Folder tujuan tidak dijumpai:\n{0}", "Destination folder not found:\n{0}");

            // ---------- Message boxes / folder picker ----------
            Add("Msg_LauncherMissing",
                "Launcher untuk {0} tidak dijumpai di lokasi lazim.\n\nPasang atau kemas kini launcher rasmi (HoYoPlay / Kuro / Gryphline / Silver Palace / NTE) dahulu.",
                "The launcher for {0} was not found in the usual locations.\n\nInstall or update the official launcher (HoYoPlay / Kuro / Gryphline / Silver Palace / NTE) first.");
            Add("Msg_ExeMissing",
                "Executable game untuk {0} tidak dijumpai dalam folder pemasangannya.\n\nBuka launcher rasmi untuk membaiki pemasangan, atau \"Tukar lokasi\u2026\" untuk memilih folder lain.",
                "The game executable for {0} was not found in its installation folder.\n\nOpen the official launcher to repair the installation, or \"Change location\u2026\" to choose another folder.");
            Add("Msg_NotInstalled",
                "{0} belum dipasang di PC ini.\n\nBuka launcher rasmi untuk memasang atau mengemas kininya, atau \"Cari folder\u2026\" untuk memilih folder pemasangan sedia ada.",
                "{0} is not installed on this PC yet.\n\nOpen the official launcher to install or update it, or \"Find folder\u2026\" to choose an existing installation folder.");
            Add("Msg_FileMissing", "Fail yang hendak dibuka tidak dijumpai:\n{0}", "The file to open was not found:\n{0}");
            Add("Msg_CannotOpen", "Tidak dapat membuka {0}:\n{1}", "Could not open {0}:\n{1}");
            Add("Msg_InvalidFolderPath", "Laluan folder tidak sah:\n{0}", "Invalid folder path:\n{0}");
            Add("Msg_ChooseFolderNotDrive", "Sila pilih folder game, bukan keseluruhan drive.", "Please choose a game folder, not the whole drive.");
            Add("Msg_NotValidGameFolder",
                "Folder yang dipilih bukan folder {0} yang sah.\n\nPastikan folder itu mengandungi {1}.",
                "The selected folder is not a valid {0} folder.\n\nMake sure the folder contains {1}.");
            Add("FindFolder_Description", "Pilih folder pemasangan {0} (mengandungi {1})", "Choose the installation folder for {0} (contains {1})");
            Add("Msg_MoveStillRunning",
                "Pemindahan masih berjalan.\n\nBatalkan pemindahan dan tutup Anime Games Launcher?",
                "A move is still in progress.\n\nCancel the move and close Anime Games Launcher?");
            Add("Msg_UnexpectedError", "Maaf, berlaku ralat tidak dijangka:\n\n{0}", "Sorry, an unexpected error occurred:\n\n{0}");

            // ---------- Move engine ----------
            Add("Engine_InvalidOptions", "Pilihan pemindahan tidak sah.", "Invalid move options.");
            Add("Engine_ChooseGameFolder", "Pilih folder game dahulu.", "Choose a game folder first.");
            Add("Engine_ChooseTargetDrive", "Pilih drive tujuan dahulu.", "Choose a destination drive first.");
            Add("Engine_InvalidSourcePath", "Laluan folder game tidak sah: {0}", "Invalid game folder path: {0}");
            Add("Engine_SourceNotFound", "Folder game tidak dijumpai: {0}", "Game folder not found: {0}");
            Add("Engine_SourceIsLink", "Folder yang dipilih ialah pautan (junction / symbolic link). Pilih folder game yang sebenar.", "The selected folder is a link (junction / symbolic link). Choose the real game folder.");
            Add("Engine_SourceIsDrive", "Anda tidak boleh memindahkan keseluruhan drive. Pilih folder game sahaja.", "You cannot move a whole drive. Choose a game folder only.");
            Add("Engine_InvalidDestPath", "Laluan tujuan tidak sah: {0}", "Invalid destination path: {0}");
            Add("Engine_DestIsDrive", "Lokasi tujuan mestilah folder khusus (contoh: D:\\Wuthering Waves), bukan keseluruhan drive.", "The destination must be a specific folder (for example D:\\Wuthering Waves), not a whole drive.");
            Add("Engine_DestInsideSource", "Lokasi tujuan tidak boleh berada di dalam folder game.", "The destination cannot be inside the game folder.");
            Add("Engine_SourceContainsDest", "Folder game tidak boleh mengandungi lokasi tujuan.", "The game folder cannot contain the destination.");
            Add("Engine_SameDrive", "Folder ini sudah berada di drive {0}. Pilih drive lain.", "This folder is already on drive {0}. Choose another drive.");
            Add("Engine_DestExists", "Lokasi tujuan sudah wujud: {0}. Pilih nama folder lain.", "The destination already exists: {0}. Choose another folder name.");
            Add("Engine_FileExists", "Sudah ada fail dengan nama yang sama di lokasi tujuan: {0}", "A file with the same name already exists at the destination: {0}");
            Add("Engine_DriveNotReady", "Drive {0} tidak sedia.", "Drive {0} is not ready.");
            Add("Engine_DestInaccessible", "Drive tujuan tidak dapat diakses: {0}", "The destination drive cannot be accessed: {0}");
            Add("Engine_JunctionNetwork", "Junction tidak disokong untuk drive rangkaian. Matikan pilihan junction atau pilih drive setempat.", "Junctions are not supported on network drives. Turn off the junction option or choose a local drive.");
            Add("Engine_RunningApps", "Tutup aplikasi yang masih menggunakan folder ini dahulu: {0}{1}.", "Close the apps that are still using this folder first: {0}{1}.");
            Add("Engine_AndMore", " dan {0} lagi", " and {0} more");
            Add("Engine_FreeSpaceUnreadable", "Ruang kosong drive tujuan tidak dapat dibaca: {0}", "Could not read the destination drive's free space: {0}");
            Add("Engine_NotEnoughSpace", "Ruang tidak cukup di {0}. Perlu {1} (termasuk ruang simpanan {2}), ruang kosong hanya {3}.", "Not enough space on {0}. Needs {1} (including {2} reserve), only {3} free.");
            Add("Engine_RobocopyFailed", "Robocopy gagal menyalin fail (kod {0}).{1}", "Robocopy failed to copy the files (code {0}).{1}");
            Add("Engine_VerifyFailed",
                "Pengesahan gagal: salinan tidak sama dengan folder asal ({0} / {1} fail di tujuan, sepatutnya {2} / {3} fail). Folder asal tidak diubah.",
                "Verification failed: the copy does not match the original folder ({0} / {1} files at the destination, expected {2} / {3} files). The original folder was not changed.");
            Add("Engine_RenameFailed", "Tidak dapat menamakan semula folder asal (mungkin ada fail sedang digunakan): {0}", "Could not rename the original folder (a file may be in use): {0}");
            Add("Engine_JunctionFailedRestored", "Gagal membuat junction: {0} Folder asal dikembalikan dan salinan di tujuan dibuang.", "Failed to create the junction: {0} The original folder was restored and the copy at the destination was removed.");
            Add("Engine_JunctionFailedKept", "Gagal membuat junction: {0} Folder asal masih di {1} dan salinan lengkap ada di {2}.", "Failed to create the junction: {0} The original folder is still at {1} and the complete copy is at {2}.");
            Add("Engine_OldFolderNotDeleted", "Pemindahan berjaya, tetapi folder lama di {0} tidak dapat dipadam sepenuhnya: {1}", "The move succeeded, but the old folder at {0} could not be fully deleted: {1}");
            Add("Engine_SourceNotDeleted",
                "Semua fail telah disalin dan disahkan di {0}, tetapi folder asal tidak dapat dipadam sepenuhnya: {1} Salinan di tujuan dikekalkan; padam baki folder asal secara manual.",
                "All files were copied and verified at {0}, but the original folder could not be fully deleted: {1} The copy at the destination is kept; delete the remaining original folder manually.");
            Add("Engine_SuccessJunction", "Folder berjaya dipindahkan dan junction dibuat di lokasi asal.", "The folder was moved successfully and a junction was created at the original location.");
            Add("Engine_Success", "Folder berjaya dipindahkan.", "The folder was moved successfully.");
            Add("Engine_Cancelled", "Pemindahan dibatalkan. Folder asal tidak diubah.", "Move cancelled. The original folder was not changed.");
            Add("Engine_CancelledPartial", " Salinan separa di lokasi tujuan tidak dapat dipadam sepenuhnya: {0}", " The partial copy at the destination could not be fully deleted: {0}");
            Add("Engine_RobocopyStartFailed", "Robocopy tidak dapat dijalankan: {0}", "Robocopy could not be started: {0}");
            Add("Engine_Copying", "Menyalin fail... {0} / {1} fail", "Copying files... {0} / {1} files");
            Add("Engine_CopyingDone", "Menyalin fail... selesai", "Copying files... done");
            Add("Engine_LinkCheckWarning", "Pautan lama di {0} tidak dapat diperiksa: {1}", "The old link at {0} could not be checked: {1}");
            Add("Engine_LinkDeleteWarning", "Pautan lama di {0} tidak dapat dibuang: {1}", "The old link at {0} could not be removed: {1}");
            Add("Engine_LinkUpdateWarning", "Pautan lama di {0} tidak dapat dikemas kini ke lokasi baharu: {1}", "The old link at {0} could not be updated to the new location: {1}");
            Add("Engine_MklinkFailed", "mklink /J gagal (kod {0}){1}", "mklink /J failed (code {0}){1}");
            Add("Engine_RobocopyDetail", " Butiran: {0}", " Details: {0}");
            Add("Engine_CheckingMessage", "Menyemak folder dan ruang kosong...", "Checking folders and free space...");
            Add("Engine_VerifyingMessage", "Mengesahkan salinan...", "Verifying the copy...");
            Add("Engine_CreatingJunctionMessage", "Membuat junction di lokasi asal...", "Creating a junction at the original location...");
            Add("Engine_DeletingSourceMessage", "Memadam folder asal...", "Deleting the original folder...");
            Add("Engine_DoneMessage", "Selesai", "Done");
            Add("Engine_CancelledMessage", "Dibatalkan", "Cancelled");

            // ---------- Duration / scanner ----------
            Add("Duration_LessThanSecond", "kurang 1 saat", "< 1 s");
            Add("Duration_Seconds", "{0} saat", "{0} s");
            Add("Duration_HoursMinutes", "{0} j {1} min", "{0} h {1} min");
            Add("Scanner_EmptyPath", "Laluan kosong.", "Path is empty.");
            Add("Scanner_FolderNotFound", "Folder tidak dijumpai: {0}", "Folder not found: {0}");

            // ---------- Extra UI messages ----------
            Add("Result_NoEngineResult", "Tiada keputusan daripada enjin pemindahan.", "No result from the move engine.");
            Add("Result_NoFailureMessage", "Pemindahan tidak berjaya.", "The move failed.");

            // ---------- Linux edition (symlinks, Wine/Steam, mount points) ----------
            Add("Lx_Header_LauncherModeTip",
                "Hidup: butang utama guna arahan lancar (arahan tersuai, Steam, atau Wine). Mati: butang utama lancar exe game terus.",
                "On: the main button uses the launch command (custom command, Steam or Wine). Off: the main button runs the game executable directly.");
            Add("Lx_Footer_NotePrefix",
                "Lokasi game dikesan automatik merentas drive setempat, Steam, Heroic/Lutris, prefix Wine dan mount Windows. Pilihan ",
                "Game locations are detected automatically across local drives, Steam, Heroic/Lutris, Wine prefixes and Windows mounts. The ");
            Add("Lx_Footer_NoteJunction", "Kekalkan lokasi asal (symlink)", "Keep original location (symlink)");
            Add("Lx_Footer_NoteSuffix",
                " mengekalkan pautan di lokasi lama dan mengemas kini pautan lama supaya game kekal dijumpai selepas dipindahkan. Tutup game sebelum memindahkannya.",
                " option keeps a link at the old location and updates old links so the game stays found after moving. Close the game before moving it.");
            Add("Lx_Card_LinkText", "Pautan symlink: {0}", "Symlink: {0}");
            Add("Lx_Card_LinkTip", "Lokasi lama yang masih menunjuk ke folder ini:\n{0}", "Old location that still points to this folder:\n{0}");
            Add("Lx_Card_LinkBadge", "Pautan symlink", "Symlink");
            Add("Lx_Card_Command", "Arahan…", "Command…");
            Add("Lx_Card_CommandTip", "Tetapkan arahan lancar untuk {0} (contoh: Steam, Heroic, Lutris atau Wine)", "Set the launch command for {0} (for example Steam, Heroic, Lutris or Wine)");
            Add("Lx_Card_CommandSetTip", "Arahan lancar tersuai: {0}", "Custom launch command: {0}");
            Add("Lx_Drive_System", "Sistem", "System");
            Add("Lx_Drive_DetailFormat", "{0}  ·  {1}", "{0}  ·  {1}");
            Add("Lx_Drive_ModelFormat", "{0}  ·  {1}", "{0}  ·  {1}");
            Add("Lx_Move_Subtitle",
                "Pilih drive atau lokasi tujuan. Game disalin dan disahkan sepenuhnya di lokasi baharu sebelum folder asal ditukar. Jika drive tujuan sudah mempunyai game lain, anda boleh memindahkannya keluar dahulu untuk mengosongkan ruang.",
                "Choose a destination drive or location. The game is copied and fully verified at the new location before the original folder is changed. If the destination drive already has other games, you can move them out first to free up space.");
            Add("Lx_Move_ExistingLinks", "Pautan sedia ada: {0}", "Existing links: {0}");
            Add("Lx_Move_LinkNetwork", "Lokasi tujuan rangkaian tidak disokong untuk pemindahan game. Pilih drive setempat.",
                "Network destinations are not supported for moving games. Choose a local drive.");
            Add("Lx_Move_LinkLocal",
                "Sangat disyorkan. Pautan simbolik (symlink) dikekalkan di lokasi asal supaya Steam, Heroic, Lutris, prefix Wine dan shortcut sedia ada terus menjumpai game tanpa tetapan semula.",
                "Highly recommended. A symbolic link (symlink) is kept at the original location so Steam, Heroic, Lutris, Wine prefixes and existing shortcuts keep finding the game without reconfiguring.");
            Add("Lx_Move_KeepLink", "Kekalkan lokasi asal (symlink)", "Keep original location (symlink)");
            Add("Lx_Move_PlanLinkKept", "  ·  symlink dikekalkan di lokasi lama", "  ·  symlink kept at the old location");
            Add("Lx_Move_PlanNoLink", "  ·  tanpa symlink (lokasi lama dipadam)", "  ·  no symlink (old location deleted)");
            Add("Lx_Move_HintNoLinkSuffix", " Tanpa symlink, Steam/Heroic/Lutris atau prefix Wine mungkin perlu ditetapkan semula kepada lokasi baharu.",
                " Without a symlink, Steam/Heroic/Lutris or the Wine prefix may need to be pointed at the new location.");
            Add("Lx_Move_GameInsideLink", "Game ini berada di dalam pautan lain: {0}", "This game is inside another link: {0}");
            Add("Lx_Progress_PathLink", "   ·   Symlink akan dibuat", "   ·   Symlink will be created");
            Add("Lx_Progress_PathNoLink", "   ·   Tanpa symlink", "   ·   No symlink");
            Add("Lx_Result_LinkCreated", "Symlink dibuat di {0} — launcher dan shortcut lama masih berfungsi", "Symlink created at {0} — old launchers and shortcuts keep working");
            Add("Lx_Result_NoLink", "Tiada symlink — lokasi lama telah dipadam", "No symlink — the old location was deleted");
            Add("Lx_Result_StepLink", "  (symlink di {0})", "  (symlink at {0})");
            Add("Lx_Result_StepNoLink", "  (tanpa symlink)", "  (no symlink)");
            Add("Lx_Engine_CopyFailed", "Penyalinan fail gagal: {0} Folder asal tidak diubah.", "Copying files failed: {0} The original folder was not changed.");
            Add("Lx_Engine_LinkFailedRestored", "Gagal membuat pautan simbolik: {0} Folder asal dikembalikan dan salinan di tujuan dibuang.",
                "Failed to create the symbolic link: {0} The original folder was restored and the copy at the destination was removed.");
            Add("Lx_Engine_LinkFailedKept", "Gagal membuat pautan simbolik: {0} Folder asal masih di {1} dan salinan lengkap ada di {2}.",
                "Failed to create the symbolic link: {0} The original folder is still at {1} and the complete copy is at {2}.");
            Add("Lx_Engine_SuccessLink", "Folder berjaya dipindahkan dan symlink dibuat di lokasi asal.", "The folder was moved successfully and a symlink was created at the original location.");
            Add("Lx_Engine_CreatingLinkMessage", "Membuat symlink di lokasi asal...", "Creating a symlink at the original location...");
            Add("Lx_Engine_NetworkTarget", "Lokasi tujuan rangkaian tidak disokong. Pilih drive setempat.", "Network destinations are not supported. Choose a local drive.");
            Add("Lx_Engine_DestIsRoot", "Lokasi tujuan mestilah folder khusus di dalam drive, bukan keseluruhan drive.", "The destination must be a specific folder on a drive, not the whole drive.");
            Add("Lx_Engine_SourceIsLink", "Folder yang dipilih ialah pautan simbolik (symlink). Pilih folder game yang sebenar.", "The selected folder is a symbolic link. Choose the real game folder.");
            Add("Lx_Engine_LinkNotEmpty", "Pautan {0} bukan pautan simbolik yang sah; tidak diusik.", "The link {0} is not a valid symbolic link; it was left untouched.");
            Add("Lx_Command_Kicker", "ARAHAN LANCAR", "LAUNCH COMMAND");
            Add("Lx_Command_Title", "Arahan lancar untuk {0}", "Launch command for {0}");
            Add("Lx_Command_Help",
                "Arahan ini dijalankan melalui /bin/sh -c apabila anda menekan butang utama. Placeholder: %folder% (folder game), %exe% (exe game), %launcher% (exe launcher). Biarkan kosong untuk guna kesan automatik (Steam → Wine → launcher).",
                "This command is run through /bin/sh -c when you press the main button. Placeholders: %folder% (game folder), %exe% (game executable), %launcher% (launcher executable). Leave empty to use automatic detection (Steam → Wine → launcher).");
            Add("Lx_Command_Placeholder", "cth: heroic://launch/abc123   atau   steam steam://rungameid/12345", "e.g. heroic://launch/abc123   or   steam steam://rungameid/12345");
            Add("Lx_Command_AutoLabel", "Kesan automatik semasa: {0}", "Current automatic detection: {0}");
            Add("Lx_Command_AutoSteam", "Steam (appid {0})", "Steam (appid {0})");
            Add("Lx_Command_AutoLauncherWine", "Wine + launcher: {0}", "Wine + launcher: {0}");
            Add("Lx_Command_AutoWine", "Wine + exe: {0}", "Wine + exe: {0}");
            Add("Lx_Command_AutoSteamDirect", "Steam Proton (appid {0})", "Steam Proton (appid {0})");
            Add("Lx_Command_AutoNone", "Tiada kaedah automatik dijumpai — tetapkan arahan tersuai", "No automatic method found — set a custom command");
            Add("Lx_Command_Clear", "Kosongkan", "Clear");
            Add("Lx_Command_Save", "Simpan", "Save");
            Add("Lx_Msg_NoLaunchMethod",
                "Cara melancarkan {0} tidak dijumpai.\n\n{1}\n\nPasang Steam atau Wine/Proton, atau tetapkan arahan lancar melalui pautan \"Arahan…\" pada kad game.",
                "No way to launch {0} was found.\n\n{1}\n\nInstall Steam or Wine/Proton, or set a launch command through the \"Command…\" link on the game card.");
            Add("Lx_Reason_NoSteam", "Steam tidak dijumpai (arahan 'steam' tiada dalam PATH).", "Steam was not found (the 'steam' command is not in PATH).");
            Add("Lx_Reason_NoWine", "Wine/Proton tidak dijumpai (arahan 'wine' tiada dalam PATH).", "Wine/Proton not found (the 'wine' command is not in PATH).");
            Add("Lx_Reason_NoExe", "Exe game tidak dijumpai dalam folder pemasangan.", "The game executable was not found in the install folder.");
            Add("Lx_Reason_NoLauncher", "Exe launcher tidak dijumpai.", "The launcher executable was not found.");
            Add("Lx_PathDialog_Title", "Laluan folder untuk {0}", "Folder path for {0}");
            Add("Lx_PathDialog_Help", "Taip atau tampal laluan penuh folder game (mengandungi {1}).", "Type or paste the full path of the game folder (containing {1}).");
            Add("Lx_PathDialog_Use", "Guna laluan ini", "Use this path");
            Add("Lx_PathDialog_Browse", "Pilih folder…", "Browse…");
            Add("Lx_Launch_NoFolder", "Folder game tidak dijumpai: {0}", "The game folder was not found: {0}");
            Add("Lx_Launch_StillRunning", "Game ini masih berjalan.", "This game is still running.");
            Add("Lx_Library_Hint", "Klik Pindah untuk pindah game ke drive lain atau buat ruang dahulu", "Click Move to move a game to another drive or make room first");
            Add("Lx_Move_TargetSubtitle", "Game disalin dahulu dan disahkan sepadan, kemudian lokasi asal ditukar menjadi symlink.", "The game is copied and verified first, then the old location becomes a symlink.");
            Add("Lx_Card_NotFound", "Tidak dijumpai", "Not found");
            Add("Lx_Preview_Badge", "PRATONTON \u00b7 data contoh", "PREVIEW \u00b7 sample data");
            Add("Lx_Preview_Command", "Mod pratonton (Windows): arahan tidak dijalankan.\n\n{0}", "Preview mode (Windows): the command was not run.\n\n{0}");
        Add("Lx_Preview_MoveMessage", "Mod pratonton: pemindahan disimulasikan, tiada fail sebenar dipindahkan.", "Preview mode: move simulated, no real files were moved.");

            _building = null;
            return t;
        }
    }
}
