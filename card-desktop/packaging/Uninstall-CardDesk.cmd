@echo off
rem Double-click wrapper for uninstalling CardDesk (user data is preserved).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Uninstall-CardDesk.ps1" %*
set "RC=%ERRORLEVEL%"
echo.
if not "%RC%"=="0" (
  echo Uninstall failed with exit code %RC%. See the messages above.
) else (
  echo Uninstall finished.
)
pause
exit /b %RC%
