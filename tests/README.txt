Run everything:   powershell -ExecutionPolicy Bypass -File tests\run.ps1
Only some:        tests\run.ps1 -Suites install,backup

The loader's own tests, in loader/tests, are built and run by hand; the first lines of each say how. Run them in "Test runs", not in TEMP: a virus
scanner holds unknown programs there.

Stress tests:     powershell -ExecutionPolicy Bypass -File tests\stress.ps1
They start no game, not even the stand-in. With -Suites it also runs the older suites that need none. CONTROLS.md lists every control and what it runs; one of the suites checks that list against the
source. SMOKE-TEST.md is the 5-minute check for a person in the real game.

It builds the app together with break-test/ and runs the suites side by side on throwaway copies in TEMP, on a hidden desktop. Nothing touches
your game, your mods or your settings, and nothing is started through Steam. Needs the .NET 10 SDK.

The live suites run against a stand-in game with the real loader: loader/tests/standin.cpp. ui/standin/ holds a built one with the mesh and
shader files it reads. It isn't in the public repo, because those files may come from the game; without it, without a built loader
(loader/built/dxgi.dll) or without the game's own D3D12 folder, those suites are left out. "shapetest" also needs Blender.
"blender" runs Windseal's Blender script in every installed version, with made-up meshes and no game; WWMTOOL_TEST_SET=<a grabbed set> adds that set.
"farlook" takes pictures of Add far LOD with the grabs in WWMTOOL_TEST_GRABS=<a Textures folder>; it works on copies.
-Mods <a mods folder with Nude_PC and HideUI in it> adds the parts that read real mods.

To look at the stand-in yourself: copy ui/standin/ to a folder, add dxgi.dll, D3D12, a wwm_dx12.ini and a mods folder with a d3dx.ini, and start
wwm.exe --commandline-dx12-control=1. SIMFRAMES=100000000 keeps it running, SIMCROWD=1 adds a second person. Give every run its own
WWMTOOL_TEST_MEMORY, so it never touches the real game's shared memory.

ui/icon.ps1 draws the program's icon.
