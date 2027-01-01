Unicode true
RequestExecutionLevel user
!include "x64.nsh"
!include "WinVer.nsh"
!include "MUI2.nsh"
!define ARP "Software\Microsoft\Windows\CurrentVersion\Uninstall\quazacotl.TinyDictation"
Name "TinyDictation"
OutFile "${OUTPUT}\TinyDictation-${VERSION}-win-x64.exe"
InstallDir "$LOCALAPPDATA\Programs\TinyDictation"
SetCompressor zlib
VIProductVersion "${VERSION}.0"
VIAddVersionKey "ProductName" "TinyDictation"
VIAddVersionKey "CompanyName" "quazacotl"
VIAddVersionKey "LegalCopyright" "Copyright (c) 2027 quazacotl"
VIAddVersionKey "FileDescription" "TinyDictation Setup"
VIAddVersionKey "FileVersion" "${VERSION}"
!define MUI_WELCOMEPAGE_TEXT "TinyDictation установится для текущего пользователя и будет запускаться при входе в Windows.$\r$\n$\r$\nДля запуска диктовки нажмите Ctrl + Alt + Пробел."
!insertmacro MUI_PAGE_WELCOME
!insertmacro MUI_PAGE_INSTFILES
!define MUI_FINISHPAGE_RUN "$INSTDIR\TinyDictation.exe"
!insertmacro MUI_PAGE_FINISH
!insertmacro MUI_UNPAGE_CONFIRM
!insertmacro MUI_UNPAGE_INSTFILES
!insertmacro MUI_LANGUAGE "Russian"

!macro CheckRunning
    System::Call 'kernel32::OpenMutexW(i 0x100000, i 0, w "Local\TinyASR-RU-IT-Dictation") p.r0'
    ${If} $0 != 0
        System::Call 'kernel32::CloseHandle(p r0)'
        MessageBox MB_OK|MB_ICONEXCLAMATION "Завершите диктовку и выберите «Выход» в меню TinyDictation в трее." /SD IDOK
        SetErrorLevel 1618
        Abort
    ${EndIf}
!macroend

Section
    ${IfNot} ${RunningX64}
    ${OrIfNot} ${AtLeastWin10}
        MessageBox MB_OK "Нужна Windows 10 или новее, x64." /SD IDOK
        SetErrorLevel 1633
        Abort
    ${EndIf}
    !insertmacro CheckRunning
    StrCpy $INSTDIR "$LOCALAPPDATA\Programs\TinyDictation"
    SetShellVarContext current
    SetOutPath "$INSTDIR"
    File /r "${OUTPUT}\payload\*"
    WriteUninstaller "$INSTDIR\Uninstall.exe"
    CreateShortcut "$SMPROGRAMS\TinyDictation.lnk" "$INSTDIR\TinyDictation.exe"
    CreateShortcut "$SMSTARTUP\TinyDictation.lnk" "$INSTDIR\TinyDictation.exe"
    WriteRegStr HKCU "${ARP}" "DisplayName" "TinyDictation"
    WriteRegStr HKCU "${ARP}" "Publisher" "quazacotl"
    WriteRegStr HKCU "${ARP}" "DisplayVersion" "${VERSION}"
    WriteRegStr HKCU "${ARP}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKCU "${ARP}" "DisplayIcon" "$INSTDIR\TinyDictation.exe"
    WriteRegStr HKCU "${ARP}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
    WriteRegStr HKCU "${ARP}" "QuietUninstallString" '"$INSTDIR\Uninstall.exe" /S'
    WriteRegDWORD HKCU "${ARP}" "EstimatedSize" ${SIZE}
    WriteRegDWORD HKCU "${ARP}" "NoModify" 1
    WriteRegDWORD HKCU "${ARP}" "NoRepair" 1
SectionEnd

Section "Uninstall"
    !insertmacro CheckRunning
    SetShellVarContext current
    StrCpy $INSTDIR "$LOCALAPPDATA\Programs\TinyDictation"
    Delete "$SMPROGRAMS\TinyDictation.lnk"
    Delete "$SMSTARTUP\TinyDictation.lnk"
    !include "${OUTPUT}\remove.nsh"
    Delete "$INSTDIR\Uninstall.exe"
    RMDir "$INSTDIR"
    DeleteRegKey HKCU "${ARP}"
SectionEnd
