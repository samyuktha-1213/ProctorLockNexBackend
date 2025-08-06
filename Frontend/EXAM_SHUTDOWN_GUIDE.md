# Exam Application Shutdown Guide

## Overview
This guide explains how to properly shut down the exam applications and handle situations where applications get stuck.

## Normal Shutdown Process

### 1. Using the Exit Button in SafeExamBrowser
- Click the "Exit" button in SafeExamBrowser
- Enter the admin password when prompted
- Choose your shutdown option:
  - **Yes**: Normal shutdown (recommended)
  - **No**: Emergency shutdown (force close all processes)
  - **Cancel**: Abort the shutdown

### 2. Keyboard Shortcuts
- **Ctrl+Shift+E**: Emergency shutdown (with confirmation dialog)
- **Ctrl+Shift+X**: Allow this combination (for development purposes)

## Emergency Shutdown Options

### Option 1: Using the Emergency Shutdown Tool
1. Navigate to the `Frontend` folder
2. Double-click `emergency_shutdown.bat`
3. Press any key to confirm
4. The tool will force-close all exam-related processes

### Option 2: Using Task Manager
1. Press `Ctrl+Shift+Esc` to open Task Manager
2. Look for these processes and end them:
   - `TechnicalInterview.exe`
   - `TechnicalInterview111.exe`
   - `SafeExamBrowser.exe`
   - `HRInterview.exe`

### Option 3: Using Command Prompt
Open Command Prompt as Administrator and run:
```cmd
taskkill /f /im TechnicalInterview.exe
taskkill /f /im TechnicalInterview111.exe
taskkill /f /im SafeExamBrowser.exe
taskkill /f /im HRInterview.exe
```

## Application Behavior Changes

### SafeExamBrowser
- **No longer closes completely**: When you try to close SafeExamBrowser, it will minimize to system tray instead
- **Continues monitoring**: The application continues to monitor for unauthorized processes in the background
- **Proper process cleanup**: When shutting down, it now properly closes TechnicalInterview processes

### TechnicalInterview111
- **Added to whitelist**: TechnicalInterview processes are now whitelisted and won't be automatically closed
- **Better error handling**: Improved handling of DLL loading errors for voice recording

## Troubleshooting

### If Applications Get Stuck
1. Try the keyboard shortcut `Ctrl+Shift+E` for emergency shutdown
2. If that doesn't work, use the `emergency_shutdown.bat` file
3. As a last resort, restart your computer

### If Voice Recording Fails
The application now has better error handling for the `libmp3lame.64.dll` issue. If you still encounter problems:
1. Check that the DLL files are present in the output directory
2. Try running the application as Administrator
3. Rebuild the project if necessary

## File Locations
- **Emergency shutdown tool**: `Frontend/emergency_shutdown.bat`
- **SafeExamBrowser**: `Frontend/SafeExamBrowser/bin/Debug/net8.0-windows/SafeExamBrowser.exe`
- **TechnicalInterview111**: `Frontend/TechnicalInterview111/bin/Debug/net8.0-windows/TechnicalInterview.exe`

## Notes
- The SafeExamBrowser will now stay running in the background to continue monitoring
- All exam applications are properly whitelisted to prevent accidental closure
- Emergency shutdown options are available for situations where normal shutdown fails 