; Ten-Tec Web Control installer. Cut down from Icom Web Control's installer.nsi.
; The release workflow passes the version: makensis /DVERSION=0.1.0-pre1 installer.nsi
!ifndef VERSION
  !define VERSION "0.1.0-dev"
!endif
!define APPNAME "Ten-Tec Web Control"
!define COMPANY "MM5AGM"
!define EXE "Ten_Tec_Web_Control.exe"
!define UNINSTKEY "Software\Microsoft\Windows\CurrentVersion\Uninstall\${APPNAME}"

Name "${APPNAME} ${VERSION}"
OutFile "Ten_Tec_Web_Control_Setup.exe"
InstallDir "$PROGRAMFILES64\${COMPANY}\${APPNAME}"
RequestExecutionLevel admin
Unicode true

Page directory
Page instfiles

Section "Install"
    ; Stop a running copy first, or an upgrade fails on locked files.
    ExecWait 'taskkill /F /IM ${EXE}'
    Sleep 1500

    SetOutPath "$INSTDIR"
    File /r /x "*.pdb" "publish\*"

    CreateShortCut "$DESKTOP\${APPNAME}.lnk" "$INSTDIR\${EXE}"
    CreateShortCut "$SMPROGRAMS\${APPNAME}.lnk" "$INSTDIR\${EXE}"

    WriteUninstaller "$INSTDIR\Uninstall.exe"

    ; NSIS is 32-bit; write the uninstall entry in the 64-bit view.
    SetRegView 64
    WriteRegStr HKLM "${UNINSTKEY}" "DisplayName" "${APPNAME}"
    WriteRegStr HKLM "${UNINSTKEY}" "UninstallString" "$INSTDIR\Uninstall.exe"
    WriteRegStr HKLM "${UNINSTKEY}" "InstallLocation" "$INSTDIR"
    WriteRegStr HKLM "${UNINSTKEY}" "DisplayIcon" "$INSTDIR\${EXE}"
    WriteRegStr HKLM "${UNINSTKEY}" "Publisher" "${COMPANY}"
    WriteRegStr HKLM "${UNINSTKEY}" "DisplayVersion" "${VERSION}"
    WriteRegDWORD HKLM "${UNINSTKEY}" "EstimatedSize" 80000
SectionEnd

Section "Uninstall"
    ExecWait 'taskkill /F /IM ${EXE}'
    Sleep 1500
    Delete "$DESKTOP\${APPNAME}.lnk"
    Delete "$SMPROGRAMS\${APPNAME}.lnk"
    RMDir /r "$INSTDIR"
    ; Settings in %LOCALAPPDATA%\MM5AGM\Ten-Tec Web Control are kept.
    SetRegView 64
    DeleteRegKey HKLM "${UNINSTKEY}"
SectionEnd
