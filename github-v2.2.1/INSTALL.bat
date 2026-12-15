@echo off
setlocal
echo ============================================================
echo  Antigravity Computer Use Plugin - Portable Installer
echo ============================================================
echo.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0install.ps1" %*
set EXITCODE=%ERRORLEVEL%
echo.
if %EXITCODE% EQU 0 (
  echo Installation completed successfully!
) else (
  echo Installation failed with exit code %EXITCODE%.
)
pause
exit /b %EXITCODE%
