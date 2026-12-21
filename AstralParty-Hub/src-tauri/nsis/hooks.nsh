!macro NSIS_HOOK_PREINSTALL
  ; Clean stale online-update recovery journal and lock file before installing or repairing over $INSTDIR.
  RMDir /r "$INSTDIR\.xingshu-updates"
  Delete "$INSTDIR\.xingshu-update.lock"
!macroend

!macro NSIS_HOOK_POSTINSTALL
  ; Register xingshu:// custom URL protocol in HKCU so Web Workshop can open XingShu Hub directly.
  WriteRegStr HKCU "Software\Classes\xingshu" "" "URL:XingShu Launcher Protocol"
  WriteRegStr HKCU "Software\Classes\xingshu" "URL Protocol" ""
  WriteRegStr HKCU "Software\Classes\xingshu\DefaultIcon" "" '"$INSTDIR\xingshu-hub.exe",0'
  WriteRegStr HKCU "Software\Classes\xingshu\shell\open\command" "" '"$INSTDIR\xingshu-hub.exe" "%1"'
!macroend

!macro NSIS_HOOK_POSTUNINSTALL
  ; Remove online-update backups and lock file so the install directory uninstalls cleanly.
  RMDir /r "$INSTDIR\.xingshu-updates"
  Delete "$INSTDIR\.xingshu-update.lock"
  DeleteRegKey HKCU "Software\Classes\xingshu"
  RMDir "$INSTDIR"
!macroend
