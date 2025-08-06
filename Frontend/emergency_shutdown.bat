@echo off
echo Emergency Shutdown Tool for Exam Applications
echo ============================================
echo.
echo This tool will force-close all exam-related processes.
echo.
echo Press any key to continue or Ctrl+C to cancel...
pause >nul

echo.
echo Closing TechnicalInterview processes...
taskkill /f /im TechnicalInterview.exe 2>nul
taskkill /f /im TechnicalInterview111.exe 2>nul

echo.
echo Closing SafeExamBrowser processes...
taskkill /f /im SafeExamBrowser.exe 2>nul

echo.
echo Closing any remaining exam-related processes...
taskkill /f /im HRInterview.exe 2>nul

echo.
echo Checking for any remaining processes...
tasklist | findstr /i "TechnicalInterview\|SafeExamBrowser\|HRInterview"

echo.
echo Emergency shutdown completed!
echo.
pause 