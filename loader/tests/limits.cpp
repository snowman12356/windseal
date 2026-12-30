// What a mod, or another program, may not do: reach files outside the mods folder, have the game write somewhere else, or keep it busy without an
// end. No game needed
// cl /EHa /O2 /MT /std:c++17 /utf-8 limits.cpp, every .cpp of ..\src but main.cpp, ..\minhook\src\*.c ..\minhook\src\hde\hde64.c d3dcompiler.lib d3d12.lib,
// then: limits <an empty folder>
#include "../src/engine.h"
#include "../src/hunt.h"
#include "check.h"
#pragma comment(lib, "user32")
#pragma comment(lib, "ole32")
#pragma comment(lib, "dxguid")
bool wholeShader(const std::vector<BYTE> &b);

static std::wstring top;

static void link(const std::wstring &at, const std::wstring &to) {   // a folder that leads somewhere else, which needs no special rights
    _wsystem((L"mklink /J \"" + at + L"\" \"" + to + L"\" >nul").c_str());
}

static std::string make(const std::wstring &rel) {   // "" when it was refused
    HANDLE h = makeOwn(g_gameDir, rel);
    if (h == INVALID_HANDLE_VALUE)
        return "";
    DWORD w;
    WriteFile(h, "new", 3, &w, 0);
    CloseHandle(h);
    return text(g_gameDir + L"\\" + rel);
}

static bool there(const std::wstring &f) { return GetFileAttributesW(f.c_str()) != INVALID_FILE_ATTRIBUTES; }

static std::unique_ptr<Mods> mod(const std::string &ini) {
    put(g_modsDir + L"\\Mods\\A\\a.ini", ini);
    return loadMods();
}

static bool compiles(const std::string &src, const wchar_t *name = L"s.hlsl", std::vector<BYTE> *code = nullptr) {
    static std::vector<std::shared_ptr<Mods>> keep;
    if (!src.empty())
        put(g_modsDir + L"\\Mods\\A\\" + name, src);
    keep.push_back(mod("[CustomShaderS]\nps = " + narrow(name) + "\n"));
    Shader *s = keep.back()->shaders.begin()->second.get();
    if (!s->state)
        wantShader(s, keep.back());
    for (int i = 0; i < 1000 && s->state < 2; i++)
        Sleep(10);
    if (code && s->state == 2)
        *code = s->gpu->ps;
    return s->state == 2;
}

struct Thing : IUnknown {   // told when what it's on is destroyed, as the loader is
    ULONG n = 1;
    ID3D12Resource *r;
    bool *refused;
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID i, void **o) override {
        *o = i == __uuidof(IUnknown) ? this : nullptr;
        return *o ? AddRef(), S_OK : E_NOINTERFACE;
    }
    ULONG STDMETHODCALLTYPE AddRef() override { return ++n; }
    ULONG STDMETHODCALLTYPE Release() override {
        if (--n)
            return n;
        ComPtr<ID3D12Resource> x;
        *refused = !hold(x, r) && !x;
        delete this;
        return 0;
    }
};

