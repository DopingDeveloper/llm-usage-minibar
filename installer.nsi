Unicode true
RequestExecutionLevel user
SetCompressor /SOLID lzma

!include "MUI2.nsh"

!ifndef APP_VERSION
  !define APP_VERSION "0.2.1"
!endif
!ifndef APP_NAME
  !define APP_NAME "LLM Usage Minibar"
!endif
!ifndef OUTPUT_DIRECTORY
  !define OUTPUT_DIRECTORY "dist"
!endif
!ifndef OUTPUT_FILE
  !define OUTPUT_FILE "${OUTPUT_DIRECTORY}\LlmUsageMinibar-v${APP_VERSION}-windows-setup.exe"
!endif
!ifndef APP_EXE_PATH
  !define APP_EXE_PATH "dist\LlmUsageMinibar.exe"
!endif
!define UNINSTALL_KEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APP_NAME}"

Name "${APP_NAME}"
OutFile "${OUTPUT_FILE}"
InstallDir "$LOCALAPPDATA\Programs\${APP_NAME}"
VIProductVersion "${APP_VERSION}.0"
VIAddVersionKey /LANG=1033 "ProductName" "${APP_NAME}"
VIAddVersionKey /LANG=1033 "FileDescription" "${APP_NAME} Setup"
VIAddVersionKey /LANG=1033 "FileVersion" "${APP_VERSION}"
VIAddVersionKey /LANG=1033 "LegalCopyright" "LLM Usage Minibar contributors"

!define MUI_FINISHPAGE_RUN "$INSTDIR\LlmUsageMinibar.exe"
!define MUI_FINISHPAGE_RUN_NOTCHECKED
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "English"

Section "Install"
  SetShellVarContext current
  SetOutPath "$INSTDIR"
  ClearErrors
  File "${APP_EXE_PATH}"
  IfErrors 0 +3
    MessageBox MB_OK|MB_ICONSTOP "Close LLM Usage Minibar before running Setup again." /SD IDOK
    Abort
  File "README.md"
  SetOutPath "$INSTDIR\docs"
  File "docs\minibar.png"
  File "docs\usage-details.png"
  SetOutPath "$INSTDIR"
  WriteUninstaller "$INSTDIR\Uninstall.exe"
  CreateShortcut "$SMPROGRAMS\${APP_NAME}.lnk" "$INSTDIR\LlmUsageMinibar.exe"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayName" "${APP_NAME}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayVersion" "${APP_VERSION}"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "InstallLocation" "$INSTDIR"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "DisplayIcon" "$INSTDIR\LlmUsageMinibar.exe,0"
  WriteRegStr HKCU "${UNINSTALL_KEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
  WriteRegStr HKCU "${UNINSTALL_KEY}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoModify" 1
  WriteRegDWORD HKCU "${UNINSTALL_KEY}" "NoRepair" 1
SectionEnd

Section "Uninstall"
  SetShellVarContext current
  ClearErrors
  Delete "$INSTDIR\LlmUsageMinibar.exe"
  IfErrors 0 +3
    MessageBox MB_OK|MB_ICONSTOP "Close LLM Usage Minibar before uninstalling it." /SD IDOK
    Abort
  Delete "$SMPROGRAMS\${APP_NAME}.lnk"
  Delete "$INSTDIR\README.md"
  Delete "$INSTDIR\docs\minibar.png"
  Delete "$INSTDIR\docs\usage-details.png"
  Delete "$INSTDIR\Uninstall.exe"
  RMDir "$INSTDIR\docs"
  RMDir "$INSTDIR"
  DeleteRegKey HKCU "${UNINSTALL_KEY}"
SectionEnd
