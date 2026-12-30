@echo off
rem Double-click wrapper for a per-user CardDesk installation (no admin required).
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-CardDesk.ps1" %*
set "RC=%ERRORLEVEL%"
echo.
if not "%RC%"=="0" (
  echo Installation failed with exit code %RC%. See the messages above.
) else (
  echo Installation finished.
)
pause
exit /b %RC%
