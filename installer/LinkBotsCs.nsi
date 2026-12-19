; LinkBotsCs NSIS installer.
;
; Installs the WinForms shell and the DSH runtime it ships (runtime\node.exe + runtime\dsh-runtime).
; Layout: install root D:\LinkBots, with
;   D:\LinkBots\app  - LinkBotsCs.exe and its files (runtime\ under it)
;   D:\LinkBots\data - the DSH home (the shell's default DSH_HOME)
;
; Built by scripts\build-installer.ps1, which stages:
;   <stage>\app\...                     -> $INSTDIR\app         (LinkBotsCs.exe and its files)
;   <stage>\runtime\node.exe            -> $INSTDIR\app\runtime
;   <stage>\runtime\dsh-runtime\...     -> $INSTDIR\app\runtime\dsh-runtime

Unicode true
!include "MUI2.nsh"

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
ShowInstDetails show
ShowUnInstDetails show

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
  SetOutPath "$INSTDIR\app"
  File /r "${STAGE_DIR}\app\*.*"
  SetOutPath "$INSTDIR\app\runtime"
  File /r "${STAGE_DIR}\runtime\*.*"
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
SectionEnd

Section "Uninstall"
  SetShellVarContext all
  Delete "$DESKTOP\LinkBotsCs.lnk"
  Delete "$SMPROGRAMS\LinkBotsCs.lnk"
  ; The program only: D:\LinkBots\data is the DSH home (sessions, profile, credentials) and stays.
  RMDir /r "$INSTDIR\app"
  RMDir "$INSTDIR"
  DeleteRegKey HKLM "Software\LinkBotsCs"
  DeleteRegKey HKLM "Software\Microsoft\Windows\CurrentVersion\Uninstall\LinkBotsCs"
SectionEnd
