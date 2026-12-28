Unicode true
!include "x64.nsh"
!include "LogicLib.nsh"
Name "Sakura Link"
RequestExecutionLevel user
Icon "Sakura.ico"
UninstallIcon "Sakura.ico"
SetCompressor /SOLID lzma
SilentInstall silent
SilentUnInstall silent
VIProductVersion "0.3.1.0"
VIAddVersionKey "ProductName" "Sakura Link"
VIAddVersionKey "FileDescription" "Sakura Link Setup"
VIAddVersionKey "FileVersion" "0.3.1"
VIAddVersionKey "LegalCopyright" "Sakura Link"
!ifdef CHECK_ONLY
 OutFile "CheckInstall.exe"
 !define REGKEY "Software\SakuraLinkSetupVerification98C4"
 !define DESK "$INSTDIR\Desktop.lnk"
 !define MENU "$INSTDIR\Menu.lnk"
!else
 OutFile "SakuraLink-Setup.exe"
 !define REGKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\SakuraLink"
 !define DESK "$DESKTOP\Sakura Link.lnk"
 !define MENU "$SMPROGRAMS\Sakura Link.lnk"
!endif
Function .onInit
 SetShellVarContext current
 ${IfNot} ${RunningX64}
 MessageBox MB_OK|MB_ICONSTOP "Для Sakura Link нужна Windows x64."
 Abort
 ${EndIf}
!ifdef CHECK_ONLY
 StrCpy $INSTDIR "$EXEDIR\SetupCheck98C4"
!else
 StrCpy $INSTDIR "$LOCALAPPDATA\Programs\Sakura Link"
!endif
FunctionEnd
Section
 SetOutPath "$INSTDIR"
 SetOverwrite on
 ClearErrors
 File /oname=SakuraLink.exe SakuraLink.exe
 IfErrors failed
 WriteUninstaller "$INSTDIR\Uninstall.exe"
 IfErrors failed
 CreateShortcut "${DESK}" "$INSTDIR\SakuraLink.exe" "" "$INSTDIR\SakuraLink.exe" 0
 CreateShortcut "${MENU}" "$INSTDIR\SakuraLink.exe" "" "$INSTDIR\SakuraLink.exe" 0
 WriteRegStr HKCU "${REGKEY}" "DisplayName" "Sakura Link"
 WriteRegStr HKCU "${REGKEY}" "DisplayVersion" "0.3.1"
 WriteRegStr HKCU "${REGKEY}" "DisplayIcon" "$INSTDIR\SakuraLink.exe,0"
 WriteRegStr HKCU "${REGKEY}" "InstallLocation" "$INSTDIR"
 WriteRegStr HKCU "${REGKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
 WriteRegDWORD HKCU "${REGKEY}" "NoModify" 1
 WriteRegDWORD HKCU "${REGKEY}" "NoRepair" 1
 IfErrors failed
!ifndef CHECK_ONLY
 Exec '"$INSTDIR\SakuraLink.exe"'
 IfErrors failed
!endif
 Goto done
 failed:
 SetErrorLevel 1
 MessageBox MB_OK|MB_ICONSTOP "Не удалось завершить установку. Закройте Sakura Link и запустите установщик повторно."
 done:
SectionEnd
Section "Uninstall"
 SetShellVarContext current
!ifndef CHECK_ONLY
 MessageBox MB_YESNO|MB_ICONQUESTION "Удалить Sakura Link и ярлыки?" IDYES proceed
 Abort
 proceed:
!endif
 ClearErrors
 Delete "$INSTDIR\SakuraLink.exe"
 IfErrors busy
 Delete "${DESK}"
 Delete "${MENU}"
 DeleteRegKey HKCU "${REGKEY}"
 Delete "$INSTDIR\Uninstall.exe"
 RMDir "$INSTDIR"
 Goto finish
 busy:
 SetErrorLevel 1
 MessageBox MB_OK "Закройте Sakura Link и повторите удаление."
 finish:
SectionEnd

