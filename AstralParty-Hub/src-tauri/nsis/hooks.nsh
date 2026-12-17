!macro NSIS_HOOK_PREINSTALL
  ; Clean stale online-update recovery journal and lock file before installing or repairing over $INSTDIR.
  RMDir /r "$INSTDIR\.xingshu-updates"
  Delete "$INSTDIR\.xingshu-update.lock"
!macroend

!macro NSIS_HOOK_POSTUNINSTALL
  ; Remove online-update backups and lock file so the install directory uninstalls cleanly.
  RMDir /r "$INSTDIR\.xingshu-updates"
  Delete "$INSTDIR\.xingshu-update.lock"
  RMDir "$INSTDIR"
!macroend
