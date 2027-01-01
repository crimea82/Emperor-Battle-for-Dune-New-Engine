; Built by package-windows.sh, which passes SOURCE, OUTPUT, VERSION and SIZE_KB.
Unicode true
!include MUI2.nsh
!include FileFunc.nsh

!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\EmperorEngine"

Name "Emperor engine"
OutFile "${OUTPUT}"
; For this user only, so Windows need not ask for an administrator.
RequestExecutionLevel user
InstallDir "$LOCALAPPDATA\Programs\EmperorEngine"
; LZMA would make it a third smaller, but takes minutes with the game files.
SetCompressor zlib
BrandingText "Emperor engine ${VERSION}"

!define MUI_FINISHPAGE_RUN "$INSTDIR\EmperorEngine.exe"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

!macro RemoveProgram
  Delete "$INSTDIR\EmperorEngine.exe"
  Delete "$INSTDIR\EmperorEngine.console.exe"
  Delete "$INSTDIR\EmperorEngine.pck"
  Delete "$INSTDIR\LICENSE.txt"
  Delete "$INSTDIR\THIRD-PARTY.txt"
  RMDir /r "$INSTDIR\data_EmperorGame_windows_x86_64"
!macroend

Section
  ; A running game would keep its files locked.
  ClearErrors
  IfFileExists "$INSTDIR\EmperorEngine.exe" 0 free
  FileOpen $0 "$INSTDIR\EmperorEngine.exe" a
  IfErrors 0 closed
  MessageBox MB_OK|MB_ICONEXCLAMATION "Please close Emperor engine first, then run the installer again." /SD IDOK
  SetErrorLevel 2
  Quit
closed:
  FileClose $0
free:
  !insertmacro RemoveProgram
  SetOutPath "$INSTDIR"
  File /r "${SOURCE}/*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\Emperor engine.lnk" "$INSTDIR\EmperorEngine.exe"
  WriteRegStr HKCU "${KEY}" "DisplayName" "Emperor engine"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "${VERSION}"
  WriteRegStr HKCU "${KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${KEY}" "EstimatedSize" ${SIZE_KB}
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
SectionEnd

Section Uninstall
  !insertmacro RemoveProgram
  RMDir /r "$INSTDIR\gamedata\extracted"
  RMDir /r "$INSTDIR\gamedata\extracted.importing"
  RMDir "$INSTDIR\gamedata"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
  Delete "$SMPROGRAMS\Emperor engine.lnk"
  DeleteRegKey HKCU "${KEY}"
SectionEnd
