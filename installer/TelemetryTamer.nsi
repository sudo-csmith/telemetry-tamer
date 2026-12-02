; Telemetry Tamer installer, built with NSIS by tools\build-release.ps1, which passes:
;   /DVERSION=1.2.3  /DVERSION_NUMERIC=1.2.3.0  /DSOURCE=<folder with the files>  /DOUTFILE=<setup .exe>  /DICON=<app.ico>
;   /DLICENSE_PAGE=<text for the license page: the license, then the third-party notices>
;
; It installs for the current user only and needs no administrator rights. Only NSIS's
; zlib/libpng-licensed parts are used (zlib compression and the Modern UI), so the installer adds no
; license terms of its own.
;
; Command line: /S installs silently with the default choices; /NOSTARTUP leaves out the startup
; entry. The uninstaller takes /S, and /REMOVEDATA to remove the app's own data in a silent uninstall.

Unicode true
SetCompressor zlib
ManifestDPIAware true
RequestExecutionLevel user

!ifndef VERSION
  !error "Pass /DVERSION=..."
!endif
!ifndef VERSION_NUMERIC
  !error "Pass /DVERSION_NUMERIC=..."
!endif
!ifndef SOURCE
  !error "Pass /DSOURCE=..."
!endif
!ifndef OUTFILE
  !error "Pass /DOUTFILE=..."
!endif
!ifndef ICON
  !error "Pass /DICON=..."
!endif
!ifndef LICENSE_PAGE
  !error "Pass /DLICENSE_PAGE=..."
!endif

!include "MUI2.nsh"
!include "LogicLib.nsh"
!include "FileFunc.nsh"
!include "Sections.nsh"

!define APP_NAME "Telemetry Tamer"
!define APP_EXE "TelemetryTamer.exe"
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\TelemetryTamer"
!define RUN_KEY "Software\Microsoft\Windows\CurrentVersion\Run"
!define APPROVED_KEY "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"
!define SETTINGS_KEY "Software\TelemetryTamer"

Name "${APP_NAME}"
OutFile "${OUTFILE}"
InstallDir "$LOCALAPPDATA\Programs\TelemetryTamer"
BrandingText "${APP_NAME} ${VERSION}"
VIProductVersion "${VERSION_NUMERIC}"

Var RemoveData

; ---- Pages ------------------------------------------------------------------------------------------

!define MUI_ICON "${ICON}"
!define MUI_UNICON "${ICON}"
!define MUI_ABORTWARNING

!define MUI_WELCOMEPAGE_TEXT "This installs ${APP_NAME} ${VERSION} for your account only. It needs no administrator rights.$\r$\n$\r$\nTelemetry Tamer checks whether Windows and some common apps share as little data as possible, and tells you when a setting changes. It never connects to the network, and it changes nothing unless you ask it to."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_LICENSE "${LICENSE_PAGE}"
!define MUI_COMPONENTSPAGE_TEXT_TOP "Starting with Windows is what lets Telemetry Tamer check your settings after every restart and Windows update. It uses a startup entry for your account, not a service or a scheduled task."
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP_EXE}"
!define MUI_FINISHPAGE_RUN_TEXT "Open Telemetry Tamer now"
!insertmacro MUI_PAGE_FINISH

!define MUI_UNCONFIRMPAGE_TEXT_TOP "Telemetry Tamer will be closed and removed. Settings it fixed stay as they are; to put the original values back first, cancel and use Undo fixes in Telemetry Tamer's menu."
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES

!insertmacro MUI_LANGUAGE "English"

VIAddVersionKey /LANG=${LANG_ENGLISH} "ProductName" "${APP_NAME}"
VIAddVersionKey /LANG=${LANG_ENGLISH} "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=${LANG_ENGLISH} "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=${LANG_ENGLISH} "FileDescription" "${APP_NAME} installer"
VIAddVersionKey /LANG=${LANG_ENGLISH} "LegalCopyright" "Copyright (c) 2026 sudo-csmith. MIT license."

; ---- Install ----------------------------------------------------------------------------------------

