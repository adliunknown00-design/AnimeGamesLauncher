; Anime Games Launcher - NSIS installer (per-user, no admin needed to install).
; The app itself still requests elevation (requireAdministrator) when started, because moving
; games and creating junctions touches protected folders.
;
; Build:  .\build.ps1 -Installer     (or run makensis on this file from the installer folder)
; Version defaults below can be overridden with /DAPP_VERSION=x.y.z /DAPP_VERSION_4=x.y.z.0

Unicode True
SetCompressor /SOLID lzma

!ifndef APP_VERSION
  !define APP_VERSION "1.1.0"
!endif
!ifndef APP_VERSION_4
  !define APP_VERSION_4 "1.1.0.0"
!endif

!define APP_NAME "Anime Games Launcher"
!define APP_ID "AnimeGamesLauncher"
!define APP_EXE "AnimeGamesLauncher.exe"
!define APP_PUBLISHER "Anime Games Launcher"
!define APP_URL "https://github.com/adliunknown00-design/AnimeGamesLauncher"
!define SOURCE_DIR "..\dist"
!define ICON_FILE "..\src\Assets\Launcher.ico"
!define UNINST_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_ID}"
!define UNINST_EXE "Uninstall.exe"

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"

Name "${APP_NAME} ${APP_VERSION}"
OutFile "..\dist\${APP_ID}-Setup-${APP_VERSION}.exe"
InstallDir "$LOCALAPPDATA\Programs\${APP_ID}"
InstallDirRegKey HKCU "Software\${APP_ID}" "InstallDir"
RequestExecutionLevel user
ShowInstDetails show
ShowUninstDetails show
BrandingText "${APP_NAME} ${APP_VERSION}"

VIProductVersion "${APP_VERSION_4}"
VIAddVersionKey "ProductName" "${APP_NAME}"
VIAddVersionKey "ProductVersion" "${APP_VERSION}"
VIAddVersionKey "FileVersion" "${APP_VERSION_4}"
VIAddVersionKey "FileDescription" "${APP_NAME} Setup"
VIAddVersionKey "CompanyName" "${APP_PUBLISHER}"
VIAddVersionKey "LegalCopyright" "Copyright (c) 2026 adliunknown00-design - MIT License"

!define MUI_ABORTWARNING
!define MUI_ICON "${ICON_FILE}"
!define MUI_UNICON "${ICON_FILE}"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_BITMAP "${NSISDIR}\Contrib\Graphics\Header\orange.bmp"
!define MUI_WELCOMEPAGE_TITLE "Pasang ${APP_NAME} ${APP_VERSION}"
!define MUI_WELCOMEPAGE_TEXT "Pasang ${APP_NAME} di PC ini.$\r$\n$\r$\n${APP_NAME} mengesan 8 game anime, membuka launcher rasmi (HoYoPlay, Kuro, Gryphline, Silver Palace, NTE) untuk kemas kini, dan memindahkan game antara drive dengan selamat (salin - sahkan - junction).$\r$\n$\r$\nPemasangan dibuat untuk pengguna ini sahaja di folder Program tempatan dan tidak memerlukan hak administrator. Aplikasi akan meminta kebenaran administrator apabila dimulakan.$\r$\n$\r$\nKlik Seterusnya untuk meneruskan."
!define MUI_DIRECTORYPAGE_TEXT_TOP "Pilih folder untuk memasang ${APP_NAME}. Klik Pasang untuk bermula."
!define MUI_FINISHPAGE_TITLE "${APP_NAME} telah dipasang"
!define MUI_FINISHPAGE_TEXT "${APP_NAME} ${APP_VERSION} telah dipasang di PC ini.$\r$\n$\r$\nPintasan telah dicipta di Menu Mula dan Desktop. Apabila dimulakan, Windows akan meminta kebenaran administrator (UAC) - ini diperlukan untuk mencipta junction dan memindahkan game di folder sistem.$\r$\n$\r$\nTetapan anda di %APPDATA%\AnimeGamesLauncher\settings.ini dikekalkan."
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Lancarkan ${APP_NAME}"
!define MUI_FINISHPAGE_LINK "Laman projek di GitHub"
!define MUI_FINISHPAGE_LINK_LOCATION "${APP_URL}"
!define MUI_UNCONFIRMPAGE_TEXT_TOP "Nyahpasang ${APP_NAME}"
!define MUI_UNCONFIRMPAGE_TEXT_LOCATION "Pilih folder pemasangan yang hendak dibuang, kemudian klik Nyahpasang."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

; Malay UI (falls back to English on non-Malay Windows if the language file is unavailable).
!insertmacro MUI_LANGUAGE "Malay"
!insertmacro MUI_LANGUAGE "English"

!include "StrFunc.nsh"

Function .onInit
  ; One installer at a time.
  System::Call 'kernel32::CreateMutex(p 0, b 0, t "${APP_ID}Setup") p .r1 ?e'
  Pop $0
  ${If} $0 != 0
    MessageBox MB_OK|MB_ICONEXCLAMATION "${APP_NAME} sedang dipasang atau dinyahpasang. Tutup program pemasangan yang lain dahulu."
    Abort
  ${EndIf}
FunctionEnd

