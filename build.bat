@echo off
setlocal
rem RDP Locker - local build  ->  dist\RDPLocker\RDPLocker.exe
rem The app runs on .NET Framework 4.8 (built into Windows 10/11); building needs the .NET SDK.
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET SDK not found. Install it with:  winget install Microsoft.DotNet.SDK.8
  pause
  exit /b 1
)

echo [1/2] Running core logic tests...
dotnet run --project Tests\CoreTests.csproj -c Release -f net48
if errorlevel 1 (
  echo Core tests failed - not building.
  pause
  exit /b 1
)
echo.
echo [2/2] Building RDPLocker ...
dotnet publish RDPLocker\RDPLocker.csproj -c Release -p:DebugType=none -p:AllowedReferenceRelatedFileExtensions=none -o dist\RDPLocker
if errorlevel 1 (
  echo Build failed.
  pause
  exit /b 1
)
echo.
echo Done:  dist\RDPLocker\RDPLocker.exe
pause
