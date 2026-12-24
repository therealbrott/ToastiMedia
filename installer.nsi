; Makes ToastiMedia-Setup.exe. build.ps1 runs this with VERSION, SOURCE, OUTPUT and ROOT.
; Installs for the current user only, so it never asks for admin rights.
Unicode true
!include MUI2.nsh
!include x64.nsh
!include WinVer.nsh
!include FileFunc.nsh

Name "ToastiMedia"
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\ToastiMedia"
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
SetCompressorDictSize 64
BrandingText "ToastiMedia ${VERSION}"
VIProductVersion "${VERSION}.0"
VIAddVersionKey ProductName "ToastiMedia"
VIAddVersionKey ProductVersion "${VERSION}"
VIAddVersionKey FileVersion "${VERSION}"
VIAddVersionKey FileDescription "ToastiMedia Setup"
VIAddVersionKey CompanyName "ToastiMedia"
VIAddVersionKey LegalCopyright "GPL v3"

!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ToastiMedia"
!define MUI_ICON "${ROOT}\src\Assets\toast.ico"
!define MUI_UNICON "${ROOT}\src\Assets\toast.ico"
!define MUI_FINISHPAGE_RUN "$INSTDIR\ToastiMedia.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Open ToastiMedia"
!define MUI_FINISHPAGE_TITLE "ToastiMedia is ready"
!define MUI_FINISHPAGE_TEXT "You can find it in the Start menu. It updates itself from now on."
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

; Windows won't open a running program for writing, which shows whether the app is still open.
!macro WaitClosed
  ${Do}
    ${IfNot} ${FileExists} "$INSTDIR\ToastiMedia.exe"
      ${ExitDo}
    ${EndIf}
    ClearErrors
    FileOpen $0 "$INSTDIR\ToastiMedia.exe" a
    ${IfNot} ${Errors}
      FileClose $0
      ${ExitDo}
    ${EndIf}
    MessageBox MB_RETRYCANCEL|MB_ICONINFORMATION "ToastiMedia is still open.$\r$\n$\r$\nClose it first. If you don't see it, right-click its icon near the clock and choose Quit. Then press Retry." /SD IDCANCEL IDRETRY +3
    SetErrorLevel 2
    Quit
  ${Loop}
!macroend

; Removes only the kinds of files the app ships. Anything else in the folder is the user's and stays.
!macro RemoveApp
  Delete "$INSTDIR\*.dll"
  Delete "$INSTDIR\ToastiMedia.exe"
  Delete "$INSTDIR\createdump.exe"
  Delete "$INSTDIR\ToastiMedia.deps.json"
  Delete "$INSTDIR\ToastiMedia.runtimeconfig.json"
  Delete "$INSTDIR\LICENSE"
  Delete "$INSTDIR\NOTICE.md"
  Delete "$INSTDIR\Repair ToastiMedia.cmd"
  RMDir /r "$INSTDIR\models"
  RMDir /r "$INSTDIR\runtimes"
  RMDir /r "$INSTDIR\update"
!macroend

Function .onInit
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_OK|MB_ICONSTOP "ToastiMedia needs 64-bit Windows 10 or 11." /SD IDOK
    SetErrorLevel 3
    Quit
  ${EndIf}
  ; A folder that holds something else is never installed into.
  ${If} ${FileExists} "$INSTDIR\*.*"
  ${AndIfNot} ${FileExists} "$INSTDIR\ToastiMedia.exe"
    ${DirState} "$INSTDIR" $0
    ${If} $0 == 1
    ${AndIfNot} ${FileExists} "$INSTDIR\Uninstall ToastiMedia.exe"
      MessageBox MB_OK|MB_ICONSTOP "$INSTDIR already has other files in it. Move them somewhere else, then run Setup again." /SD IDOK
      SetErrorLevel 4
      Quit
    ${EndIf}
  ${EndIf}
  !insertmacro WaitClosed
FunctionEnd

Section
  !insertmacro RemoveApp
  SetOutPath "$INSTDIR"
  File /r "${SOURCE}\*.*"
  WriteUninstaller "$INSTDIR\Uninstall ToastiMedia.exe"
  CreateShortcut "$SMPROGRAMS\ToastiMedia.lnk" "$INSTDIR\ToastiMedia.exe"
  ; Only the first time, so a shortcut the user deleted doesn't come back.
  ReadRegStr $0 HKCU "${KEY}" "InstallLocation"
  ${If} $0 == ""
    CreateShortcut "$DESKTOP\ToastiMedia.lnk" "$INSTDIR\ToastiMedia.exe"
  ${EndIf}
  WriteRegStr HKCU "${KEY}" "DisplayName" "ToastiMedia"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\ToastiMedia.exe"
  WriteRegStr HKCU "${KEY}" "Publisher" "ToastiMedia"
  WriteRegStr HKCU "${KEY}" "URLInfoAbout" "https://github.com/therealbrott/ToastiMedia"
  WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall ToastiMedia.exe"'
  WriteRegStr HKCU "${KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall ToastiMedia.exe" /S'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  ${GetSize} "$INSTDIR" "/S=0K" $0 $1 $2
  IntFmt $0 "0x%08X" $0
  WriteRegDWORD HKCU "${KEY}" "EstimatedSize" "$0"
SectionEnd

Function un.onInit
  !insertmacro WaitClosed
FunctionEnd

Section Uninstall
  ExecWait '"$INSTDIR\ToastiMedia.exe" --forget'
  !insertmacro RemoveApp
  Delete "$INSTDIR\Uninstall ToastiMedia.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\ToastiMedia.lnk"
  Delete "$DESKTOP\ToastiMedia.lnk"
  DeleteRegKey HKCU "${KEY}"
  ${If} ${FileExists} "$APPDATA\ToastiMedia\settings.json"
    MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Also delete your ToastiMedia settings, history, saved queue and browser sign-ins?$\r$\n$\r$\nYour videos and downloads are not touched." /SD IDNO IDNO +2
    RMDir /r "$APPDATA\ToastiMedia"
  ${EndIf}
SectionEnd
