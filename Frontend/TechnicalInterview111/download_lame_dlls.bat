@echo off
echo Downloading LAME DLL files for MP3 encoding...

set OUTPUT_DIR=bin\Debug\net8.0-windows

if not exist "%OUTPUT_DIR%" mkdir "%OUTPUT_DIR%"

echo Downloading libmp3lame.64.dll...
curl -L -o "%OUTPUT_DIR%\libmp3lame.64.dll" "https://github.com/Corey-M/NAudio.Lame/releases/download/v2.1.0/libmp3lame.64.dll"

echo Downloading libmp3lame.32.dll...
curl -L -o "%OUTPUT_DIR%\libmp3lame.32.dll" "https://github.com/Corey-M/NAudio.Lame/releases/download/v2.1.0/libmp3lame.32.dll"

echo Download complete. Please rebuild the project.
pause 