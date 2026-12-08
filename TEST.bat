@echo off
setlocal
cd /d "%~dp0"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Test-App.ps1" %*
set "test_exit=%errorlevel%"
if not "%test_exit%"=="0" (
    echo.
    echo Test failed. See artifacts\test-build.log for build details.
    pause
)
exit /b %test_exit%
