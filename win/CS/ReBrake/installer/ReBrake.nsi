; ReBrake installer (NSIS 3)
Unicode true
SetCompressor /SOLID lzma
SetCompressorDictSize 64
ManifestDPIAware true

!define APPNAME "ReBrake"
!ifndef VERSION
  !define VERSION "0.0.0"
!endif
!define PUBLISHER "ReBrake (unofficial HandBrake build)"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ReBrake"
!ifndef SRC
  !define SRC "ReBrake"
!endif
!ifndef ICON
  !define ICON "rebrake.ico"
!endif
!ifndef PRODUCTVERSION
  !define PRODUCTVERSION "0.0.0.0"
!endif
!ifndef HBVERSION
  !define HBVERSION "?"
!endif

Name "${APPNAME}"
OutFile "ReBrake-v${VERSION}-Setup.exe"
InstallDir "$PROGRAMFILES64\${APPNAME}"
InstallDirRegKey HKLM "Software\${APPNAME}" "InstallDir"
RequestExecutionLevel admin
BrandingText "${APPNAME} ${VERSION}"

VIProductVersion "${PRODUCTVERSION}"
VIAddVersionKey "ProductName" "${APPNAME}"
VIAddVersionKey "FileDescription" "${APPNAME} Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
VIAddVersionKey "ProductVersion" "${VERSION}"
VIAddVersionKey "LegalCopyright" "GNU GPL v2. Based on HandBrake ${HBVERSION} (handbrake.fr)."
VIAddVersionKey "CompanyName" "${PUBLISHER}"

!include "MUI2.nsh"
!include "x64.nsh"
!include "LogicLib.nsh"

!define MUI_ICON "${ICON}"
!define MUI_UNICON "${ICON}"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Welcome to ${APPNAME} Setup"
!define MUI_WELCOMEPAGE_TEXT "ReBrake is HandBrake ${HBVERSION} with an added lossless Remux mode.$\r$\n$\r$\nIt is an unofficial build, not made or supported by the HandBrake Team. It installs separately and won't touch an existing HandBrake installation.$\r$\n$\r$\nClick Next to continue."
!define MUI_FINISHPAGE_RUN
!define MUI_FINISHPAGE_RUN_FUNCTION StartReBrake
!define MUI_FINISHPAGE_RUN_TEXT "Start ReBrake"
!define MUI_FINISHPAGE_SHOWREADME "$INSTDIR\README.txt"
!define MUI_FINISHPAGE_SHOWREADME_TEXT "Show the ReBrake readme"
!define MUI_FINISHPAGE_SHOWREADME_NOTCHECKED

!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "${SRC}\doc\COPYING"
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH

!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_COMPONENTS
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "ReBrake needs 64-bit Windows 10 or 11."
    Abort
  ${EndIf}
  SetRegView 64
FunctionEnd

Function un.onInit
  SetRegView 64
FunctionEnd

Function StartReBrake
  ; Start through Explorer so ReBrake runs as the normal user. Started directly it would inherit the installer's
  ; administrator rights, and Windows then blocks dragging files into it.
  Exec '"$WINDIR\explorer.exe" "$INSTDIR\ReBrake.exe"'
FunctionEnd

Function CloseRunningApp
  ; ReBrake can't be updated while it is running.
  retry:
  nsExec::ExecToStack 'cmd /c tasklist /FI "IMAGENAME eq ReBrake.exe" /NH | find /I "ReBrake.exe"'
  Pop $0
  ${If} $0 == 0
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "ReBrake is running. Please close it, then click Retry." IDRETRY retry
    Abort
  ${EndIf}
FunctionEnd

Function un.CloseRunningApp
  retry:
  nsExec::ExecToStack 'cmd /c tasklist /FI "IMAGENAME eq ReBrake.exe" /NH | find /I "ReBrake.exe"'
  Pop $0
  ${If} $0 == 0
    MessageBox MB_RETRYCANCEL|MB_ICONEXCLAMATION "ReBrake is running. Please close it, then click Retry." IDRETRY retry
    Abort
  ${EndIf}
FunctionEnd

Section "ReBrake (required)" SecMain
  SectionIn RO
  Call CloseRunningApp

  ; Remove files from an older version (only ReBrake's own folder, only when it's really ours).
  ${If} ${FileExists} "$INSTDIR\ReBrake.exe"
    RMDir /r "$INSTDIR\ffmpeg"
    Delete "$INSTDIR\*.dll"
  ${EndIf}

  SetOutPath "$INSTDIR"
  File /r "${SRC}\*.*"
  File "/oname=rebrake.ico" "${ICON}"

  WriteUninstaller "$INSTDIR\Uninstall.exe"

  WriteRegStr HKLM "Software\${APPNAME}" "InstallDir" "$INSTDIR"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayName" "${APPNAME}"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKLM "${UNINSTKEY}" "Publisher" "${PUBLISHER}"
  WriteRegStr HKLM "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\ReBrake.exe"
  WriteRegStr HKLM "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKLM "${UNINSTKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKLM "${UNINSTKEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegStr HKLM "${UNINSTKEY}" "URLInfoAbout" "https://handbrake.fr"
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoModify" 1
  WriteRegDWORD HKLM "${UNINSTKEY}" "NoRepair" 1
  WriteRegDWORD HKLM "${UNINSTKEY}" "EstimatedSize" 600000

  SetShellVarContext all
  CreateDirectory "$SMPROGRAMS\${APPNAME}"
  CreateShortcut "$SMPROGRAMS\${APPNAME}\ReBrake.lnk" "$INSTDIR\ReBrake.exe" "" "$INSTDIR\ReBrake.exe" 0
  CreateShortcut "$SMPROGRAMS\${APPNAME}\Uninstall ReBrake.lnk" "$INSTDIR\Uninstall.exe"
SectionEnd

Section "Desktop shortcut" SecDesktop
  SetShellVarContext all
  CreateShortcut "$DESKTOP\ReBrake.lnk" "$INSTDIR\ReBrake.exe" "" "$INSTDIR\ReBrake.exe" 0
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecMain} "The ReBrake app, HandBrake's encoding engine and FFmpeg for remuxing."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecDesktop} "Put a ReBrake shortcut on the desktop."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Section "un.ReBrake" UnSecMain
  SectionIn RO
  Call un.CloseRunningApp
  SetShellVarContext all
  Delete "$DESKTOP\ReBrake.lnk"
  RMDir /r "$SMPROGRAMS\${APPNAME}"

  ; Only remove the folder if it's ReBrake's (guards against a custom folder like C:\Program Files).
  ${If} ${FileExists} "$INSTDIR\ReBrake.exe"
    RMDir /r "$INSTDIR"
  ${EndIf}

  DeleteRegKey HKLM "${UNINSTKEY}"
  DeleteRegKey HKLM "Software\${APPNAME}"
SectionEnd

Section /o "un.Also delete my ReBrake settings and presets" UnSecSettings
  SetShellVarContext current
  RMDir /r "$APPDATA\ReBrake"
  RMDir /r "$LOCALAPPDATA\ReBrake"
SectionEnd