int wmain(int c, wchar_t **v) {
    if (c < 2)
        return 1;
    top = v[1];
    g_gameDir = top + L"\\game";
    g_modsDir = top + L"\\mods";
    for (auto &x : { g_gameDir, g_modsDir, g_modsDir + L"\\Mods", g_modsDir + L"\\Mods\\A", g_modsDir + L"\\Mods\\Shared", top + L"\\mods2", top + L"\\else", g_gameDir + L"\\sub" })
        CreateDirectoryW(x.c_str(), 0);
    put(g_modsDir + L"\\d3dx.ini", "[Include]\ninclude_recursive = Mods\n");

    // ---- which files a mod may name
    std::wstring a = g_modsDir + L"\\Mods\\A";
    check("a file beside it, and one of another mod", !modFile(a, L"t.dds").empty() && !modFile(a, L"tex/t.dds").empty() && !modFile(a, L"..\\Shared\\t.dds").empty() && !modFile(a, L".\\t.dds").empty());
    int in = 0;
    for (auto *x : { L"..\\..\\..\\secret.dds", L"..\\..\\..\\mods2\\t.dds", L"C:\\Windows\\win.ini", L"C:t.dds", L"t.dds:hidden", L"../../../secret.dds", L"tex\\..\\..\\..\\..\\secret.dds", L"" })
        in += !modFile(a, x).empty();
    check("nothing outside, however it's written", !in, std::to_string(in));
    std::wstring net = modFile(a, L"\\\\server\\share\\t.dds");
    check("another computer isn't asked", net.empty() || net.compare(0, a.size(), a) == 0, narrow(net));
    auto m = mod("[ResourceIn]\nfilename = ..\\Shared\\t.dds\n[ResourceOut]\nfilename = ..\\..\\..\\secret.dds\n[CustomShaderOut]\ncs = ..\\..\\..\\x.hlsl\n");
    check("a mod's own files are kept, and others left out", !m->res["mods\\a\\a.ini\\in"]->file.empty() && !m->res["mods\\a\\a.ini\\in"]->state && m->res["mods\\a\\a.ini\\out"]->file.empty() &&
                                                                m->res["mods\\a\\a.ini\\out"]->state == 3 && m->shaders["mods\\a\\a.ini\\out"]->state == 3);

    // ---- where the game writes
    check("a new file, and an old one again, shorter", make(L"sub\\a.txt") == "new" && (put(g_gameDir + L"\\sub\\a.txt", "much longer"), make(L"sub\\a.txt")) == "new");
    put(top + L"\\else\\a.txt", "precious");
    link(g_gameDir + L"\\led", top + L"\\else");
    check("not through a folder that leads elsewhere", there(g_gameDir + L"\\led\\a.txt") && make(L"led\\a.txt").empty() && text(top + L"\\else\\a.txt") == "precious");
    removeOwn(g_gameDir, L"led\\a.txt");
    check("nor is anything deleted there", there(top + L"\\else\\a.txt"));
    CreateHardLinkW((g_gameDir + L"\\sub\\hard.txt").c_str(), (top + L"\\else\\a.txt").c_str(), 0);
    check("nor into a file with a second name", there(g_gameDir + L"\\sub\\hard.txt") && make(L"sub\\hard.txt").empty() && text(top + L"\\else\\a.txt") == "precious");
    removeOwn(g_gameDir, L"sub\\a.txt");
    check("its own file is deleted", !there(g_gameDir + L"\\sub\\a.txt"));
    std::wstring real = g_gameDir;
    link(top + L"\\library", real);   // a game folder may itself be reached through a link
    g_gameDir = top + L"\\library";
    check("a game folder behind a link works", make(L"sub\\b.txt") == "new");
    g_gameDir = real;

    // ---- mods without an end
    auto quick = [](const char *what, const std::function<bool()> &f) {
        u64 t = GetTickCount64();
        bool ok = f();
        t = GetTickCount64() - t;
        check(what, ok && t < 5000 && !g_off, std::to_string(t) + " ms");
    };
    auto plus = [](int n) {
        std::string s = "1";
        for (int i = 0; i < n; i++)
            s += "+1";
        return s;
    };
    quick("a sum of 300,000 parts is refused, one of 900 works", [&] {
        auto x = mod("[Constants]\nglobal $a = 0\nglobal $b = 0\n$a = " + plus(300000) + "\n$b = " + plus(900) + "\n");
        return x->vars["mods\\a\\a.ini\\a"]->v == 0 && x->vars["mods\\a\\a.ini\\b"]->v == 901;
    });
    std::string loop = "[CommandListX]\n$a = $a + 1\npost $a = $a + 1\n";
    for (int i = 0; i < 20; i++)
        loop += "run = CommandListX\n";
    std::shared_ptr<Mods> x;
    quick("a list that runs itself 20 times, at the start", [&] {
        x = mod("[Constants]\nglobal $a = 0\nrun = CommandListX\n[Present]\nrun = CommandListX\n[CustomShaderS]\nrun = CustomShaderS\nrun = CustomShaderS\n" + loop);
        return x->vars["mods\\a\\a.ini\\a"]->v > 0;
    });
    quick("and in a picture", [&] {
        Run r;
        r.exec(x->present.at(0)->cmds, 0);
        return r.endless();
    });
    quick("a shader that runs itself", [&] {
        Run r;
        Shader *s = x->shaders.begin()->second.get();
        s->gpu = std::make_shared<GpuShader>();
        s->state = 2;
        r.shader(s, 0);
        return true;
    });
    quick("30,000 lists in a row", [&] {
        std::string s = "[Present]\nrun = CommandList0\n";
        for (int i = 0; i < 30000; i++)
            s += "[CommandList" + std::to_string(i) + "]\nrun = CommandList" + std::to_string(i + 1) + "\n";
        auto y = mod(s + "[CommandList30000]\npost handling = skip\n");
        return y->present.at(0)->post.size() == 1;   // the last one has something to do after the draw
    });
    quick("an .ini of 17 MB is left out", [&] { return mod(std::string(17 << 20, ';'))->files == 1; });

    // ---- shaders
    const std::string MAIN = "float4 main() : SV_Target { return X; }";
    put(g_modsDir + L"\\Mods\\Shared\\x.hlsli", "#include \"y.hlsli\"\n");
    put(g_modsDir + L"\\Mods\\Shared\\y.hlsli", "static const float4 X = 1;\n");
    std::vector<BYTE> one, two;
    check("#include of a file of another mod, which has one of its own", compiles("#include \"..\\Shared\\x.hlsli\"\n" + MAIN, L"s.hlsl", &one) && wholeShader(one));
    put(g_modsDir + L"\\Mods\\Shared\\y.hlsli", "static const float4 X = 0.25;\n");
    check("a change in that one counts", compiles("", L"s.hlsl", &two) && one != two);
    put(top + L"\\else\\z.hlsli", "static const float4 X = 1;\n");
    std::string out = narrow(top) + "\\else\\z.hlsli";
    check("not of one elsewhere on the PC", !compiles("#include \"" + out + "\"\n" + MAIN) && !compiles("#include \"..\\..\\..\\else\\z.hlsli\"\n" + MAIN));
    u64 t = GetTickCount64();
    check("nor on another computer, which isn't even asked", !compiles("#include \"\\\\192.0.2.1\\a\\z.hlsli\"\n" + MAIN) && GetTickCount64() - t < 1500, std::to_string(GetTickCount64() - t) + " ms");
    check("one that includes itself ends", !compiles("#include \"s.hlsl\"\n" + MAIN));
    // a ready-made one with the same time as its source, as 3DMigoto keeps them: nobody can see that it's another shader
    compiles("float4 main() : SV_Target { return 0.5; }", L"plain.hlsl", &two);
    put(g_modsDir + L"\\Mods\\A\\plain.ps_5_0.8000.bin", std::string(one.begin(), one.end()));
    HANDLE f = CreateFileW((g_modsDir + L"\\Mods\\A\\plain.ps_5_0.8000.bin").c_str(), FILE_WRITE_ATTRIBUTES, 0, 0, OPEN_EXISTING, 0, 0);
    u64 at = fileTime(g_modsDir + L"\\Mods\\A\\plain.hlsl");
    FILETIME ft = { (DWORD)at, (DWORD)(at >> 32) };
    SetFileTime(f, 0, 0, &ft);
    CloseHandle(f);
    one.clear();
    check("a ready-made shader of a mod isn't used", compiles("", L"plain.hlsl", &one) && one == two);
    WIN32_FIND_DATAW d;
    check("the finished ones are kept in the game folder", FindFirstFileW((g_gameDir + L"\\wwm_dx12\\shaders\\*.ps_5_0").c_str(), &d) != INVALID_HANDLE_VALUE);

    // ---- a thing of the game's that is being destroyed
    ComPtr<ID3D12Device> dev;
    if (SUCCEEDED(D3D12CreateDevice(0, D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(&dev)))) {
        D3D12_HEAP_PROPERTIES hp = { D3D12_HEAP_TYPE_DEFAULT };
        D3D12_RESOURCE_DESC rd = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, 4096, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
        ID3D12Resource *r = nullptr;
        dev->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_RESOURCE_STATE_COMMON, 0, IID_PPV_ARGS(&r));
        bool refused = false, alive;
        {
            ComPtr<ID3D12Resource> x_;
            alive = hold(x_, r) && x_.Get() == r;
        }
        auto *g = new Thing;
        g->r = r;
        g->refused = &refused;
        r->SetPrivateDataInterface(GUID{ 0x1c7a5201, 1, 2, { 3 } }, g);
        g->Release();
        r->Release();
        check("it can be held while it's alive, and not while it's destroyed", alive && refused);
    }
    std::string log = text(g_gameDir + L"\\windseal_loader.log");
    check("the log says what was left out, without a folder of this PC", log.find("a mod can only use files in the mods folder") != std::string::npos && log.find("never ends") != std::string::npos &&
                                                                             log.find(narrow(top)) == std::string::npos);
    check("nothing went wrong in the loader", !g_off && log.find("made a mistake") == std::string::npos);
    finish();
}
