// d3dx_user.ini is written by the loader and by Windseal: neither may lose what the other saved. No game needed
// cl /EHsc /std:c++17 /utf-8 saved.cpp ..\src\mods.cpp ..\src\common.cpp user32.lib, then: saved <an empty folder>
#include "../src/mods.h"
#include "check.h"
void reloadMods() {}

static std::string file() { return text(g_modsDir + L"\\d3dx_user.ini"); }

int wmain(int c, wchar_t **v) {
    if (c < 2)
        return 1;
    g_modsDir = g_gameDir = v[1];
    CreateDirectoryW((g_modsDir + L"\\Mods").c_str(), 0);
    CreateDirectoryW((g_modsDir + L"\\Mods\\A").c_str(), 0);
    put(g_modsDir + L"\\d3dx.ini", "[Include]\r\ninclude_recursive = Mods\r\n");
    put(g_modsDir + L"\\Mods\\A\\a.ini", "[Constants]\nglobal persist $one = 1\nglobal persist $two = 1\nglobal $three = 1\n");
    std::string A = "$\\mods\\a\\a.ini\\";
    put(g_modsDir + L"\\d3dx_user.ini", "[Constants]\r\n" + A + "one = 5\r\n$\\mods\\off\\b.ini\\x = 3\r\n");
    auto m = loadMods();
    Var *one = m->vars["mods\\a\\a.ini\\one"].get(), *two = m->vars["mods\\a\\a.ini\\two"].get();
    check("saved values are used", one && two && one->v == 5 && two->v == 1);
    // a preset picked in Windseal, and a key pressed in the game, before the loader has read the file again
    put(g_modsDir + L"\\d3dx_user.ini", "[Constants]\r\n" + A + "one = 7\r\n$\\mods\\off\\b.ini\\x = 4\r\n$\\mods\\new\\c.ini\\y = 9\r\n");
    two->v = 2;
    saveUser(*m);
    std::string t = file();
    check("the preset stays", t.find(A + "one = 7\r\n") != t.npos);
    check("the key press is saved", t.find(A + "two = 2\r\n") != t.npos);
    check("so is what belongs to other mods", t.find("b.ini\\x = 4") != t.npos && t.find("c.ini\\y = 9") != t.npos);
    check("only kept settings are written", t.find("three") == t.npos);
    one->v = 6;
    saveUser(*m);
    check("what changed last wins", file().find(A + "one = 6\r\n") != t.npos);
    // a file that can't be replaced
    HANDLE h = CreateFileW((g_modsDir + L"\\d3dx_user.ini").c_str(), GENERIC_READ, FILE_SHARE_READ, 0, OPEN_EXISTING, 0, 0);
    one->v = 8;
    saveUser(*m);
    CloseHandle(h);
    check("a save that fails is in the log", text(g_gameDir + L"\\windseal_loader.log").find("couldn't save the settings") != std::string::npos);
    saveUser(*m);
    check("and works the next time", file().find(A + "one = 8\r\n") != std::string::npos);
    // someone else, such as a virus scanner, has the file for a moment: what's in it for mods that are off may not get lost
    std::string was = file();
    h = CreateFileW((g_modsDir + L"\\d3dx_user.ini").c_str(), GENERIC_READ, 0, 0, OPEN_EXISTING, 0, 0);
    two->v = 3;
    check("a file that can't be read isn't written over", !saveUser(*m));
    auto n = loadMods();   // read again at that very moment
    CloseHandle(h);
    check("it's as it was", file() == was);
    check("and it's saved a moment later", saveUser(*m) && file().find(A + "two = 3\r\n") != t.npos && file().find("b.ini\\x = 4") != t.npos);
    check("mods then start with their own settings", n->vars["mods\\a\\a.ini\\one"]->v == 1);
    n->vars["mods\\a\\a.ini\\two"]->v = 9;
    check("which don't replace the saved ones", saveUser(*n) && file().find(A + "one = 8\r\n") != t.npos && file().find(A + "two = 9\r\n") != t.npos, file());
    return bad;
}
