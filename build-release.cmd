@echo off
setlocal
cd /d "%~dp0"
dotnet --version
if errorlevel 1 goto fail
dotnet run --project "Tests\AircraftApproval.Tests.csproj" -c Release
if errorlevel 1 goto fail
dotnet build "Client\PegasusFDR.csproj" -c Release
if errorlevel 1 goto fail
echo.
echo Build output: Client\bin\Release\net10.0-windows\PegasusFDR.exe
pause
exit /b 0
:fail
echo Build failed. Check the errors above and install the .NET 10 SDK if needed.
pause
exit /b 1
