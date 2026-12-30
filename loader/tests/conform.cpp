// What the conformance audit of 2026-12-30 found: links, folders without an end, and what happens when Windows or DirectX says no. No game needed
// Build like limits.cpp, then: conform <an empty folder>
#include "../src/engine.h"
#include "../src/hunt.h"
#include "check.h"
#include <winioctl.h>
#include <limits.h>
#pragma comment(lib, "user32")
#pragma comment(lib, "d3d12")
#pragma comment(lib, "ole32")
#pragma comment(lib, "dxguid")

static std::wstring top;
static std::string logText() { return text(g_gameDir + L"\\windseal_loader.log"); }

static bool link(const std::wstring &at, const std::wstring &to) {   // a folder that leads elsewhere, also to where mklink /J doesn't go
    const std::wstring real = L"\\??\\" + to;
    CreateDirectoryW(at.c_str(), 0);
    HANDLE h = CreateFileW(at.c_str(), GENERIC_WRITE, 0, 0, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS, 0);
    USHORT n = (USHORT)(real.size() * 2);
    std::vector<BYTE> b(16 + n + 4);
    *(UINT *)&b[0] = IO_REPARSE_TAG_MOUNT_POINT;
    *(USHORT *)&b[4] = 8 + n + 4;
    *(USHORT *)&b[10] = n;
    *(USHORT *)&b[12] = n + 2;
    memcpy(&b[16], real.data(), n);
    DWORD got;
    bool ok = DeviceIoControl(h, FSCTL_SET_REPARSE_POINT, b.data(), (DWORD)b.size(), 0, 0, &got, 0) != 0;
    CloseHandle(h);
    return ok;
}

static void folder(const std::wstring &x) { CreateDirectoryW(x.c_str(), 0); }

static void folders() {
    const std::wstring mods = g_modsDir + L"\\Mods", a = mods + L"\\A", out = top + L"\\else";
    for (auto &x : { mods, a, out, a + L"\\ShaderFixes_DX12", mods + L"\\B" })
        folder(x);
    const std::string ini = "[TextureOverrideA]\nhash = 0a1b2c3d\nhandling = skip\n", shader = "DXBC" + std::string(60, 0);
    put(g_modsDir + L"\\d3dx.ini", "[Include]\ninclude_recursive = Mods\n");
    put(a + L"\\a.ini", ini);
    put(out + L"\\o.ini", ini);
    put(out + L"\\1111111111111111-vs.dxil", shader);
    put(a + L"\\ShaderFixes_DX12\\2222222222222222-vs.dxil", shader);

    // links back to where they are in: two of them would be 2 to the power of 32 folders
    bool made = link(a + L"\\back", a) && link(a + L"\\back2", mods);
    u64 t = GetTickCount64();
    auto m = loadMods();
    t = GetTickCount64() - t;
    check("links that lead back are read once, and named", made && t < 3000 && m->files == 2 && logText().find("back isn't read: it leads back") != std::string::npos,
          std::to_string(t) + " ms, " + std::to_string(m->files) + " files");
    t = GetTickCount64();
    loadFixes();
    t = GetTickCount64() - t;
    check("the same for replacement shaders", t < 3000 && logText().find("1 replacement vertex shaders") != std::string::npos, std::to_string(t) + " ms");
    RemoveDirectoryW((a + L"\\back").c_str());
    RemoveDirectoryW((a + L"\\back2").c_str());

    // the player's own links on this PC keep working, as decided on 2026-12-30. To another computer they don't
    made = link(mods + L"\\B\\ShaderFixes_DX12", out) && link(mods + L"\\B\\near", out);
    check("a link to a folder of this PC works", made && loadMods()->files == 4);
    loadFixes();
    check("also for replacement shaders", logText().find("2 replacement vertex shaders") != std::string::npos);
    RemoveDirectoryW((mods + L"\\B\\ShaderFixes_DX12").c_str());
    made = link(mods + L"\\B\\ShaderFixes_DX12", L"UNC\\192.0.2.1\\share") && link(mods + L"\\B\\far", L"UNC\\192.0.2.1\\share");
    t = GetTickCount64();
    loadFixes();
    t = GetTickCount64() - t;
    std::string l = logText();
    check("replacement shaders aren't looked for on another computer", made && t < 1500 && l.find("B\\ShaderFixes_DX12 isn't used: it leads to another computer") != std::string::npos &&
                                                                             l.find("B\\far isn't used: it leads to another computer") != std::string::npos, std::to_string(t) + " ms");
    RemoveDirectoryW((mods + L"\\B\\ShaderFixes_DX12").c_str());
    RemoveDirectoryW((mods + L"\\B\\far").c_str());
    RemoveDirectoryW((mods + L"\\B\\near").c_str());

    put(g_modsDir + L"\\d3dx.ini", "[Include]\ninclude_recursive = Mods\\\ninclude_recursive = ..\\else\n");
    m = loadMods();
    check("include_recursive stays in the mods folder", m->files == 2 && logText().find("include_recursive = ..\\else in d3dx.ini isn't read") != std::string::npos, std::to_string(m->files));
    put(g_modsDir + L"\\d3dx.ini", "[Include]\ninclude_recursive = .\n");
    check("the mods folder itself may be named", loadMods()->files >= 2);
    put(g_modsDir + L"\\d3dx.ini", "[Include]\ninclude_recursive = Mods\n");
}

