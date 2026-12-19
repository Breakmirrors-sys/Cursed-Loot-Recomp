@echo off
setlocal
rem Drag your Cursed Loot .7z, or the Xbox 360 package file, onto this file.
if "%~1"=="" (
  echo Drag your Cursed Loot .7z file onto Setup.bat to build the game.
  echo You can also drop the Xbox 360 package file that is inside the .7z.
  echo.
  pause
  exit /b 1
)
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0setup.ps1" -Package "%~1"
echo.
pause