Section "${APP_NAME} (required)" SecApp
  SectionIn RO
  SetOutPath "$INSTDIR"

  ; A running copy has to close before its file can be replaced.
  ${If} ${FileExists} "$INSTDIR\${APP_EXE}"
    ExecWait '"$INSTDIR\${APP_EXE}" --exit'
  ${EndIf}

  File "${SOURCE}\${APP_EXE}"
  File "${SOURCE}\LICENSE.txt"
  File "${SOURCE}\THIRD-PARTY-NOTICES.txt"
  File "${SOURCE}\dotnet-LICENSE.txt"
  File "${SOURCE}\dotnet-THIRD-PARTY-NOTICES.txt"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${APP_NAME}.lnk" "$INSTDIR\${APP_EXE}"

  ; Settings > Apps entry, for this user only.
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "${APP_NAME}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "Publisher" "sudo-csmith"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\${APP_EXE}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "URLInfoAbout" "https://github.com/sudo-csmith/telemetry-tamer"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "EstimatedSize" $0

  ; The startup question was asked on the components page, so the app does not ask again.
  WriteRegDWORD HKCU "${SETTINGS_KEY}" "StartupAsked" 1
SectionEnd

Section "Start when I sign in" SecStartup
  WriteRegStr HKCU "${RUN_KEY}" "TelemetryTamer" '"$INSTDIR\${APP_EXE}" --tray'
  ; Windows remembers when an entry was switched off in Settings; clear that so it really starts.
  DeleteRegValue HKCU "${APPROVED_KEY}" "TelemetryTamer"
SectionEnd

Section "-Startup off when not chosen"
  ${IfNot} ${SectionIsSelected} ${SecStartup}
    DeleteRegValue HKCU "${RUN_KEY}" "TelemetryTamer"
  ${EndIf}
SectionEnd

!insertmacro MUI_FUNCTION_DESCRIPTION_BEGIN
  !insertmacro MUI_DESCRIPTION_TEXT ${SecApp} "The program, its license and the third-party notices, a Start menu shortcut, and an entry in Settings > Apps for uninstalling."
  !insertmacro MUI_DESCRIPTION_TEXT ${SecStartup} "Adds a startup entry for your account (HKCU\Software\Microsoft\Windows\CurrentVersion\Run). Not a service or a scheduled task. Turn it off any time in the app's menu or in Settings > Apps > Startup."
!insertmacro MUI_FUNCTION_DESCRIPTION_END

Function .onInit
  ${GetParameters} $R0
  ClearErrors
  ${GetOptions} $R0 "/NOSTARTUP" $R1
  ${IfNot} ${Errors}
    !insertmacro UnselectSection ${SecStartup}
  ${EndIf}
FunctionEnd

; ---- Uninstall --------------------------------------------------------------------------------------

Function un.onInit
  StrCpy $RemoveData 0
  ${un.GetParameters} $R0
  ClearErrors
  ${un.GetOptions} $R0 "/REMOVEDATA" $R1
  ${IfNot} ${Errors}
    StrCpy $RemoveData 1
  ${EndIf}
FunctionEnd

Section "Uninstall"
  ; Close a running copy, so that its file can be removed.
  ${If} ${FileExists} "$INSTDIR\${APP_EXE}"
    ExecWait '"$INSTDIR\${APP_EXE}" --exit'
  ${EndIf}

  ; The app's own data goes only if the user says so; a silent uninstall keeps it unless /REMOVEDATA.
  ${IfNot} ${Silent}
    MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Also remove Telemetry Tamer's settings, log and undo data?$\r$\n$\r$\nSettings it fixed stay as they are either way. Without the undo data, those fixes can no longer be undone with Telemetry Tamer." IDNO keep_data
    StrCpy $RemoveData 1
    keep_data:
  ${EndIf}
  ${If} $RemoveData == 1
  ${AndIf} ${FileExists} "$INSTDIR\${APP_EXE}"
    ExecWait '"$INSTDIR\${APP_EXE}" --remove-data'
  ${EndIf}

  DeleteRegValue HKCU "${RUN_KEY}" "TelemetryTamer"
  DeleteRegValue HKCU "${APPROVED_KEY}" "TelemetryTamer"
  Delete "$SMPROGRAMS\${APP_NAME}.lnk"
  Delete "$INSTDIR\${APP_EXE}"
  Delete "$INSTDIR\LICENSE.txt"
  Delete "$INSTDIR\THIRD-PARTY-NOTICES.txt"
  Delete "$INSTDIR\dotnet-LICENSE.txt"
  Delete "$INSTDIR\dotnet-THIRD-PARTY-NOTICES.txt"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
SectionEnd
