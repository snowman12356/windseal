The stand-in game is loader/tests/standin.cpp. The folder ui/standin/ holds a built one with the mesh and shader files it reads.
It isn't in the public repo, because those files may come from the game; tests that need the stand-in can't run without it.
To run it, copy ui/standin/ to a folder "hr", add loader/built/dxgi.dll, the game's own D3D12 folder, a wwm_dx12.ini and a
mods folder with a d3dx.ini, and start wwm.exe --commandline-dx12-control=1.
Set SIMFRAMES=100000000, or it quits after a while and longer tests fail halfway. SIMCROWD=1 adds a second person.

ui/icon.ps1: draws the program's icon. break-test/: presses everything and feeds in bad files.

Use WWMTOOL_TEST_MEMORY so tests never touch the real game's shared memory; a name of its own for each run at the same time.
