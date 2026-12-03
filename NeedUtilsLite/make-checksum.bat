@echo off
rem Creates NeedUtilsLite.exe.sha256 in the publish folder.
rem Run "dotnet publish -c Release" in this folder first, then double-click this file.

setlocal
set "PUBLISH=%~dp0bin\Release\net8.0-windows\win-x64\publish"

if not exist "%PUBLISH%\NeedUtilsLite.exe" (
    echo Could not find %PUBLISH%\NeedUtilsLite.exe
    echo Run "dotnet publish -c Release" in this folder first.
    pause
    exit /b 1
)

powershell -NoProfile -Command "(Get-FileHash '%PUBLISH%\NeedUtilsLite.exe' -Algorithm SHA256).Hash.ToLower() + '  NeedUtilsLite.exe' | Set-Content -Encoding ascii -NoNewline '%PUBLISH%\NeedUtilsLite.exe.sha256'"

if errorlevel 1 (
    echo Something went wrong while creating the checksum.
    pause
    exit /b 1
)

echo.
echo Created: %PUBLISH%\NeedUtilsLite.exe.sha256
type "%PUBLISH%\NeedUtilsLite.exe.sha256"
echo.
echo.
pause
