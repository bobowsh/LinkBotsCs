; LinkBotsCs NSIS installer.
;
; Installs the WinForms shell and the DSH runtime it ships. Layout: install root D:\LinkBots-cs, with
;   D:\LinkBots-cs\app  - LinkBots.exe and its files (runtime\ under it, factory + officecli beside)
;   D:\LinkBots-cs\data - the DSH home (the shell's default DSH_HOME)
;
; The payload travels as ONE 7z archive (built by scripts\build-installer.ps1) and is unpacked with
; the bundled 7za.exe: NSIS extracting tens of thousands of small files one by one is very slow,
; while one 7z archive is a single copy plus a fast multi-threaded unpack.
;
; Staged by the build script:
;   <stage>\payload.7z   -> $PLUGINSDIR\payload.7z   (the whole install tree: app\...)
;   <stage>\7za.exe      -> $PLUGINSDIR\7za.exe

Unicode true
!include "MUI2.nsh"
!include "LogicLib.nsh"

!ifndef STAGE_DIR
  !define STAGE_DIR "..\dist\stage"
!endif
!ifndef OUT_FILE
  !define OUT_FILE "..\dist\LinkBotsCs-Setup.exe"
!endif
; The app icon (assets\LinkBotsCs.ico): the installer/uninstaller window icon, and (below) the
; start-menu / desktop shortcuts' icon. build-installer.ps1 passes /DICON_FILE=<abs path>.
!ifndef ICON_FILE
  !define ICON_FILE "${__FILEDIR__}\..\assets\LinkBotsCs.ico"
!endif

!define APP_NAME "LinkBotsCs"
!define APP_VERSION "0.1.0"

Name "${APP_NAME}"
OutFile "${OUT_FILE}"
InstallDir "D:\LinkBots-cs"
InstallDirRegKey HKCU "Software\LinkBotsCs" "InstallDir"
; Per-user, no elevation: a silent /S install must run unattended with no UAC prompt.
RequestExecutionLevel user
; No per-file detail lines: printing every extracted file is itself slow, and the payload is one
; archive now, so the progress bar is the feedback.
ShowInstDetails nevershow
ShowUnInstDetails nevershow

!define MUI_ICON "${ICON_FILE}"
!define MUI_UNICON "${ICON_FILE}"

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"
!insertmacro MUI_LANGUAGE "SimpChinese"

Section "LinkBotsCs" SecInstall
  SectionIn RO
  SetDetailsPrint none

  InitPluginsDir
  SetOutPath "$PLUGINSDIR"
  File "/oname=$PLUGINSDIR\payload.7z" "${STAGE_DIR}\payload.7z"
  File "/oname=$PLUGINSDIR\7za.exe" "${STAGE_DIR}\7za.exe"

  CreateDirectory "$INSTDIR"
  DetailPrint "正在解压…"
  nsExec::ExecToLog '"$PLUGINSDIR\7za.exe" x "$PLUGINSDIR\payload.7z" -o"$INSTDIR" -y -bso0 -bsp0'
  Pop $0
  ${If} $0 != 0
    ${If} ${Silent}
      SetErrorLevel 1
    ${Else}
      MessageBox MB_ICONSTOP|MB_OK "解压安装文件失败（7z 退出码 $0）。请检查磁盘空间后重试。"
    ${EndIf}
    Abort
  ${EndIf}
  ${IfNot} ${FileExists} "$INSTDIR\app\LinkBots.exe"
    ${If} ${Silent}
      SetErrorLevel 2
    ${Else}
      MessageBox MB_ICONSTOP|MB_OK "安装不完整：没有找到 $INSTDIR\app\LinkBots.exe。请检查磁盘空间后重试。"
    ${EndIf}
    Abort
  ${EndIf}

  CreateDirectory "$INSTDIR\data"
  CreateDirectory "$SMPROGRAMS"
  CreateShortCut "$SMPROGRAMS\LinkBotsCs.lnk" "$INSTDIR\app\LinkBots.exe" "" "$INSTDIR\app\LinkBotsCs.ico" 0
  CreateShortCut "$DESKTOP\LinkBotsCs.lnk" "$INSTDIR\app\LinkBots.exe" "" "$INSTDIR\app\LinkBotsCs.ico" 0

  WriteUninstaller "$INSTDIR\app\uninstall.exe"
  WriteRegStr HKCU "Software\LinkBotsCs" "InstallDir" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "DisplayName" "LinkBotsCs"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "DisplayIcon" "$INSTDIR\app\LinkBots.exe,0"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "UninstallString" "$\"$INSTDIR\app\uninstall.exe$\" /S"
  WriteRegStr HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "QuietUninstallString" "$\"$INSTDIR\app\uninstall.exe$\" /S"
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "NoModify" 1
  WriteRegDWORD HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "NoRepair" 1
  SetDetailsPrint both
SectionEnd

Section "Uninstall"
  SetDetailsPrint none
  ; $INSTDIR in the uninstaller is not reliable: read the value we wrote, else use $EXEDIR\.. .
  ReadRegStr $INSTDIR HKCU "Software\LinkBotsCs" "InstallDir"
  ${If} $INSTDIR == ""
    StrCpy $INSTDIR "$EXEDIR\.."
  ${EndIf}
  ; Stop a running shell and its DSH Host (node.exe) / WebView2 children so their files unlock.
  ; The shell is matched by its exact exe path, not image name: the Electron LinkBots shell uses the
  ; same LinkBots.exe name but installs elsewhere, so a bare "/IM LinkBots.exe" would kill it too.
  ; The WebView2 children keep their user data in %APPDATA%\LinkBotsCs\WebView2 (not under $INSTDIR),
  ; so they are matched on that folder as well - otherwise the RMDir below cannot clear it.
  ; Single quotes inside the outer '...' must be written $\' - NSIS ends the string at a bare '' and
  ; would silently truncate the command (the '$$_' below is a literal '$_' for PowerShell).
  nsExec::ExecToLog '"$SYSDIR\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -Command $\"Get-CimInstance Win32_Process | Where-Object { ($$_.ExecutablePath -ieq $\'$INSTDIR\app\LinkBots.exe$\') -or ((($$_.Name -eq $\'node.exe$\') -or ($$_.Name -eq $\'msedgewebview2.exe$\')) -and ((($$_.CommandLine -like $\'*$INSTDIR*$\')) -or ($$_.CommandLine -like $\'*$APPDATA\LinkBotsCs*$\'))) } | ForEach-Object { Stop-Process -Id $$_.ProcessId -Force -ErrorAction SilentlyContinue }$\"'
  Sleep 800
  Delete "$DESKTOP\LinkBotsCs.lnk"
  Delete "$SMPROGRAMS\LinkBotsCs.lnk"
  ; The whole install root (app + data), then the per-user state the shell wrote. A killed
  ; process can hold its files for a moment: retry a few times.
  RMDir /r "$INSTDIR"
  RMDir /r "$APPDATA\LinkBotsCs"
  Sleep 1500
  RMDir /r "$INSTDIR"
  RMDir /r "$APPDATA\LinkBotsCs"
  Sleep 1500
  RMDir /r "$INSTDIR"
  RMDir /r "$APPDATA\LinkBotsCs"
  DeleteRegKey HKCU "Software\LinkBotsCs"
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs"
  ; legacy machines that installed an earlier admin build
  DeleteRegKey HKLM "Software\LinkBotsCs"
  DeleteRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs"
SectionEnd
