@echo off
setlocal EnableExtensions
chcp 65001 >nul

set "ROOT=%~dp0"
set "SDK=%ROOT%..\.tools\dotnet\dotnet.exe"
if not exist "%SDK%" set "SDK=dotnet"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
set "DOTNET_NOLOGO=1"

if /I "%~1"=="fx" goto FX

echo [Easy-ClipBoard] Publishing self-contained build to dist\ ...
"%SDK%" restore "%ROOT%src\Easy-ClipBoard\Easy-ClipBoard.csproj" -r win-x64 -v:q
if errorlevel 1 goto FAIL
"%SDK%" clean "%ROOT%src\Easy-ClipBoard\Easy-ClipBoard.csproj" -c Release -r win-x64 -v:q
if errorlevel 1 goto FAIL
"%SDK%" publish "%ROOT%src\Easy-ClipBoard\Easy-ClipBoard.csproj" ^
  -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:DebugType=None ^
  -p:EnableCompressionInSingleFile=true -o "%ROOT%dist"
if errorlevel 1 goto FAIL
echo.
echo Done: %ROOT%dist\Easy-ClipBoard.exe
echo Keep the whole dist\ folder together (WPF native DLLs + app.ico live there).
goto END

:FX
echo [Easy-ClipBoard] Publishing lightweight build to dist-fx\ ...
"%SDK%" publish "%ROOT%src\Easy-ClipBoard\Easy-ClipBoard.csproj" ^
  -c Release -r win-x64 --self-contained false ^
  -p:PublishSingleFile=true -p:DebugType=None -o "%ROOT%dist-fx"
if errorlevel 1 goto FAIL
echo.
echo Done: %ROOT%dist-fx\Easy-ClipBoard.exe
echo This build needs the .NET 10 runtime; "run.bat fx" points DOTNET_ROOT at ..\..\.tools\dotnet.
goto END

:FAIL
echo.
echo Build failed. See the messages above.
pause
exit /b 1

:END
endlocal
