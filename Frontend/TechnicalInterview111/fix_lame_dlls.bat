@echo off
echo Fixing LAME DLL files for MP3 encoding...

set OUTPUT_DIR=bin\Debug\net8.0-windows

if not exist "%OUTPUT_DIR%" mkdir "%OUTPUT_DIR%"

echo Downloading libmp3lame.64.dll from GitHub...
powershell -Command "Invoke-WebRequest -Uri 'https://raw.githubusercontent.com/Corey-M/NAudio.Lame/master/NAudio.Lame/runtimes/win-x64/native/libmp3lame.64.dll' -OutFile '%OUTPUT_DIR%\libmp3lame.64.dll'"

echo Downloading libmp3lame.32.dll from GitHub...
powershell -Command "Invoke-WebRequest -Uri 'https://raw.githubusercontent.com/Corey-M/NAudio.Lame/master/NAudio.Lame/runtimes/win-x86/native/libmp3lame.32.dll' -OutFile '%OUTPUT_DIR%\libmp3lame.32.dll'"

echo Checking file sizes...
dir "%OUTPUT_DIR%\libmp3lame*.dll"

echo Download complete. Please rebuild the project.
pause 