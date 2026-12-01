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

if /i not "%MODE%"=="" if /i not "%MODE%"=="standalone" (
    echo Usage: build.bat [standalone]
    echo   ^(no arguments^)  Build framework-dependent Release executable in publish\
    echo   standalone      Build self-contained single-file executable in publish\
    set "EXIT_CODE=1"
    goto :done
)

set "TARGET_EXE=%~dp0%OUT_DIR%\InternetMeter.exe"
set "TARGET_DLL=%~dp0%OUT_DIR%\InternetMeter.dll"
set "PS_CMD=$ErrorActionPreference = 'Stop';"
set "PS_CMD=%PS_CMD% $target = [System.IO.Path]::GetFullPath($env:TARGET_EXE);"
set "PS_CMD=%PS_CMD% $dll = [System.IO.Path]::GetFullPath($env:TARGET_DLL);"
set "PS_CMD=%PS_CMD% $needsAdmin = $false;"
set "PS_CMD=%PS_CMD% Get-Process -Name 'InternetMeter' -ErrorAction SilentlyContinue | ForEach-Object {"
set "PS_CMD=%PS_CMD%   $p = $null; try { $p = $_.Path } catch {};"
set "PS_CMD=%PS_CMD%   if ($p) {"
set "PS_CMD=%PS_CMD%     if ([string]::Equals([System.IO.Path]::GetFullPath($p), $target, [System.StringComparison]::OrdinalIgnoreCase)) {"
set "PS_CMD=%PS_CMD%       Write-Host ('Stopping running process (PID ' + $_.Id + '): ' + $p);"
set "PS_CMD=%PS_CMD%       try { Stop-Process -Id $_.Id -Force -ErrorAction Stop; try { $_.WaitForExit(5000) | Out-Null } catch {} } catch { $needsAdmin = $true }"
set "PS_CMD=%PS_CMD%     }"
set "PS_CMD=%PS_CMD%   } else { $needsAdmin = $true }"
set "PS_CMD=%PS_CMD% };"
set "PS_CMD=%PS_CMD% if ($needsAdmin) {"
set "PS_CMD=%PS_CMD%   Write-Host ('Requesting administrator privileges to close running ' + $target + '...');"
set "PS_CMD=%PS_CMD%   $q = [string][char]39;"
set "PS_CMD=%PS_CMD%   $escapedTarget = $target.Replace($q, ($q + $q));"
set "PS_CMD=%PS_CMD%   $elev = '$t=' + $q + $escapedTarget + $q + '; Get-Process -Name ' + $q + 'InternetMeter' + $q + ' -ErrorAction SilentlyContinue | Where-Object { $_.Path -and [string]::Equals([System.IO.Path]::GetFullPath($_.Path), $t, [System.StringComparison]::OrdinalIgnoreCase) } | ForEach-Object { Stop-Process -Id $_.Id -Force; try { $_.WaitForExit(5000) | Out-Null } catch {} }';"
set "PS_CMD=%PS_CMD%   try { Start-Process -FilePath 'powershell.exe' -Verb RunAs -WindowStyle Hidden -Wait -ArgumentList @('-NoProfile', '-Command', $elev) } catch { Write-Host '[ERROR] Failed to close elevated publish\InternetMeter.exe.'; exit 1 }"
set "PS_CMD=%PS_CMD% };"
set "PS_CMD=%PS_CMD% foreach ($f in @($target, $dll)) {"
set "PS_CMD=%PS_CMD%   if (Test-Path -LiteralPath $f) {"
set "PS_CMD=%PS_CMD%     $ok = $false;"
set "PS_CMD=%PS_CMD%     for ($i = 0; $i -lt 30; $i++) {"
set "PS_CMD=%PS_CMD%       try { $s = [System.IO.File]::Open($f, [System.IO.FileMode]::Open, [System.IO.FileAccess]::ReadWrite, [System.IO.FileShare]::None); $s.Dispose(); $ok = $true; break } catch { Start-Sleep -Milliseconds 100 }"
set "PS_CMD=%PS_CMD%     };"
set "PS_CMD=%PS_CMD%     if (-not $ok) { Write-Host ('[ERROR] File is still locked: ' + $f); exit 1 }"
set "PS_CMD=%PS_CMD%   }"
set "PS_CMD=%PS_CMD% }"

powershell -NoProfile -Command "%PS_CMD%"
if errorlevel 1 (
    set "EXIT_CODE=1"
    goto :done
)

if /i "%MODE%"=="standalone" (
    echo Building InternetMeter ^(Release, win-x64, self-contained single-file^)...
    dotnet publish InternetMeter.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o "%OUT_DIR%"
) else (
    echo Building InternetMeter ^(Release, win-x64, framework-dependent^)...
    dotnet publish InternetMeter.csproj -c Release -r win-x64 --self-contained false -o "%OUT_DIR%"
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
