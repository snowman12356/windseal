// Windseal loader: the dxgi.dll the game picks up. It runs mods in DirectX 12 and passes everything else on. It hides nothing:
// the file, its name and its log are plain to see. GPL-3.0-or-later.
#include "engine.h"
#include "version.h"
#include "../minhook/include/MinHook.h"
#include <stdlib.h>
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
    if (!readFile(g_gameDir + L"\\wwm_dx12.ini", b, TEXTMOST))
        return r;
    std::string t = textOf(b), l, n, v;
    for (size_t at = 0; nextLine(t, at, l);)
        if (splitLine(l, n, v) && n == k)
            r.push_back(widen(v));
    return r;
}

static std::wstring setting(const char *k, const wchar_t *no) {
    auto l = settings(k);
    return l.empty() ? no : l[0];
}

static std::wstring modsDir() {
    std::wstring p = setting("mods_dir", L"");
    if (!p.empty())
        p = fullPath(p);
    while (!p.empty() && p.back() == L'\\')
        p.pop_back();
    return p;
}

// the DLLs the player chose (load_dll lines), such as ReShade. They come after our own hooks, so they see the picture with mods in it
static std::vector<std::wstring> g_extra;

static void loadExtra() {
    for (auto &p : g_extra) {
        if (p.size() < 3 || p[1] != L':') {
            warn("%s wasn't loaded: it needs its whole path", narrow(p).c_str());
            continue;
        }
        HMODULE m = LoadLibraryExW(p.c_str(), 0, LOAD_WITH_ALTERED_SEARCH_PATH);
        DWORD e = GetLastError();
        if (m)
            say("loaded %s", narrow(p).c_str());
        else
            warn("couldn't load %s (Windows error %lu)", narrow(p).c_str(), e);
    }
}

static DWORD build() {   // the same number as in the dxgi.dll and dxgi.pdb it was made with
    HMODULE m = nullptr;
    GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCWSTR)&build, &m);
    return m ? ((IMAGE_NT_HEADERS *)((BYTE *)m + ((IMAGE_DOS_HEADER *)m)->e_lfanew))->FileHeader.TimeDateStamp : 0;
}

static void sayWhere() {   // the lines have only the time, so the day comes first. The game's command line stays out: it can hold a login
    SYSTEMTIME t;
    GetLocalTime(&t);
    RTL_OSVERSIONINFOW v = { sizeof v };
    if (auto f = (LONG(WINAPI *)(RTL_OSVERSIONINFOW *))GetProcAddress(GetModuleHandleW(L"ntdll.dll"), "RtlGetVersion"))
        f(&v);
    say("%04d-%02d-%02d, Windows %lu.%lu.%lu, process %lu, debug %s, %zu DLLs to load", t.wYear, t.wMonth, t.wDay, v.dwMajorVersion, v.dwMinorVersion,
        v.dwBuildNumber, GetCurrentProcessId(), g_debug ? "on" : "off", g_extra.size());
    // where the mods are stays out of the log, but what can go wrong with such a place doesn't
    bool plain = true;
    for (wchar_t c : g_modsDir)
        plain &= c < 128;
    UINT kind = g_modsDir.size() > 2 && g_modsDir[1] == L':' ? GetDriveTypeW(g_modsDir.substr(0, 2).append(L"\\").c_str()) : DRIVE_REMOTE;
    say("the mods folder is on a %s drive; its path has %zu characters%s", kind == DRIVE_FIXED ? "fixed" : kind == DRIVE_REMOTE ? "network" : kind == DRIVE_REMOVABLE ? "removable" : "odd",
        g_modsDir.size(), plain ? "" : ", not all of them English");
    if (GetFileAttributesW((g_modsDir + L"\\Mods").c_str()) == INVALID_FILE_ATTRIBUTES)
        warn("there's no Mods folder in %s (Windows error %lu)", narrow(g_modsDir).c_str(), GetLastError());
}

static DWORD WINAPI start(void *) {
    u64 t = GetTickCount64();
    say("session: DirectX 12");
    say("Windseal loader " LOADER_VERSION ", build %08lx", build());
    sayWhere();
    HMODULE m = systemDll(L"d3d12.dll");
    void *f = m ? (void *)GetProcAddress(m, "D3D12CreateDevice") : nullptr;
    if (!f || MH_Initialize() != MH_OK || !hookAt(f, (void *)h_Dev, (void **)&o_Dev, "D3D12CreateDevice")) {
        warn("DirectX 12 not found: mods are off until the game restarts");
        g_off = true;
    } else {
        applyHooks("D3D12CreateDevice");
        Own own;
        installFactory();
        watch();
    }
    u64 hooked = GetTickCount64() - t;
    loadExtra();
    SetEvent(g_ready);
    say("started in %llu ms, %llu of them for DirectX", GetTickCount64() - t, hooked);
    return 0;
}

static void waitReady() {
    if (g_on && WaitForSingleObject(g_ready, g_extra.empty() ? 3000 : 15000) != WAIT_OBJECT_0)
        warnOnce("late", "the game went on before the loader was ready: it may have missed the game's device or window, and mods with it");
}

// Windows' own function of that name. Without it the game gets an error it can show, instead of a crash
template <class F, class... A> static HRESULT windows(const char *name, A... a) {
    waitReady();
    HMODULE m = realDxgi();
    auto f = m ? (F)GetProcAddress(m, name) : nullptr;
    if (f)
        return f(a...);
    warnOnce(name, "Windows' own dxgi.dll %s, so the game can't start its graphics", m ? "doesn't have what the game asks for" : "can't be loaded");
    return DXGI_ERROR_UNSUPPORTED;
}

extern "C" HRESULT WINAPI my_CreateDXGIFactory(REFIID i, void **o) {
    return windows<HRESULT(WINAPI *)(const IID *, void **)>("CreateDXGIFactory", &i, o);
}

extern "C" HRESULT WINAPI my_CreateDXGIFactory1(REFIID i, void **o) {
    return windows<HRESULT(WINAPI *)(const IID *, void **)>("CreateDXGIFactory1", &i, o);
}

extern "C" HRESULT WINAPI my_CreateDXGIFactory2(UINT f, REFIID i, void **o) {
    return windows<HRESULT(WINAPI *)(UINT, const IID *, void **)>("CreateDXGIFactory2", f, &i, o);
}

BOOL WINAPI DllMain(HINSTANCE h, DWORD why, void *) {
    if (why == DLL_PROCESS_DETACH && g_on)
        sayLast("the game closed normally");   // missing when it crashed, or was ended from outside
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
    if (g_modsDir.empty() || _wtoi(setting("mods_on", L"1").c_str()) == 0) {
        warn(g_modsDir.empty() ? "wwm_dx12.ini has no mods_dir, or can't be read: the game runs without mods" : "mods_on is 0 in wwm_dx12.ini: the game runs without mods");
        return TRUE;
    }
    for (auto &p : settings("load_dll"))
        if (!p.empty())
            g_extra.push_back(p);
    g_ready = CreateEventW(0, TRUE, FALSE, 0);
    g_on = true;
    CloseHandle(CreateThread(0, 0, start, 0, 0, 0));
    return TRUE;
}
