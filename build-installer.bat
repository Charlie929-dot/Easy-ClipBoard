@echo off
setlocal EnableExtensions
chcp 65001 >nul
set "ROOT=%~dp0"
set "SDK=%ROOT%..\.tools\dotnet\dotnet.exe"
if not exist "%SDK%" set "SDK=dotnet"
set "ISCC=%ROOT%..\.tools\InnoSetup7\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles%\Inno Setup 7\ISCC.exe"
if not exist "%ISCC%" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if not exist "%ISCC%" (
  echo Inno Setup compiler not found.
  echo Put it in ..\.tools\InnoSetup7 or install Inno Setup 7.
  goto FAIL
)
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"
"%SDK%" restore "%ROOT%src\Easy-ClipBoard\Easy-ClipBoard.csproj" -r win-x64 -v:q
if errorlevel 1 goto FAIL
"%SDK%" clean "%ROOT%src\Easy-ClipBoard\Easy-ClipBoard.csproj" -c Release -r win-x64 -v:q
if errorlevel 1 goto FAIL
"%SDK%" publish "%ROOT%src\Easy-ClipBoard\Easy-ClipBoard.csproj" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:DebugType=None -p:EnableCompressionInSingleFile=true -o "%ROOT%dist-installer"
if errorlevel 1 goto FAIL
set "STORE="
if /I "%~1"=="store" set "STORE=/DStoreBuild"
"%ISCC%" %STORE% "%ROOT%installer.iss"
if errorlevel 1 goto FAIL
echo Installer built in %ROOT%release\
exit /b 0

:FAIL
echo.
echo Build failed. See the messages above.
pause
exit /b 1
