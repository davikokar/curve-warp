@echo off
setlocal
pushd "%~dp0.." || exit /b 1
set "SDK=%CD%\build\adobe\pluginsdk"
set "API=%SDK%\photoshopapi"
set "VC=%ProgramFiles(x86)%\Microsoft Visual Studio 11.0\VC"
set "KIT=%ProgramFiles(x86)%\Windows Kits\8.0"
set "PATH=%VC%\bin\amd64;%KIT%\bin\x64;%PATH%"
set "INCLUDE=%VC%\include;%KIT%\Include\shared;%KIT%\Include\um;%API%;%API%\photoshop;%API%\pica_sp"
set "LIB=%VC%\lib\amd64;%KIT%\Lib\win8\um\x64"
if not exist build\x64 mkdir build\x64
cd build\x64 || goto fail
"%SDK%\samplecode\resources\Cnvtpipl.exe" ..\..\native\CurveWarp.r CurveWarp.rc || goto fail
rc /nologo CurveWarp.rc || goto fail
rc /nologo /fo Dialog.res ..\..\native\Dialog.rc || goto fail
cl /nologo /W4 /MT /O2 /DWIN32 /LD ..\..\native\CurveWarp.cpp ..\..\native\Transfer.cpp CurveWarp.res Dialog.res user32.lib /link /MACHINE:X64 /OUT:CurveWarp.8bf || goto fail
if /i "%~1"=="test" (
    cl /nologo /W4 /MT /DWIN32 ..\..\native\SmokeTest.cpp user32.lib || goto fail
    SmokeTest.exe || goto fail
)
popd
exit /b 0
:fail
popd
exit /b 1