// ---- a table of the game's that DirectX won't tell the end of
struct Mute : ID3D12DescriptorHeap {
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID, void **) override { return E_NOINTERFACE; }
    ULONG STDMETHODCALLTYPE AddRef() override { return 2; }
    ULONG STDMETHODCALLTYPE Release() override { return 1; }
    HRESULT STDMETHODCALLTYPE GetPrivateData(REFGUID, UINT *, void *) override { return E_FAIL; }
    HRESULT STDMETHODCALLTYPE SetPrivateData(REFGUID, UINT, const void *) override { return E_FAIL; }
    HRESULT STDMETHODCALLTYPE SetPrivateDataInterface(REFGUID, const IUnknown *) override { return E_OUTOFMEMORY; }
    HRESULT STDMETHODCALLTYPE SetName(LPCWSTR) override { return E_FAIL; }
    HRESULT STDMETHODCALLTYPE GetDevice(REFIID, void **) override { return E_FAIL; }
    D3D12_DESCRIPTOR_HEAP_DESC STDMETHODCALLTYPE GetDesc() override { return {}; }
    D3D12_CPU_DESCRIPTOR_HANDLE STDMETHODCALLTYPE GetCPUDescriptorHandleForHeapStart() override { return { 0x10000 }; }
    D3D12_GPU_DESCRIPTOR_HANDLE STDMETHODCALLTYPE GetGPUDescriptorHandleForHeapStart() override { return { 0x10000 }; }
};

static void tracking() {
    Mute m;
    Views *x = noteHeap(&m, 16, 32, nullptr);
    check("a table DirectX won't tell the end of isn't kept", !x && g_views.empty() && !viewsAt(0x10000));
    auto *rs = (ID3D12RootSignature *)0x1234;
    g_roots[rs] = new Root();
    g_deser = [](LPCVOID, SIZE_T, REFIID, void **) -> HRESULT { return E_FAIL; };
    noteRoot(rs, "x", 1);
    check("an unreadable root signature doesn't leave an older one's places", !rootOf(rs));
    check("the list of a new command list is made", &stOf((List *)0x5000) == &stOf((List *)0x5000));

    put(g_modsDir + L"\\Mods\\A\\a.ini", "[TextureOverrideA]\nhash = 0a1b2c3d\nmatch_first_index = 99999999999999\nmatch_index_count = many\nmatch_priority = 7 ; seven\nhandling = skip\n[KeyK]\nkey = F6\nrelease_delay = -50\n");
    auto l = loadMods();
    Section *s = l->byMesh.at(0x0a1b2c3d).at(0);
    std::string t = logText();
    check("numbers in a mod: too big or none at all is named", s->firstIndex == INT_MAX && s->indexCount == 0 && s->priority == 7 && l->keys.at(0)->releaseDelay == 0 &&
                                                                   t.find("is too big a number: match_first_index") != std::string::npos && t.find("isn't a number, so it counts as 0: match_index_count") != std::string::npos &&
                                                                   t.find("match_priority") == std::string::npos);
}

static void card() {
    ComPtr<ID3D12Device> dev;
    if (FAILED(D3D12CreateDevice(0, D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(&dev)))) {
        printf("      skipped: no graphics card\n");
        return;
    }
    check("DirectX still counts as the loader expects", holdTest(dev.Get()) && g_canHold);
    gpuStart(dev.Get());
    auto cube = [&](UINT layers, size_t bytes) {
        std::string b(148 + bytes, 0);
        auto u = [&](size_t o, UINT x) { memcpy(&b[o], &x, 4); };
        memcpy(&b[0], "DDS ", 4);
        u(4, 124); u(12, 64); u(16, 64); u(28, 1); u(76, 32); u(80, 4);
        memcpy(&b[84], "DX10", 4);
        u(128, 28); u(132, 3); u(136, 4); u(140, layers);
        put(g_modsDir + L"\\Mods\\A\\c.dds", b);
        put(g_modsDir + L"\\Mods\\A\\a.ini", "[ResourceC" + std::to_string(layers) + "]\nfilename = c.dds\n");
        static std::vector<std::shared_ptr<Mods>> keep;
        keep.push_back(loadMods());
        Resource *r = keep.back()->res.begin()->second.get();
        wantResource(r, keep.back());
        for (int i = 0; i < 1000 && r->state < 2; i++)
            Sleep(10);
        return r->state == 2;
    };
    const size_t side = 64 * 64 * 4;
    check("a picture with six sides loads", cube(1, 6 * side));
    check("one whose sides wrap around to two doesn't", !cube(0x2AAAAAAB, 6 * side));

    ComPtr<ID3D12Fence> f;
    dev->CreateFence(5, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&f));
    bool before = reached(f.Get(), 5) && !reached(f.Get(), 6);
    ComPtr<ID3D12Device5> d5;
    if (SUCCEEDED(dev.As(&d5))) {
        d5->RemoveDevice();
        check("a lost graphics card has finished nothing", before && f->GetCompletedValue() == ~0ull && !reached(f.Get(), 5));
    }
}

#pragma warning(disable : 4717)
static __declspec(noinline) int deeper(volatile int *x) {
    volatile int here[64];
    here[x[0] & 63] = x[0];
    return deeper(here) + here[1];
}

static void stack() {   // the last one: it switches the loader off
    std::atomic<int> after{ 0 };
    for (int i = 0; i < 2; i++) {
        inBackground([] { volatile int x[64] = {}; deeper(x); }, {}, "a stack that runs out");
        inBackground([&] { after++; });
    }
    for (int i = 0; i < 1000 && after < 2; i++)
        Sleep(10);
    check("a thread that runs out of stack twice goes on both times", after == 2 && g_off);
}

int wmain(int c, wchar_t **v) {
    if (c < 2)
        return 1;
    top = v[1];
    g_gameDir = top + L"\\game";
    g_modsDir = top + L"\\mods";
    folder(g_gameDir);
    folder(g_modsDir);
    folders();
    tracking();
    card();
    check("nothing went wrong in the loader", !g_off && logText().find("made a mistake") == std::string::npos);
    stack();
    finish();
}
