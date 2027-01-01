@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Expand-Payload.ps1"
if errorlevel 1 goto failed
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install.ps1"
if errorlevel 1 goto failed
echo.
echo Installation completed. Start Silksong from Steam.
pause
exit /b 0
:failed
echo.
echo Installation failed. Read the error above and keep the Backups folder.
pause
exit /b 1
