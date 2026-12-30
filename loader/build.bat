@echo off
rem builds dxgi.dll into the folder given as the first argument
rem /EHa, not /EHsc: after a fault that is caught, locks have to be let go, or the game hangs
rem /guard:cf: a pointer that was tampered with ends the game instead of running something else. /sdl: more checks, by the compiler and while it runs
rem dxgi.pdb says which line of the source a place such as "dxgi.dll+0x1234" in the log is. Keep it with its dxgi.dll; the game doesn't need it
set "W=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
set "V="
if exist "%W%" for /f "usebackq delims=" %%i in (`"%W%" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "V=%%i"
if not exist "%V%\VC\Auxiliary\Build\vcvars64.bat" echo This needs the Visual Studio Build Tools with C++ & exit /b 1
call "%V%\VC\Auxiliary\Build\vcvars64.bat" >nul 2>nul
set S=%~dp0
cd /d "%~1" || exit /b 1
cl /nologo /c /O2 /Z7 /MT /W3 /guard:cf "%S%minhook\src\buffer.c" "%S%minhook\src\hook.c" "%S%minhook\src\trampoline.c" "%S%minhook\src\hde\hde64.c" || exit /b 1
cl /nologo /c /O2 /Z7 /MT /W3 /sdl /guard:cf /EHa /std:c++17 /utf-8 /MP "%S%src\common.cpp" "%S%src\mods.cpp" "%S%src\gpu.cpp" "%S%src\engine.cpp" "%S%src\hooks.cpp" "%S%src\track.cpp" "%S%src\pipes.cpp" "%S%src\colour.cpp" "%S%src\draw.cpp" "%S%src\hunt.cpp" "%S%src\collect.cpp" "%S%src\save.cpp" "%S%src\freeze.cpp" "%S%src\pulse.cpp" "%S%src\main.cpp" || exit /b 1
rc /nologo /fo version.res "%S%src\version.rc" || exit /b 1
link /nologo /DLL /guard:cf /DEBUG /OPT:REF /OPT:ICF /INCREMENTAL:NO /PDBALTPATH:dxgi.pdb /OUT:dxgi.dll /DEF:"%S%src\dxgi.def" buffer.obj hook.obj trampoline.obj hde64.obj common.obj mods.obj gpu.obj engine.obj hooks.obj track.obj pipes.obj colour.obj draw.obj hunt.obj collect.obj save.obj freeze.obj pulse.obj main.obj version.res user32.lib ole32.lib dxguid.lib || exit /b 1
