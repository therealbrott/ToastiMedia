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
BrandingText " "
SetFont "Segoe UI" 9
ShowInstDetails nevershow
ShowUninstDetails nevershow
VIProductVersion "${VERSION}.0"
VIAddVersionKey ProductName "ToastiMedia"
VIAddVersionKey ProductVersion "${VERSION}"
VIAddVersionKey FileVersion "${VERSION}"
VIAddVersionKey FileDescription "ToastiMedia Setup"
VIAddVersionKey CompanyName "ToastiMedia"
VIAddVersionKey LegalCopyright "Copyright 2026 therealbrott. GPL v3"

!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\ToastiMedia"
!define MUI_ICON "${ROOT}\src\Assets\toast.ico"
!define MUI_UNICON "${ROOT}\src\Assets\toast.ico"
; The app's own "Burnt toast" colours.
!define BACK 211B16
!define TEXT F4EBDD
!define MUI_BGCOLOR ${BACK}
!define MUI_TEXTCOLOR ${TEXT}
!define MUI_INSTFILESPAGE_COLORS "${TEXT} ${BACK}"
!define MUI_INSTFILESPAGE_PROGRESSBAR ""
!define MUI_WELCOMEFINISHPAGE_BITMAP "${ROOT}\installer\side.bmp"
!define MUI_HEADERIMAGE
!define MUI_HEADERIMAGE_RIGHT
!define MUI_HEADERIMAGE_BITMAP "${ROOT}\installer\header.bmp"
!define MUI_HEADERIMAGE_UNBITMAP "${ROOT}\installer\header.bmp"
!define MUI_CUSTOMFUNCTION_GUIINIT Look
!define MUI_CUSTOMFUNCTION_UNGUIINIT un.Look
!define MUI_FINISHPAGE_RUN "$INSTDIR\ToastiMedia.exe"
!define MUI_FINISHPAGE_RUN_TEXT "Open ToastiMedia"
!define MUI_FINISHPAGE_TITLE "ToastiMedia is ready"
!define MUI_FINISHPAGE_TEXT "You can find it in the Start menu. It updates itself from now on."
!define MUI_PAGE_CUSTOMFUNCTION_SHOW LookPage
!insertmacro MUI_PAGE_INSTFILES
!define MUI_PAGE_CUSTOMFUNCTION_SHOW LookFinish
!insertmacro MUI_PAGE_FINISH
!define MUI_PAGE_CUSTOMFUNCTION_SHOW un.LookPage
!insertmacro MUI_UNPAGE_CONFIRM
!define MUI_PAGE_CUSTOMFUNCTION_SHOW un.LookPage
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

; Paints the parts of the window that the page settings above don't reach.
!macro Dark HANDLE
  System::Call 'uxtheme::SetWindowTheme(p ${HANDLE}, w "DarkMode_Explorer", p 0)'
!macroend
!macro Paint ID
  GetDlgItem $0 $HWNDPARENT ${ID}
  SetCtlColors $0 ${TEXT} ${BACK}
!macroend
!macro LookFunctions UN
Function ${UN}Look
  ${If} ${AtLeastBuild} 18362
    System::Call 'uxtheme::#135(i 2)' ; dark buttons
    System::Call 'dwmapi::DwmSetWindowAttribute(p $HWNDPARENT, i 20, *i 1, i 4)' ; dark title bar
  ${EndIf}
  SetCtlColors $HWNDPARENT ${TEXT} ${BACK}
  !insertmacro Paint 1028
  !insertmacro Paint 1256
  ; The two light divider lines
  GetDlgItem $0 $HWNDPARENT 1035
  ShowWindow $0 ${SW_HIDE}
  GetDlgItem $0 $HWNDPARENT 1036
  ShowWindow $0 ${SW_HIDE}
  ${If} ${AtLeastBuild} 18362
    GetDlgItem $0 $HWNDPARENT 1
    !insertmacro Dark $0
    GetDlgItem $0 $HWNDPARENT 2
    !insertmacro Dark $0
    GetDlgItem $0 $HWNDPARENT 3
    !insertmacro Dark $0
  ${EndIf}
FunctionEnd
Function ${UN}LookPage
  FindWindow $1 "#32770" "" $HWNDPARENT
  SetCtlColors $1 ${TEXT} ${BACK}
  StrCpy $2 0
  ${Do}
    FindWindow $2 "Static" "" $1 $2
    ${If} $2 == 0
      ${ExitDo}
    ${EndIf}
    SetCtlColors $2 ${TEXT} ${BACK}
  ${Loop}
  ; The folder box on the uninstall page
  FindWindow $0 "Edit" "" $1
  ${If} $0 <> 0
    SetCtlColors $0 ${TEXT} 15110E
  ${EndIf}
  ; The progress bar only takes colours without its Windows theme.
  GetDlgItem $0 $1 1004
  ${If} $0 <> 0
    System::Call 'uxtheme::SetWindowTheme(p $0, w " ", w " ")'
    SendMessage $0 0x409 0 0x4CB4F0
    SendMessage $0 0x2001 0 0x353F4A
  ${EndIf}
FunctionEnd
!macroend
!insertmacro LookFunctions ""
!insertmacro LookFunctions "un."
Function LookFinish
  GetDlgItem $0 $HWNDPARENT 1045
  ShowWindow $0 ${SW_HIDE}
  GetDlgItem $0 $HWNDPARENT 1035
  ShowWindow $0 ${SW_HIDE}
  GetDlgItem $0 $HWNDPARENT 1036
  ShowWindow $0 ${SW_HIDE}
  ; Nothing to go back to or cancel here.
  GetDlgItem $0 $HWNDPARENT 3
  ShowWindow $0 ${SW_HIDE}
  GetDlgItem $0 $HWNDPARENT 2
  ShowWindow $0 ${SW_HIDE}
  ; A themed checkbox ignores its text colour.
  System::Call 'uxtheme::SetWindowTheme(p $mui.FinishPage.Run, w " ", w " ")'
  SetCtlColors $mui.FinishPage.Run ${TEXT} ${BACK}
FunctionEnd

; Windows won't open a running program for writing, which shows whether the app is still open.
!macro WaitClosed
  StrCpy $1 0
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
    ; Virus scanners hold a new file for a moment, and a closing app needs one too.
    ${If} $1 < 12
      IntOp $1 $1 + 1
      Sleep 250
      ${Continue}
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

; Warms the progress bar's colour, from ember to white hot.
!macro Heat COLOR
  ${IfNot} ${Silent}
    FindWindow $0 "#32770" "" $HWNDPARENT
    GetDlgItem $0 $0 1004
    SendMessage $0 0x409 0 ${COLOR}
  ${EndIf}
!macroend

Section
  !insertmacro RemoveApp
  SetOutPath "$INSTDIR"
  !insertmacro Heat 0x102AB4
  File /r /x models /x runtimes /x libmpv-2.dll "${SOURCE}\*.*"
  !insertmacro Heat 0x1D56F0
  File "${SOURCE}\libmpv-2.dll"
  !insertmacro Heat 0x3FA0F9
  File /r "${SOURCE}\models"
  !insertmacro Heat 0x7AD9FF
  File /r "${SOURCE}\runtimes"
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