; Sets $R9 to "1" when AnimeGamesLauncher.exe is running, otherwise "0".
Function IsAppRunning
  StrCpy $R9 "0"
  nsExec::ExecToStack '"$SYSDIR\tasklist.exe" /FI "IMAGENAME eq ${APP_EXE}" /FO CSV /NH'
  Pop $0
  Pop $1
  ${If} $0 == "0"
    ${If} $1 != ""
      StrCpy $R2 $1 1
      ${If} $R2 == '"'
        StrCpy $R9 "1"
      ${EndIf}
    ${EndIf}
  ${EndIf}
FunctionEnd

Section "Pasang" SecInstall
  !ifndef SKIP_RUNNING_CHECK
  Call IsAppRunning
  ${If} $R9 == "1"
    MessageBox MB_OK|MB_ICONEXCLAMATION "${APP_NAME} sedang berjalan. Tutup aplikasi dahulu, kemudian klik Pasang sekali lagi." /SD IDOK
    Abort
  ${EndIf}
  !endif

  SetOutPath "$INSTDIR"
  File "${SOURCE_DIR}\${APP_EXE}"
  File "${SOURCE_DIR}\${APP_EXE}.config"
  File "${ICON_FILE}"
  WriteUninstaller "$INSTDIR\${UNINST_EXE}"

  ; Start menu folder + shortcuts
  CreateDirectory "$SMPROGRAMS\${APP_NAME}"
  CreateShortcut "$SMPROGRAMS\${APP_NAME}\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0
  CreateShortcut "$SMPROGRAMS\${APP_NAME}\Nyahpasang ${APP_NAME}.lnk" "$INSTDIR\${UNINST_EXE}" "" "$INSTDIR\${UNINST_EXE}" 0
  ; Desktop shortcut
  CreateShortcut "$DESKTOP\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE}" "" "$INSTDIR\${APP_EXE}" 0

  ; Uninstall / Add or Remove Programs entry (per-user)
  WriteRegStr HKCU "Software\${APP_ID}" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "Software\${APP_ID}" "Version" "${APP_VERSION}"
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayName" "${APP_NAME}"
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "${UNINST_KEY}" "Publisher" "${APP_PUBLISHER}"
  WriteRegStr HKCU "${UNINST_KEY}" "URLInfoAbout" "${APP_URL}"
  WriteRegStr HKCU "${UNINST_KEY}" "DisplayIcon" "$INSTDIR\${APP_EXE},0"
  WriteRegStr HKCU "${UNINST_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINST_KEY}" "UninstallString" '"$INSTDIR\${UNINST_EXE}"'
  WriteRegStr HKCU "${UNINST_KEY}" "QuietUninstallString" '"$INSTDIR\${UNINST_EXE}" /S'
  WriteRegDWORD HKCU "${UNINST_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINST_KEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${UNINST_KEY}" "EstimatedSize" 512
SectionEnd

Section "Uninstall"
  !ifndef SKIP_RUNNING_CHECK
  Call un.IsAppRunning
  ${If} $R9 == "1"
    MessageBox MB_OK|MB_ICONEXCLAMATION "${APP_NAME} sedang berjalan. Tutup aplikasi dahulu, kemudian jalankan nyahpasang sekali lagi." /SD IDOK
    Abort
  ${EndIf}
  !endif

  Delete "$INSTDIR\${APP_EXE}"
  Delete "$INSTDIR\${APP_EXE}.config"
  Delete "$INSTDIR\Launcher.ico"
  Delete "$INSTDIR\${UNINST_EXE}"
  RMDir "$INSTDIR"

  Delete "$SMPROGRAMS\${APP_NAME}\${APP_NAME}.lnk"
  Delete "$SMPROGRAMS\${APP_NAME}\Nyahpasang ${APP_NAME}.lnk"
  RMDir "$SMPROGRAMS\${APP_NAME}"
  Delete "$DESKTOP\${APP_NAME}.lnk"

  DeleteRegKey HKCU "${UNINST_KEY}"
  DeleteRegKey HKCU "Software\${APP_ID}"

  ; User settings (%APPDATA%\AnimeGamesLauncher\settings.ini) are kept on purpose so moved games
  ; stay remembered after a reinstall. Delete that folder manually to reset everything.
SectionEnd

Function un.IsAppRunning
  StrCpy $R9 "0"
  nsExec::ExecToStack '"$SYSDIR\tasklist.exe" /FI "IMAGENAME eq ${APP_EXE}" /FO CSV /NH'
  Pop $0
  Pop $1
  ${If} $0 == "0"
    ${If} $1 != ""
      StrCpy $R2 $1 1
      ${If} $R2 == '"'
        StrCpy $R9 "1"
      ${EndIf}
    ${EndIf}
  ${EndIf}
FunctionEnd

Function un.onInit
  System::Call 'kernel32::CreateMutex(p 0, b 0, t "${APP_ID}Setup") p .r1 ?e'
  Pop $0
  ${If} $0 != 0
    MessageBox MB_OK|MB_ICONEXCLAMATION "${APP_NAME} sedang dipasang atau dinyahpasang. Tutup program pemasangan yang lain dahulu."
    Abort
  ${EndIf}
FunctionEnd
