// d3dx_user.ini is written by the loader and by Windseal: neither may lose what the other saved. No game needed
// cl /EHsc /std:c++17 /utf-8 saved.cpp ..\src\mods.cpp ..\src\common.cpp user32.lib, then: saved <an empty folder>
#include "../src/mods.h"
#include <stdio.h>
void reloadMods() {}
static int bad;

static void check(const char *what, bool ok) {
    printf("%s %s\n", ok ? "ok   " : "BREAK", what);
    bad += !ok;
}

static void put(const std::wstring &file, const std::string &text) {
    FILE *f;
    if (!_wfopen_s(&f, file.c_str(), L"wb")) {
        fwrite(text.data(), 1, text.size(), f);
        fclose(f);
    }
}

static std::string file() {
    std::vector<BYTE> b;
    readFile(g_modsDir + L"\\d3dx_user.ini", b);
    return std::string(b.begin(), b.end());
}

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
    std::vector<BYTE> log;
    readFile(g_gameDir + L"\\windseal_loader.log", log);
    check("a save that fails is in the log", std::string(log.begin(), log.end()).find("couldn't save the settings") != std::string::npos);
    saveUser(*m);
    check("and works the next time", file().find(A + "one = 8\r\n") != std::string::npos);
    return bad;
}
