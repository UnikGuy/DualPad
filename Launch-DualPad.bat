@echo off
setlocal
set "EXE=%~dp0src\DualPad.App\bin\Debug\net10.0-windows\DualPad.exe"
if not exist "%EXE%" (
    echo Building DualPad...
    "%USERPROFILE%\.dotnet\dotnet.exe" build "%~dp0DualPad.sln" -c Debug
)
start "" "%EXE%"
