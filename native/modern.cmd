@echo off
setlocal
pushd "%~dp0.." || exit /b 1
set "SRC=%CD%\native"
set "SDK=%CD%\build\adobe\pluginsdk"
set "LAB=%CD%\build\M9_3_3"
set "OUT=%LAB%\build\M6e\x64"
set "VS="
if not exist "%LAB%" mkdir "%LAB%" || goto fail
"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -version "[17.14,18.0)" -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 Microsoft.VisualStudio.Component.Windows11SDK.26100 -property installationPath > "%LAB%\vs-path.txt" || goto fail
set /p VS=<"%LAB%\vs-path.txt"
if not defined VS (
    echo Requires Visual Studio 2022 17.14 with x64 C++ and SDK 26100.
    goto fail
)
call "%VS%\Common7\Tools\VsDevCmd.bat" -no_logo -arch=x64 -host_arch=x64 -winsdk=10.0.26100.0 || goto fail
echo Toolset %VCToolsVersion% SDK %WindowsSDKVersion%
if not "%VCToolsVersion:~0,3%"=="14." goto fail
if not "%WindowsSDKVersion:~0,10%"=="10.0.26100" goto fail
set "API=%SDK%\photoshopapi"
set "INCLUDE=%INCLUDE%;%API%;%API%\photoshop;%API%\pica_sp"
set "FLAGS=/nologo /W4 /MT /O2 /DWIN32 /DACTIVE_LAYER /DRGB16_APPLY /DRGB_APPLY /DRGB_OUTPUT"
set COMMON="%SRC%\Capture.cpp" "%SRC%\Transfer.cpp" "%SRC%\Output.cpp" bcrypt.lib user32.lib
if not exist "%OUT%" mkdir "%OUT%" || goto fail
cd /d "%OUT%" || goto fail
"%SDK%\samplecode\resources\Cnvtpipl.exe" "%SRC%\M6e.r" CurveWarp.rc || goto fail
rc /nologo CurveWarp.rc || goto fail
rc /nologo /fo Bridge.res "%SRC%\Bridge.rc" || goto fail
cl %FLAGS% /LD /DRGB_EDIT /DRGB_CAPTURE %COMMON% "%SRC%\Bridge.cpp" CurveWarp.res Bridge.res ole32.lib advapi32.lib /link /MACHINE:X64 /OUT:CurveWarp.8bf /MAP:CurveWarp.map /VERBOSE:LIB > link.log 2>&1
if errorlevel 1 (
    type link.log
    goto fail
)
findstr /i /c:"warning " link.log
dumpbin /headers /exports /dependents CurveWarp.8bf > filter.txt || goto fail
if /i not "%~1"=="test" goto done
if not exist Desktop mkdir Desktop || goto fail
copy /y "%LAB%\Backups\Photoshop\Desktop\*" Desktop\ >nul || goto fail
cl %FLAGS% /DRGB_EDIT /DRGB_CAPTURE %COMMON% "%SRC%\BridgeTest.cpp" /FeBridgeTest.exe || goto fail
BridgeTest.exe || goto fail
if not exist "%LAB%\rollback" mkdir "%LAB%\rollback" || goto fail
cd /d "%LAB%\rollback" || goto fail
cl %FLAGS% /DLAYER_ROLLBACK %COMMON% "%SRC%\LayerRollbackTest.cpp" /FeLayerRollbackTest.exe || goto fail
LayerRollbackTest.exe || goto fail
:done
popd
exit /b 0
:fail
popd
exit /b 1
