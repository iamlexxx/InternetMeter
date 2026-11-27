@echo off
setlocal enableextensions
pushd "%~dp0"

where dotnet >nul 2>&1
if errorlevel 1 (
    echo [ERROR] .NET SDK CLI ^("dotnet"^) was not found in PATH.
    echo Please install the .NET 8.0 SDK: https://dotnet.microsoft.com/download/dotnet/8.0
    set "EXIT_CODE=1"
    goto :done
)

set "MODE=%~1"
set "OUT_DIR=publish"

if /i "%MODE%"=="standalone" (
    echo Building InternetMeter ^(Release, win-x64, self-contained single-file^)...
    dotnet publish InternetMeter.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "%OUT_DIR%"
) else if /i "%MODE%"=="" (
    echo Building InternetMeter ^(Release, win-x64, framework-dependent^)...
    dotnet publish InternetMeter.csproj -c Release -r win-x64 --self-contained false -o "%OUT_DIR%"
) else (
    echo Usage: build.bat [standalone]
    echo   ^(no arguments^)  Build framework-dependent Release executable in publish\
    echo   standalone      Build self-contained single-file executable in publish\
    set "EXIT_CODE=1"
    goto :done
)

set "EXIT_CODE=%errorlevel%"
if not "%EXIT_CODE%"=="0" (
    echo.
    echo [ERROR] Build failed with exit code %EXIT_CODE%.
    goto :done
)

echo.
echo [OK] Build succeeded: %~dp0%OUT_DIR%\InternetMeter.exe

:done
popd
exit /b %EXIT_CODE%
