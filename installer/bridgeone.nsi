Unicode true
!include "MUI2.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!ifndef STAGE
  !error "Aufruf ueber build.sh"
!endif
!define KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\BridgeOne"

Name "BridgeOne"
OutFile "${OUT}"
RequestExecutionLevel user          ; keine Administratorrechte
InstallDir "$LOCALAPPDATA\Programs\BridgeOne"
SetCompressor /SOLID lzma
SetCompressorDictSize 32
ManifestDPIAware true
BrandingText "BridgeOne 1.1"
!define MUI_ICON "..\src\bridgeone.ico"
!define MUI_UNICON "..\src\bridgeone.ico"
VIProductVersion "1.4.0.0"
VIAddVersionKey /LANG=1031 "ProductName" "BridgeOne"
VIAddVersionKey /LANG=1031 "FileDescription" "BridgeOne Setup"
VIAddVersionKey /LANG=1031 "FileVersion" "1.4.0.0"
VIAddVersionKey /LANG=1031 "LegalCopyright" "BridgeOne"

!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "German"

!macro StopBridgeOne
  ; beendet nur BridgeOne und das von ihm gestartete Codex
  nsExec::Exec 'taskkill /F /T /IM BridgeOne.exe'
  Pop $0
  Sleep 800
!macroend

Function .onInit
  SetShellVarContext current
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP "BridgeOne braucht Windows 11 (64 Bit)."
    Abort
  ${EndIf}
FunctionEnd

Section
  SetAutoClose true
  !insertmacro StopBridgeOne
  RMDir /r "$INSTDIR\codex"
  SetOutPath "$INSTDIR"
  ClearErrors
  File /r "${STAGE}\*.*"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\BridgeOne.lnk" "$INSTDIR\BridgeOne.exe"
  CreateShortcut "$DESKTOP\BridgeOne.lnk" "$INSTDIR\BridgeOne.exe"
  WriteRegStr HKCU "${KEY}" "DisplayName" "BridgeOne"
  WriteRegStr HKCU "${KEY}" "DisplayVersion" "1.4.0"
  WriteRegStr HKCU "${KEY}" "Publisher" "BridgeOne"
  WriteRegStr HKCU "${KEY}" "DisplayIcon" "$INSTDIR\BridgeOne.exe"
  WriteRegStr HKCU "${KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${KEY}" "NoRepair" 1
  WriteRegDWORD HKCU "${KEY}" "EstimatedSize" 640000
  IfSilent +2
  Exec '"$INSTDIR\BridgeOne.exe"'
SectionEnd

Function un.onInit
  SetShellVarContext current
FunctionEnd

Section "Uninstall"
  !insertmacro StopBridgeOne
  ; nimmt nur den Eintrag "bridgeone" aus Claude heraus
  ExecWait '"$INSTDIR\BridgeOne.exe" --disconnect' $0
  ${If} $0 <> 0
    MessageBox MB_ICONEXCLAMATION "BridgeOne konnte sich nicht aus Claude austragen. Du kannst den Eintrag in Claude unter Einstellungen > Entwickler entfernen." /SD IDOK
  ${EndIf}
  !insertmacro StopBridgeOne
  Delete "$SMPROGRAMS\BridgeOne.lnk"
  Delete "$DESKTOP\BridgeOne.lnk"
  ; $INSTDIR enthaelt nur mitgelieferte Dateien. Bilder liegen in "Bilder\BridgeOne" und bleiben.
  RMDir /r "$INSTDIR"
  ; Einstellungen und Projektzuordnung nur auf ausdruecklichen Wunsch loeschen
  MessageBox MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2 "Auch deine Einstellungen, die Zuordnung der Projekte und weitere ChatGPT-Konten samt ihren Gesprächen löschen?$\r$\n$\r$\nBei „Nein“ sind sie nach einer neuen Installation wieder da. Deine Bilder bleiben immer." /SD IDNO IDNO behalten
  RMDir /r "$PROFILE\.bridgeone"
  behalten:
  DeleteRegKey HKCU "${KEY}"
SectionEnd
