Unicode true
!include "x64.nsh"
!include "LogicLib.nsh"
Name "Jen Jen Link"
RequestExecutionLevel user
Icon "JenJen.ico"
UninstallIcon "JenJen.ico"
SetCompressor /SOLID lzma
SilentInstall silent
SilentUnInstall silent
VIProductVersion "0.11.0.0"
VIAddVersionKey "ProductName" "Jen Jen Link"
VIAddVersionKey "FileDescription" "Jen Jen Link Setup"
VIAddVersionKey "FileVersion" "0.11.0"
VIAddVersionKey "LegalCopyright" "Jen Jen Link"
!ifdef CHECK_ONLY
 OutFile "CheckInstall.exe"
 !define REGKEY "Software\SakuraLinkSetupVerification98C4"
 !define DESK "$INSTDIR\Desktop.lnk"
 !define MENU "$INSTDIR\Menu.lnk"
!else
 OutFile "JenJenLink-Setup.exe"
 !define REGKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\JenJenLink"
 !define DESK "$DESKTOP\Jen Jen Link.lnk"
 !define MENU "$SMPROGRAMS\Jen Jen Link.lnk"
!endif
Function .onInit
 SetShellVarContext current
 ${IfNot} ${RunningX64}
 MessageBox MB_OK|MB_ICONSTOP "Для Jen Jen Link нужна Windows x64."
 Abort
 ${EndIf}
!ifdef CHECK_ONLY
 StrCpy $INSTDIR "$EXEDIR\SetupCheck98C4"
!else
 StrCpy $INSTDIR "$LOCALAPPDATA\Programs\Jen Jen Link"
!endif
FunctionEnd
Section
 SetOutPath "$INSTDIR"
 SetOverwrite on
 ClearErrors
 File /oname=JenJenLink.exe JenJenLink.exe
 IfErrors failed
 WriteUninstaller "$INSTDIR\Uninstall.exe"
 IfErrors failed
 CreateShortcut "${DESK}" "$INSTDIR\JenJenLink.exe" "" "$INSTDIR\JenJenLink.exe" 0
 CreateShortcut "${MENU}" "$INSTDIR\JenJenLink.exe" "" "$INSTDIR\JenJenLink.exe" 0
 WriteRegStr HKCU "${REGKEY}" "DisplayName" "Jen Jen Link"
 WriteRegStr HKCU "${REGKEY}" "DisplayVersion" "0.11.0"
 WriteRegStr HKCU "${REGKEY}" "DisplayIcon" "$INSTDIR\JenJenLink.exe,0"
 WriteRegStr HKCU "${REGKEY}" "InstallLocation" "$INSTDIR"
 WriteRegStr HKCU "${REGKEY}" "UninstallString" '"$INSTDIR\Uninstall.exe"'
 WriteRegDWORD HKCU "${REGKEY}" "NoModify" 1
 WriteRegDWORD HKCU "${REGKEY}" "NoRepair" 1
 IfErrors failed
!ifndef CHECK_ONLY
 ReadRegStr $0 HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\SakuraLink" "InstallLocation"
 StrCmp $0 "$LOCALAPPDATA\Programs\Sakura Link" 0 keepold
 ClearErrors
 Delete "$0\SakuraLink.exe"
 IfErrors keepold
 Delete "$0\Uninstall.exe"
 RMDir "$0"
 DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\SakuraLink"
 Delete "$DESKTOP\Sakura Link.lnk"
 Delete "$SMPROGRAMS\Sakura Link.lnk"
 keepold:
 Exec '"$INSTDIR\JenJenLink.exe" --setup'
 IfErrors failed
!endif
 Goto done
 failed:
 SetErrorLevel 1
 MessageBox MB_OK|MB_ICONSTOP "Не удалось завершить установку. Закройте Jen Jen Link и запустите установщик повторно."
 done:
SectionEnd
Section "Uninstall"
 SetShellVarContext current
!ifndef CHECK_ONLY
 MessageBox MB_YESNO|MB_ICONQUESTION "Удалить Jen Jen Link и ярлыки?" IDYES proceed
 Abort
 proceed:
!endif
 ClearErrors
 Delete "$INSTDIR\JenJenLink.exe"
 IfErrors busy
 Delete "${DESK}"
 Delete "${MENU}"
 DeleteRegKey HKCU "${REGKEY}"
 Delete "$INSTDIR\Uninstall.exe"
 RMDir "$INSTDIR"
 Goto finish
 busy:
 SetErrorLevel 1
 MessageBox MB_OK "Закройте Jen Jen Link и повторите удаление."
 finish:
SectionEnd
