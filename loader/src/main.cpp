// Windseal loader: the dxgi.dll the game picks up. It runs mods in DirectX 12 and passes everything else on. It hides nothing:
// the file, its name and its log are plain to see. GPL-3.0-or-later.
#include "engine.h"
#include "../minhook/include/MinHook.h"
#include <stdlib.h>
#define LOADER_VERSION "0.5"
extern "C" __declspec(dllexport) const char WindsealLoader[] = "Windseal loader " LOADER_VERSION;

// everything else goes to Windows' own dxgi.dll, wherever Windows is installed
#define PASSON(n) __pragma(comment(linker, "/export:" #n "=\\\\.\\GLOBALROOT\\SystemRoot\\System32\\dxgi.dll." #n))
PASSON(ApplyCompatResolutionQuirking)
PASSON(CompatString) PASSON(CompatValue) PASSON(DXGID3D10CreateDevice) PASSON(DXGID3D10CreateLayeredDevice) PASSON(DXGID3D10GetLayeredDeviceSize)
    PASSON(DXGID3D10RegisterLayers) PASSON(DXGIDeclareAdapterRemovalSupport) PASSON(DXGIDisableVBlankVirtualization) PASSON(DXGIDumpJournal)
        PASSON(DXGIGetDebugInterface1) PASSON(DXGIReportAdapterConfiguration) PASSON(PIXBeginCapture) PASSON(PIXEndCapture) PASSON(PIXGetCaptureState)
            PASSON(SetAppCompatStringPointer) PASSON(UpdateHMDEmulationStatus)

                static HANDLE g_ready;
static bool g_on;

static HMODULE realDxgi() {
    static HMODULE m = systemDll(L"dxgi.dll");
    return m;
}

typedef HRESULT(WINAPI *T_Dev)(IUnknown *, D3D_FEATURE_LEVEL, REFIID, void **);
static T_Dev o_Dev;

static HRESULT WINAPI h_Dev(IUnknown *a, D3D_FEATURE_LEVEL l, REFIID i, void **o) {
    HRESULT h = o_Dev(a, l, i, o);
    if (SUCCEEDED(h) && o && *o && !t_own) {
        ComPtr<ID3D12Device> d;
        if (SUCCEEDED(((IUnknown *)*o)->QueryInterface(IID_PPV_ARGS(&d))))
            installDevice(d.Get());
    }
    return h;
}

static std::vector<std::wstring> settings(const char *k) {   // every line with this name, in any text format, so that a path may be in any language
    std::vector<std::wstring> r;
    std::vector<BYTE> b;
    if (!readFile(g_gameDir + L"\\wwm_dx12.ini", b))
        return r;
    std::string t = textOf(b);
    for (size_t at = 0; at < t.size();) {
        size_t e = t.find('\n', at);
        if (e == std::string::npos)
            e = t.size();
        std::string l = trim(t.substr(at, e - at));
        at = e + 1;
        size_t q = l.find('=');
        if (q != std::string::npos && lower(trim(l.substr(0, q))) == k)
            r.push_back(widen(trim(l.substr(q + 1))));
    }
    return r;
}

static std::wstring setting(const char *k, const wchar_t *no) {
    auto l = settings(k);
    return l.empty() ? no : l[0];
}

static std::wstring modsDir() {
    std::wstring p = setting("mods_dir", L"");
    while (!p.empty() && p.back() == L'\\')
        p.pop_back();
    return p;
}

// the DLLs the player chose (load_dll lines), such as ReShade. They come after our own hooks, so they see the picture with mods in it
static std::vector<std::wstring> g_extra;

static void loadExtra() {
    for (auto &p : g_extra) {
        if (p.size() < 3 || p[1] != L':') {
            say("%s wasn't loaded: it needs its whole path", narrow(p).c_str());
            continue;
        }
        HMODULE m = LoadLibraryExW(p.c_str(), 0, LOAD_WITH_ALTERED_SEARCH_PATH);
        DWORD e = GetLastError();
        if (m)
            say("loaded %s", narrow(p).c_str());
        else
            say("couldn't load %s (Windows error %lu)", narrow(p).c_str(), e);
    }
}

static DWORD WINAPI start(void *) {
    say("session: DirectX 12");
    say("Windseal loader " LOADER_VERSION ", mods in %s", narrow(g_modsDir).c_str());
    HMODULE m = systemDll(L"d3d12.dll");
    void *f = m ? (void *)GetProcAddress(m, "D3D12CreateDevice") : nullptr;
    if (!f || MH_Initialize() != MH_OK || !hookAt(f, (void *)h_Dev, (void **)&o_Dev, "D3D12CreateDevice")) {
        say("DirectX 12 not found: mods are off until the game restarts");
        g_off = true;
    } else {
        MH_ApplyQueued();
        Own own;
        installFactory();
    }
    loadExtra();
    SetEvent(g_ready);
    return 0;
}

static void waitReady() {
    if (g_on)
        WaitForSingleObject(g_ready, g_extra.empty() ? 3000 : 15000);
}

extern "C" HRESULT WINAPI my_CreateDXGIFactory(REFIID i, void **o) {
    waitReady();
    return ((HRESULT(WINAPI *)(REFIID, void **))GetProcAddress(realDxgi(), "CreateDXGIFactory"))(i, o);
}

extern "C" HRESULT WINAPI my_CreateDXGIFactory1(REFIID i, void **o) {
    waitReady();
    return ((HRESULT(WINAPI *)(REFIID, void **))GetProcAddress(realDxgi(), "CreateDXGIFactory1"))(i, o);
}

extern "C" HRESULT WINAPI my_CreateDXGIFactory2(UINT f, REFIID i, void **o) {
    waitReady();
    return ((HRESULT(WINAPI *)(UINT, REFIID, void **))GetProcAddress(realDxgi(), "CreateDXGIFactory2"))(f, i, o);
}

BOOL WINAPI DllMain(HINSTANCE h, DWORD why, void *) {
    if (why != DLL_PROCESS_ATTACH)
        return TRUE;
    DisableThreadLibraryCalls(h);
    wchar_t p[MAX_PATH];
    GetModuleFileNameW(h, p, MAX_PATH);
    g_gameDir = p;
    g_gameDir.resize(g_gameDir.find_last_of(L'\\'));
    GetModuleFileNameW(0, p, MAX_PATH);
    if (_wcsicmp(wcsrchr(p, L'\\') + 1, L"wwm.exe"))
        return TRUE;
    if (!wcsstr(GetCommandLineW(), L"dx12-control=1")) {
        say("session: DirectX 11: the game runs without mods here");
        return TRUE;
    }
    g_debug = _wtoi(setting("debug", L"0").c_str()) != 0;
    g_modsDir = modsDir();
    if (g_modsDir.empty() || _wtoi(setting("mods_on", L"1").c_str()) == 0)
        return TRUE;
    for (auto &p : settings("load_dll"))
        if (!p.empty())
            g_extra.push_back(p);
    g_ready = CreateEventW(0, TRUE, FALSE, 0);
    g_on = true;
    CloseHandle(CreateThread(0, 0, start, 0, 0, 0));
    return TRUE;
}
