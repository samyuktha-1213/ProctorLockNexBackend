# Global App Check System Implementation

## Overview

This document describes the implementation of a global app check system that centralizes application monitoring and security in the SafeExamBrowser, while allowing other applications (Technical Interview, HR Interview) to start directly from their instruction pages.

## Changes Made

### 1. SafeExamBrowser Modifications

#### Updated Allowed Processes List

- Added all exam applications to the global whitelist:
  - `SafeExamBrowser`
  - `TechnicalInterview`
  - `TechnicalInterview111`
  - `HRInterview`

#### Enhanced Login Flow

- Modified login logic to check user's current round using `GetUserRoundAsync()`
- Added support for launching different applications based on user progress:
  - **Round 1**: Continue with SafeExamBrowser exam flow
  - **Round 2**: Launch TechnicalInterview111 starting from instruction page
  - **Round 3**: Launch HRInterview starting from instruction page

#### New Helper Method

- Added `LaunchApplicationAsync()` method for consistent application launching
- Supports command line arguments for proper initialization
- Includes comprehensive error handling and process management

#### Authentication Service Enhancement

- Added `GetUserRoundAsync()` method to determine user's current round
- Returns round number (1, 2, or 3) based on backend status

### 2. Technical Interview Modifications

#### Removed App Check System

- Removed `appCheckTimer` and related functionality
- Removed `AppCheckTimer_Tick()` method
- Removed app check timer start/stop calls
- Added comments indicating app check is now handled globally

#### Enhanced Startup Logic

- Modified `MainWindow_Loaded()` to handle command line arguments
- Added support for `--from-safebrowser --start-instruction` arguments
- When launched from SafeExamBrowser, skips system check and login
- Goes directly to instruction page

#### New Method

- Added `StartFromInstructionPageAsync()` method
- Handles transition from system check to instruction page
- Sets exam mode active and launches instruction page window
- Minimizes main window and hides from taskbar

### 3. HR Interview Modifications

#### Removed App Check System

- Removed `appCheckTimer` and related functionality
- Removed `AppCheckTimer_Tick()` method
- Removed app check timer start/stop calls
- Added comments indicating app check is now handled globally

#### Enhanced Startup Logic

- Modified `MainWindow_Loaded()` to handle command line arguments
- Added support for `--from-safebrowser --start-instruction` arguments
- When launched from SafeExamBrowser, skips system check and login
- Goes directly to instruction page

#### New Method

- Added `StartFromInstructionPageAsync()` method
- Handles transition from system check to instruction page
- Sets exam mode active and launches instruction page window
- Minimizes main window and hides from taskbar

## Flow Diagram

```
SafeExamBrowser
    ↓
Login Page
    ↓
Camera Capture (Face Comparison)
    ↓
App Check System (Global)
    ↓
Check User Round
    ↓
┌─────────────────┬─────────────────┬─────────────────┐
│   Round 1       │   Round 2       │   Round 3       │
│   (Continue)    │   (Technical)   │   (HR)          │
│                 │                 │                 │
│ SafeExamBrowser │ TechnicalInterview111 │ HRInterview │
│ Exam Flow       │ --start-instruction   │ --start-instruction │
│                 │                 │                 │
│ - Aptitude      │ - Instruction   │ - Instruction   │
│ - Technical     │ - Interview     │ - Interview     │
│ - Coding        │ - Voice Check   │ - HR Questions  │
└─────────────────┴─────────────────┴─────────────────┘
```

## Command Line Arguments

### Technical Interview

```bash
TechnicalInterview.exe --from-safebrowser --start-instruction
```

### HR Interview

```bash
HRInterview.exe --from-safebrowser --start-instruction
```

## Benefits

1. **Centralized Security**: All app checking is handled by SafeExamBrowser
2. **Consistent Experience**: All applications use the same login and face verification
3. **Reduced Complexity**: Individual applications don't need their own app check systems
4. **Better Flow Control**: SafeExamBrowser controls which application to launch based on user progress
5. **Maintainability**: Single point of control for app monitoring

## Technical Details

### Global App Check Features

- Monitors all running processes
- Automatically closes unauthorized applications
- Maintains whitelist of allowed processes
- Prevents Alt+Tab, Windows key, and other shortcuts
- Kills Task Manager during exam mode

### Application Launch Process

1. SafeExamBrowser determines user's current round
2. Launches appropriate application with specific arguments
3. Application detects arguments and skips normal startup
4. Goes directly to instruction page
5. Main window is minimized and hidden

### Error Handling

- Comprehensive error handling in application launching
- Fallback to default behavior if arguments are missing
- Graceful degradation if applications are not found
- User-friendly error messages

## Future Enhancements

1. **Dynamic Whitelist**: Allow backend to control allowed processes
2. **Enhanced Monitoring**: Add more sophisticated process detection
3. **Configuration**: Make app check settings configurable
4. **Logging**: Add comprehensive logging for debugging
5. **Recovery**: Add automatic recovery mechanisms for failed launches
