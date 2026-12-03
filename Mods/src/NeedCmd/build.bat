@echo off
:: Build NeedCmd.asi (32-bit) with LLVM-MinGW, same toolchain as the other NEED plugins.
:: Run from anywhere; output goes to build\NeedCmd.asi next to this file.
:: The image base matches the original NeedCmd.asi so it never collides with other plugins.
cd /d "%~dp0"
mkdir build 2>nul
i686-w64-mingw32-clang++ -std=c++17 -O2 -shared -static -fno-exceptions -fno-rtti -fms-extensions ^
  -Wl,--image-base=0x67300000 -o build\NeedCmd.asi NeedCmd.cpp
if errorlevel 1 (
  echo build failed
  exit /b 1
)
for %%A in ("build\NeedCmd.asi") do echo built: %%~zA bytes
echo Copy build\NeedCmd.asi to ..\..\ (the Mods folder) and to the NEEDRO game folder.
