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
if /i "%~1"=="M6b1" goto bridge
if /i "%~1"=="M6b2" goto rollback
if /i "%~1"=="M6d1" goto rollback
if /i "%~1"=="M6c1" goto bridge
if /i "%~1"=="M6c2" goto bridge
if /i "%~1"=="M6d2" goto bridge
if /i "%~1"=="M6d3" goto bridge
if /i "%~1"=="M6d4" goto bridge
if /i "%~1"=="M6e" goto bridge
if /i "%~1"=="M6eRollback" goto layerrollback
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
goto done
:rollback
set "MILESTONE=M6b2"
if /i "%~1"=="M6d1" set "MILESTONE=M6d1"
if not exist build\%MILESTONE%\x64 mkdir build\%MILESTONE%\x64
cd build\%MILESTONE%\x64 || goto fail
set "SRC=..\..\..\native"
"%SDK%\samplecode\resources\Cnvtpipl.exe" %SRC%\CurveWarp.r CurveWarp.rc || goto fail
rc /nologo CurveWarp.rc || goto fail
rc /nologo /d %MILESTONE% /fo Rollback.res %SRC%\Rollback.rc || goto fail
cl /nologo /W4 /MT /O2 /DWIN32 /LD %SRC%\Rollback.cpp %SRC%\Transfer.cpp CurveWarp.res Rollback.res user32.lib /link /OPT:REF /MACHINE:X64 /OUT:CurveWarp.8bf || goto fail
if /i "%~2"=="test" (
    cl /nologo /W4 /MT /O2 /DWIN32 %SRC%\RollbackTest.cpp user32.lib || goto fail
    RollbackTest.exe || goto fail
)
goto done
:layerrollback
if not exist build\M6eRollback\x64 mkdir build\M6eRollback\x64
cd build\M6eRollback\x64 || goto fail
set "SRC=..\..\..\native"
set "LAYER=/DWIN32 /DACTIVE_LAYER /DRGB16_APPLY /DRGB_APPLY /DRGB_OUTPUT /DLAYER_ROLLBACK %SRC%\Capture.cpp %SRC%\Transfer.cpp %SRC%\Output.cpp bcrypt.lib user32.lib"
"%SDK%\samplecode\resources\Cnvtpipl.exe" %SRC%\M6e.r CurveWarp.rc || goto fail
rc /nologo CurveWarp.rc || goto fail
cl /nologo /W4 /MT /O2 /LD %LAYER% %SRC%\LayerRollback.cpp CurveWarp.res /link /MACHINE:X64 /OUT:CurveWarp.8bf || goto fail
if /i "%~2"=="test" (
    cl /nologo /W4 /MT /O2 %LAYER% %SRC%\LayerRollbackTest.cpp /FeLayerRollbackTest.exe || goto fail
    LayerRollbackTest.exe || goto fail
)
goto done
:bridge
set "MILESTONE=M6b1"
if /i "%~1"=="M6c1" set "MILESTONE=M6c1"
if /i "%~1"=="M6c2" set "MILESTONE=M6c2"
if /i "%~1"=="M6d2" set "MILESTONE=M6d2"
if /i "%~1"=="M6d3" set "MILESTONE=M6d3"
if /i "%~1"=="M6d4" set "MILESTONE=M6d4"
if /i "%~1"=="M6e" set "MILESTONE=M6e"
if not exist build\%MILESTONE%\x64 mkdir build\%MILESTONE%\x64
cd build\%MILESTONE%\x64 || goto fail
set "SRC=..\..\..\native"
set "CAPTURE="
set "RESOURCE=CurveWarp"
if "%MILESTONE%"=="M6e" set "RESOURCE=M6e"
if not "%MILESTONE%"=="M6b1" set "CAPTURE=/DRGB_CAPTURE %SRC%\Capture.cpp %SRC%\Transfer.cpp bcrypt.lib"
if "%MILESTONE%"=="M6c2" set "CAPTURE=/DRGB_EDIT %CAPTURE%"
if "%MILESTONE%"=="M6d3" set "CAPTURE=/DRGB_APPLY /DRGB_EDIT /DRGB_OUTPUT %CAPTURE% %SRC%\Output.cpp"
if "%MILESTONE%"=="M6d4" set "CAPTURE=/DRGB16_APPLY /DRGB_APPLY /DRGB_EDIT /DRGB_OUTPUT %CAPTURE% %SRC%\Output.cpp"
if "%MILESTONE%"=="M6e" set "CAPTURE=/DACTIVE_LAYER /DRGB16_APPLY /DRGB_APPLY /DRGB_EDIT /DRGB_OUTPUT %CAPTURE% %SRC%\Output.cpp"
if "%MILESTONE%"=="M6d2" set "CAPTURE=/DRGB_EDIT /DRGB_OUTPUT %CAPTURE% %SRC%\Output.cpp"
"%SDK%\samplecode\resources\Cnvtpipl.exe" %SRC%\%RESOURCE%.r CurveWarp.rc || goto fail
rc /nologo CurveWarp.rc || goto fail
rc /nologo /fo Bridge.res %SRC%\Bridge.rc || goto fail
cl /nologo /W4 /MT /O2 /DWIN32 /LD %CAPTURE% %SRC%\Bridge.cpp CurveWarp.res Bridge.res user32.lib ole32.lib advapi32.lib /link /MACHINE:X64 /OUT:CurveWarp.8bf || goto fail
if not exist Desktop mkdir Desktop
set "EDITOR=..\..\..\managed\Desktop\bin\%MILESTONE%\Release\net10.0-windows"
copy /Y %EDITOR%\CurveWarp.Desktop.exe Desktop\ >nul || goto fail
copy /Y %EDITOR%\*.dll Desktop\ >nul || goto fail
copy /Y %EDITOR%\*.json Desktop\ >nul || goto fail
if /i "%~2"=="test" (
    cl /nologo /W4 /MT /O2 /DWIN32 %CAPTURE% %SRC%\BridgeTest.cpp user32.lib /FeBridgeTest.exe || goto fail
    BridgeTest.exe || goto fail
)
:done
popd
exit /b 0
:fail
popd
exit /b 1
