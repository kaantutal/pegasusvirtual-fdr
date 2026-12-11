@echo off
setlocal
cd /d "%~dp0"
where dotnet >nul 2>&1
if errorlevel 1 goto sdkmissing
set "ISCC="
for %%I in ("%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" "%ProgramFiles%\Inno Setup 6\ISCC.exe" "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" "%ProgramFiles%\Inno Setup 7\ISCC.exe" "%ProgramFiles(x86)%\Inno Setup 7\ISCC.exe" "%LOCALAPPDATA%\Programs\Inno Setup 7\ISCC.exe") do if exist "%%~I" set "ISCC=%%~I"
if not defined ISCC for /f "delims=" %%I in ('where ISCC.exe 2^>nul') do set "ISCC=%%I"
if not defined ISCC goto innomissing
if not exist "Client\PegasusFDR.csproj" goto missing
if not exist "installer.iss" goto missing
echo Running tests...
dotnet run --project "Tests\AircraftApproval.Tests.csproj" -c Release
if errorlevel 1 goto fail
echo Publishing Windows x64 application...
dotnet publish "Client\PegasusFDR.csproj" -c Release -r win-x64 --self-contained true -o publish
if errorlevel 1 goto fail
if not exist "publish\PegasusFDR.exe" goto fail
echo Compiling installer...
"%ISCC%" "installer.iss"
if errorlevel 1 goto fail
if not exist "installer-output\PegasusFDR-0.2.14-Setup.exe" goto fail
dotnet run --project "ReleaseManifest\ReleaseManifest.csproj" -c Release -- .
if errorlevel 1 goto fail
if not exist "installer-output\version.json" goto fail
echo.
echo SUCCESS: installer-output\PegasusFDR-0.2.14-Setup.exe
echo SUCCESS: installer-output\version.json
pause
exit /b 0
:sdkmissing
echo Install .NET 10 SDK x64, then reopen this script.
goto fail
:innomissing
echo Install Inno Setup 6 or 7 in its default location, or add ISCC.exe to PATH.
goto fail
:missing
echo Extract the entire source ZIP before running this script.
:fail
echo.
echo Build failed. Read the messages above.
pause
exit /b 1
