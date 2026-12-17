Unicode true
; Official Windows packages ship the standard Unicode launcher.
; The payload is always win-x64. Prefer native 64-bit stubs where available.
!if /FileExists "${NSISDIR}\Stubs\lzma_solid-amd64-unicode"
  Target amd64-unicode
!else
  Target x86-unicode
!endif
!include "x64.nsh"
!include "MUI2.nsh"
!define VERSION "0.2.0"
!define UNKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\SurvivalMode"
Name "Survival Mode"
OutFile "..\artifacts\SurvivalMode-Setup-x64.exe"
InstallDir "$LOCALAPPDATA\Programs\SurvivalMode"
RequestExecutionLevel user
SetCompressor /SOLID lzma
SetCompressorDictSize 32
VIProductVersion "0.2.0.0"
VIAddVersionKey /LANG=1033 "ProductName" "Survival Mode"
VIAddVersionKey /LANG=1033 "FileDescription" "Survival Mode per-user setup"
VIAddVersionKey /LANG=1033 "FileVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "ProductVersion" "${VERSION}"
VIAddVersionKey /LANG=1033 "LegalCopyright" "2026 bahamrk"
!define MUI_ICON "..\src\Desktop\Survival.ico"
!define MUI_UNICON "..\src\Desktop\Survival.ico"
!define MUI_ABORTWARNING
!define MUI_WELCOMEPAGE_TITLE "Survival Mode ${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "This preview installs for your account only. It opens in monitor mode and makes no changes to Windows power settings until you arm it.$\r$\n$\r$\nClose any running copy of Survival Mode before installing."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\SurvivalMode.exe"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Function .onInit
  ${IfNot} ${RunningX64}
    MessageBox MB_OK|MB_ICONSTOP "Survival Mode requires 64-bit Windows." /SD IDOK
    SetErrorLevel 4
    Abort
  ${EndIf}
  SetRegView 64
FunctionEnd

Function un.onInit
  SetRegView 64
FunctionEnd

!macro CheckClosed
  IfFileExists "$LOCALAPPDATA\SurvivalMode\session.lock" 0 clear
  ClearErrors
  FileOpen $0 "$LOCALAPPDATA\SurvivalMode\session.lock" a
  IfErrors blocked
  FileClose $0
  Goto clear
  blocked:
    MessageBox MB_OK|MB_ICONEXCLAMATION "Close Survival Mode in the notification area, then retry." /SD IDOK
    SetErrorLevel 2
    Abort
  clear:
!macroend

Section "Survival Mode"
  SetShellVarContext current
  !insertmacro CheckClosed
  SetOutPath "$INSTDIR"
  SetOverwrite on
  File "..\artifacts\portable\SurvivalMode.exe"
  File "..\artifacts\portable\START-AR.md"
  File "..\artifacts\portable\README.md"
  File "..\artifacts\portable\DOTNET-LICENSE.txt"
  File "..\artifacts\portable\DESKTOP-LICENSE.txt"
  File "..\artifacts\portable\RUNTIME-NOTICES.txt"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Survival Mode.lnk" "$INSTDIR\SurvivalMode.exe"
  CreateShortcut "$DESKTOP\Survival Mode.lnk" "$INSTDIR\SurvivalMode.exe"
  WriteRegStr HKCU "${UNKEY}" "DisplayName" "Survival Mode"
  WriteRegStr HKCU "${UNKEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${UNKEY}" "Publisher" "bahamrk"
  WriteRegStr HKCU "${UNKEY}" "DisplayIcon" "$INSTDIR\SurvivalMode.exe"
  WriteRegStr HKCU "${UNKEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNKEY}" "UninstallString" '$\"$INSTDIR\Uninstall.exe$\"'
  WriteRegDWORD HKCU "${UNKEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNKEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  !insertmacro CheckClosed
  IfFileExists "$LOCALAPPDATA\SurvivalMode\recovery.json" 0 clean
    MessageBox MB_OK|MB_ICONEXCLAMATION "Open Survival Mode and recover your previous power plan before uninstalling." /SD IDOK
    SetErrorLevel 3
    Abort
  clean:
  Delete "$SMPROGRAMS\Survival Mode.lnk"
  Delete "$DESKTOP\Survival Mode.lnk"
  Delete "$INSTDIR\SurvivalMode.exe"
  Delete "$INSTDIR\START-AR.md"
  Delete "$INSTDIR\README.md"
  Delete "$INSTDIR\DOTNET-LICENSE.txt"
  Delete "$INSTDIR\DESKTOP-LICENSE.txt"
  Delete "$INSTDIR\RUNTIME-NOTICES.txt"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UNKEY}"
SectionEnd
