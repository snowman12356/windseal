Presses every button and feeds the tool bad files, on throwaway copies and a hidden desktop.
Dialogs, the clipboard and starting programs are replaced by Stubs.cs, so nothing opens and Steam is never started.

It needs a folder "hr" next to the output folder: the stand-in game with a mods folder, as in alltests.ps1.
Build:  dotnet build drive.csproj -c Release -p:AppSrc=<path to Source\app> -o <folder>
Run:    drive.exe --desk <output folder> mods install backup pictures pages tools make windows extra sizes "monkey 1"
        set WWMTOOL_TEST_CLOSED=1. For "live" and "monkey 1 live" also set WWMTOOL_TEST_MEMORY=Local\WwmHuntT8 and SIMFRAMES=100000000.

Run --hunttest, --shapetest and --selftest through  drive.exe --deskrun <seconds> <tool exe> <args>  so their windows can't pick up key presses. Always set WWMTOOL_TEST_CLOSED=1: it also stops the tool from starting the game through Steam.
odd* suites: letters, numbers and names from every language, in names, .ini files, folders, zips and paths. "oddlive" needs the stand-in game.
"hideview" and "charview" need HIDE_SET=<a pictures folder with a shape>; "sizes" needs a pub\Backgrounds folder next to the output folder; "character" needs SIMCROWD=1.
"keys", "mine" and one check in "extra" need TEST_MODS=<a mods folder with Nude_PC and HideUI in it>; one check in "uninst" needs TEST_RELEASE=<an unzipped release>. Without them they are skipped.
