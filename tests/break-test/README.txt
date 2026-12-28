Presses every button and feeds the tool bad files. tests\run.ps1 builds and runs it; see tests\README.txt.

Dialogs, the clipboard and starting programs are replaced by Stubs.cs, so nothing opens. Bot.Real starts programs for real.
A suite is a method called Run_<name>. Add its name to the list in run.ps1.

By hand:  drive.exe --desk <output folder> mods install "monkey 1"     with WWMTOOL_TEST_CLOSED=1
"hideview" and "charview" need HIDE_SET=<a pictures folder with a shape>. One check in "uninst" needs TEST_RELEASE=<an unzipped release>.
