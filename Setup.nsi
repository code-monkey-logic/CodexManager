Unicode true
RequestExecutionLevel user
ManifestDPIAware true
SetCompressor /SOLID lzma
SetCompressorDictSize 32
!include "MUI2.nsh"
!include "FileFunc.nsh"
!include "x64.nsh"
!include "WinVer.nsh"
!ifndef SOURCE
!define SOURCE "..\local411\CodexManager.exe"
!endif
!ifndef OUTPUT
!define OUTPUT "..\CodexManager-4.1.1-Setup-x64.exe"
!endif
!define PRODUCT "Codex Manager"
!define APP "CodexManager.exe"
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\CodexManager"
!define MUI_ICON "Desktop\Assets\Manager.ico"
!define MUI_UNICON "Desktop\Assets\Manager.ico"
Name "${PRODUCT}"
OutFile "${OUTPUT}"
InstallDir "$LOCALAPPDATA\Programs\CodexManager"
InstallDirRegKey HKCU "${ARP}" "InstallLocation"
VIProductVersion "4.1.1.0"
VIAddVersionKey "ProductName" "${PRODUCT}"
VIAddVersionKey "FileDescription" "Codex Manager Setup (x64)"
VIAddVersionKey "FileVersion" "4.1.1"
VIAddVersionKey "ProductVersion" "4.1.1"
VIAddVersionKey "LegalCopyright" "Codex Manager contributors"
!define MUI_ABORTWARNING
!define MUI_FINISHPAGE_RUN "$INSTDIR\${APP}"
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_COMPONENTS
!insertmacro MUI_PAGE_DIRECTORY
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "SimpChinese"
!insertmacro MUI_LANGUAGE "English"

LangString DesktopLink ${LANG_SIMPCHINESE} "创建桌面快捷方式"
LangString DesktopLink ${LANG_ENGLISH} "Create a desktop shortcut"
LangString Running ${LANG_SIMPCHINESE} "请先从托盘退出 Codex Manager，再重新运行安装程序。"
LangString Running ${LANG_ENGLISH} "Exit Codex Manager from the tray before installing."
LangString Incompatible ${LANG_SIMPCHINESE} "需要 64 位 Windows 10 或更新版本。"
LangString Incompatible ${LANG_ENGLISH} "Windows 10 x64 or later is required."
Var Portable
Function .onInit
  ${GetParameters} $0
  ClearErrors
  ${GetOptions} $0 "/PORTABLE" $1
  IfErrors +2
  StrCpy $Portable "yes"
  ${IfNot} ${RunningX64}
  ${OrIfNot} ${AtLeastWin10}
    MessageBox MB_ICONSTOP|MB_OK "$(Incompatible)" /SD IDOK
    Abort
  ${EndIf}
  IfSilent skiplang
  !insertmacro MUI_LANGDLL_DISPLAY
  skiplang:
FunctionEnd

Section "Codex Manager 4.1.1 (x64)" Main
  SectionIn RO
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  IfFileExists "$INSTDIR\${APP}" 0 writeapp
  ClearErrors
  FileOpen $0 "$INSTDIR\${APP}" a
  IfErrors 0 closefile
  MessageBox MB_ICONSTOP|MB_OK "$(Running)" /SD IDOK
  Abort
  closefile:
  FileClose $0
  writeapp:
  SetOverwrite on
  File "/oname=${APP}" "${SOURCE}"
  StrCmp $Portable "yes" done
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  WriteRegStr HKCU "${ARP}" "DisplayName" "Codex Manager (x64)"
  WriteRegStr HKCU "${ARP}" "DisplayVersion" "4.1.1"
  WriteRegStr HKCU "${ARP}" "DisplayIcon" "$INSTDIR\${APP}"
  WriteRegStr HKCU "${ARP}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${ARP}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegDWORD HKCU "${ARP}" "NoModify" 1
  WriteRegDWORD HKCU "${ARP}" "NoRepair" 1
  CreateShortcut "$SMPROGRAMS\Codex Manager.lnk" "$INSTDIR\${APP}"
  done:
SectionEnd
Section "$(DesktopLink)" Shortcut
  StrCmp $Portable "yes" done
  CreateShortcut "$DESKTOP\Codex Manager.lnk" "$INSTDIR\${APP}"
  WriteRegDWORD HKCU "${ARP}" "DesktopShortcut" 1
  done:
SectionEnd
Section "Uninstall"
  SetShellVarContext current
  ClearErrors
  Delete "$INSTDIR\${APP}"
  IfErrors 0 removed
  MessageBox MB_ICONSTOP|MB_OK "$(Running)" /SD IDOK
  Abort
  removed:
  ReadRegStr $1 HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "CodexManager"
  StrCmp $1 '"$INSTDIR\CodexManager.exe" --login' cleanstartup
  StrCmp $1 '"$INSTDIR\CodexManager.exe" --login --tray' cleanstartup keepstartup
  cleanstartup:
  DeleteRegValue HKCU "Software\Microsoft\Windows\CurrentVersion\Run" "CodexManager"
  keepstartup:
  ReadRegDWORD $0 HKCU "${ARP}" "DesktopShortcut"
  StrCmp $0 1 0 +2
  Delete "$DESKTOP\Codex Manager.lnk"
  Delete "$SMPROGRAMS\Codex Manager.lnk"
  DeleteRegKey HKCU "${ARP}"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR"
SectionEnd
