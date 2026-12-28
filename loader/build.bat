@echo off
rem builds dxgi.dll into the folder given as the first argument
call "C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul 2>nul
set S=%~dp0
cd /d "%~1" || exit /b 1
cl /nologo /c /O2 /MT /W3 "%S%minhook\src\buffer.c" "%S%minhook\src\hook.c" "%S%minhook\src\trampoline.c" "%S%minhook\src\hde\hde64.c" || exit /b 1
cl /nologo /c /O2 /MT /W3 /EHsc /std:c++17 /utf-8 /MP "%S%src\common.cpp" "%S%src\mods.cpp" "%S%src\gpu.cpp" "%S%src\engine.cpp" "%S%src\main.cpp" || exit /b 1
rc /nologo /fo version.res "%S%src\version.rc" || exit /b 1
link /nologo /DLL /OUT:dxgi.dll /DEF:"%S%src\dxgi.def" buffer.obj hook.obj trampoline.obj hde64.obj common.obj mods.obj gpu.obj engine.obj main.obj version.res user32.lib ole32.lib dxguid.lib || exit /b 1
