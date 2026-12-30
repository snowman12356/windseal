// The loader's own start and end (main.cpp): the settings, the hooks on DirectX, a DLL that can't be loaded, and the last line of the log.
// No game needed, no wwm.exe and no dxgi.dll: the loader's source is built into this program
// cl /EHa /O2 /MT /std:c++17 /utf-8 start.cpp ..\src\common.cpp ..\src\mods.cpp ..\src\gpu.cpp ..\src\engine.cpp ..\minhook\src\*.c ..\minhook\src\hde\hde64.c d3d12.lib,
// then: start <an empty folder>
#include "../src/main.cpp"
#include <stdio.h>
#pragma comment(lib, "d3d12")
#pragma comment(lib, "dxguid")
#pragma comment(lib, "user32")
#pragma comment(lib, "ole32")
static int bad;

static void check(const char *what, bool ok) {
    printf("%s %s\n", ok ? "ok   " : "BREAK", what);
    bad += !ok;
}

int wmain(int c, wchar_t **v) {
    if (c < 2)
        return 1;
    g_gameDir = std::wstring(v[1]) + L"\\Jane Doe";
    CreateDirectoryW(g_gameDir.c_str(), 0);
    FILE *f;
    if (_wfopen_s(&f, (g_gameDir + L"\\wwm_dx12.ini").c_str(), L"wb"))
        return 1;
    fprintf(f, "[wwm-dx12]\r\nmods_dir = %s\\her mods\r\nload_dll = C:\\Users\\jane\\gone.dll\r\nload_dll = half.dll\r\n", narrow(g_gameDir).c_str());
    fclose(f);
    g_modsDir = modsDir();
    for (auto &p : settings("load_dll"))
        g_extra.push_back(p);
    g_ready = CreateEventW(0, TRUE, FALSE, 0);
    g_on = true;
    CloseHandle(CreateThread(0, 0, start, 0, 0, 0));
    ComPtr<IDXGIFactory1> fa;
    check("Windows' own DirectX is passed on", SUCCEEDED(my_CreateDXGIFactory1(IID_PPV_ARGS(&fa))) && fa);
    ComPtr<ID3D12Device> d;
    check("a device is made", SUCCEEDED(D3D12CreateDevice(0, D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(&d))));
    DllMain(GetModuleHandleW(0), DLL_PROCESS_DETACH, (void *)1);
    std::vector<BYTE> b;
    readFile(g_gameDir + L"\\windseal_loader.log", b);
    std::string t(b.begin(), b.end());
    auto has = [&](const char *s) { return t.find(s) != std::string::npos; };
    check("the first line is the one Windseal looks for", t.find("session: DirectX 12") == 15);
    check("version, build, day and Windows", has("Windseal loader " LOADER_VERSION ", build ") && has(", Windows 10.") && has("the mods folder is on a "));
    check("no Mods folder: said", has("! there's no Mods folder in <mods> (Windows error 3)"));
    check("a DLL that isn't there", has("! couldn't load <elsewhere>\\gone.dll (Windows error 126)") && has("! half.dll wasn't loaded"));
    check("ready in time", has("started in ") && !has("the game went on before"));
    check("the device is followed", has("following DirectX 12: 36 functions") && !g_off);
    check("the last line", t.size() > 28 && t.compare(t.size() - 26, 26, "the game closed normally\r\n") == 0);
    check("nobody's name or folder", !has("Jane") && !has("jane") && !has("her mods") && !has(":\\"));
    if (bad)
        printf("%s", t.c_str());
    printf(bad ? "== %d BROKEN\n" : "== all fine\n", bad);
    fflush(stdout);
    ExitProcess(bad);
}
