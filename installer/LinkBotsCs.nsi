; LinkBotsCs NSIS installer.
;
; Installs the WinForms shell and the DSH runtime it ships. Layout: install root D:\LinkBots, with
;   D:\LinkBots\app  - LinkBotsCs.exe and its files (runtime\ under it, factory + officecli beside)
;   D:\LinkBots\data - the DSH home (the shell's default DSH_HOME)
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

!define APP_NAME "LinkBotsCs"
!define APP_VERSION "0.1.0"

Name "${APP_NAME}"
OutFile "${OUT_FILE}"
InstallDir "D:\LinkBots"
InstallDirRegKey HKLM "Software\LinkBotsCs" "InstallDir"
RequestExecutionLevel admin
; No per-file detail lines: printing every extracted file is itself slow, and the payload is one
; archive now, so the progress bar is the feedback.
ShowInstDetails nevershow
ShowUnInstDetails nevershow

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
  ; The installer elevates (admin): shortcuts and registry entries belong to all users, not the
  ; admin account the elevation ran as.
  SetShellVarContext all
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
    MessageBox MB_ICONSTOP|MB_OK "解压安装文件失败（7z 退出码 $0）。请检查磁盘空间后重试。"
    Abort
  ${EndIf}
  ${IfNot} ${FileExists} "$INSTDIR\app\LinkBotsCs.exe"
    MessageBox MB_ICONSTOP|MB_OK "安装不完整：没有找到 $INSTDIR\app\LinkBotsCs.exe。请检查磁盘空间后重试。"
    Abort
  ${EndIf}

  CreateDirectory "$INSTDIR\data"
  CreateDirectory "$SMPROGRAMS"
  CreateShortCut "$SMPROGRAMS\LinkBotsCs.lnk" "$INSTDIR\app\LinkBotsCs.exe"
  CreateShortCut "$DESKTOP\LinkBotsCs.lnk" "$INSTDIR\app\LinkBotsCs.exe"

  WriteUninstaller "$INSTDIR\app\uninstall.exe"
  WriteRegStr HKLM "Software\LinkBotsCs" "InstallDir" "$INSTDIR"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "DisplayName" "LinkBotsCs"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "UninstallString" "$\"$INSTDIR\app\uninstall.exe$\""
  WriteRegDWORD HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "NoModify" 1
  WriteRegDWORD HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs" "NoRepair" 1
  SetDetailsPrint both
SectionEnd

Section "Uninstall"
  SetShellVarContext all
  SetDetailsPrint none
  Delete "$DESKTOP\LinkBotsCs.lnk"
  Delete "$SMPROGRAMS\LinkBotsCs.lnk"
  ; The program only: D:\LinkBots\data is the DSH home (sessions, profile, credentials) and stays.
  RMDir /r "$INSTDIR\app"
  RMDir "$INSTDIR"
  DeleteRegKey HKLM "Software\LinkBotsCs"
  DeleteRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs"
SectionEnd
