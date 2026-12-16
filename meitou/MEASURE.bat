@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Measure-Baseline.ps1" %*
set "RESULT=%ERRORLEVEL%"
pause
exit /b %RESULT%
