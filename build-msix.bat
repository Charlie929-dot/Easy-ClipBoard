@echo off
setlocal EnableExtensions
chcp 65001 >nul
set "ROOT=%~dp0"
set "SDK=%ROOT%..\.tools\dotnet\dotnet.exe"
if not exist "%SDK%" set "SDK=dotnet"
set "VERSION=1.8.2.0"
if not "%~1"=="" set "VERSION=%~1"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"

echo [Easy-ClipBoard] Publishing Store payload to dist-msix\ ...
"%SDK%" restore "%ROOT%src\Easy-ClipBoard\Easy-ClipBoard.csproj" -r win-x64 -v:q
if errorlevel 1 goto FAIL
"%SDK%" clean "%ROOT%src\Easy-ClipBoard\Easy-ClipBoard.csproj" -c Release -r win-x64 -v:q
if errorlevel 1 goto FAIL
"%SDK%" publish "%ROOT%src\Easy-ClipBoard\Easy-ClipBoard.csproj" ^
  -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:DebugType=None ^
  -p:EnableCompressionInSingleFile=true -o "%ROOT%dist-msix"
if errorlevel 1 goto FAIL

powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%msix\build-msix.ps1" -Version %VERSION%
if errorlevel 1 goto FAIL

echo.
echo Done. Upload release\Easy-ClipBoard_%VERSION%_x64.msix to Partner Center.
exit /b 0

:FAIL
echo.
echo Build failed. See the messages above.
pause
exit /b 1
