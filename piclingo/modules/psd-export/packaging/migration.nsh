!define /redef APP_ID "PicLingo.Desktop"

!macro customHeader
  !ifndef BUILD_UNINSTALLER
    Section "-InstallPreflight"
      InitPluginsDir
      File /oname=$PLUGINSDIR\PicLingoPreflight.exe "${PROJECT_DIR}\..\release\PicLingoMaintenance.exe"
      File /oname=$PLUGINSDIR\incoming.json "${PROJECT_DIR}\..\release\nsis-incoming.json"
      nsExec::ExecToStack '"$PLUGINSDIR\PicLingoPreflight.exe" preflight "$INSTDIR" "$PLUGINSDIR\incoming.json"'
      Pop $R0
      Pop $R1
      ${If} $R0 != 0
        MessageBox MB_ICONSTOP "$R1" /SD IDOK
        SetErrorLevel 2
        Abort
      ${EndIf}
    SectionEnd
  !endif
!macroend

!macro customInit
  !insertmacro GetDParameter $R3
  ${If} $R3 != ""
    StrCpy $INSTDIR $R3
  ${Else}
  ReadRegStr $R0 HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PicLingo" "InstallLocation"
  ${If} $R0 != ""
    ${If} ${FileExists} "$R0\.piclingo-install.json"
      StrCpy $INSTDIR $R0
    ${EndIf}
  ${EndIf}
  ${EndIf}
!macroend

!macro customInstall
  nsExec::ExecToStack '"$INSTDIR\PicLingoMaintenance.exe" migrate "$INSTDIR"'
  Pop $R0
  Pop $R1
  ${If} $R0 != 0
    MessageBox MB_ICONSTOP "Failed to clean up the legacy installation; personal files were preserved. $R1" /SD IDOK
    Abort
  ${EndIf}
  DeleteRegKey HKCU "Software\Microsoft\Windows\CurrentVersion\Uninstall\PicLingo"
!macroend

!macro customRemoveFiles
  nsExec::ExecToStack '"$INSTDIR\PicLingoMaintenance.exe" uninstall "$INSTDIR"'
  Pop $R0
  Pop $R1
  ${If} $R0 != 0
    MessageBox MB_ICONSTOP "Failed to remove application files. Please close any running instances. $R1" /SD IDOK
    Abort
  ${EndIf}
  SetOutPath $TEMP
  Delete "$INSTDIR\PicLingoMaintenance.exe"
  Delete "$INSTDIR\.piclingo-managed.json"
  Delete "$INSTDIR\${UNINSTALL_FILENAME}"
  RMDir "$INSTDIR"
!macroend

