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
bool dataOf(const Resource &r, std::vector<BYTE> &b, std::string &why);

static std::wstring top;

static void link(const std::wstring &at, const std::wstring &to) {   // a folder that leads somewhere else, which needs no special rights
    _wsystem((L"mklink /J \"" + at + L"\" \"" + to + L"\" >nul").c_str());
}

#include <winioctl.h>
static bool linkFar(const std::wstring &at, const std::wstring &to) {   // as mklink /J, which refuses another computer
    CreateDirectoryW(at.c_str(), 0);
    HANDLE h = CreateFileW(at.c_str(), GENERIC_WRITE, 0, 0, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS, 0);
    USHORT n = (USHORT)(to.size() * 2);
    std::vector<BYTE> b(16 + n + 4);
    *(UINT *)&b[0] = IO_REPARSE_TAG_MOUNT_POINT;
    *(USHORT *)&b[4] = 8 + n + 4;
    *(USHORT *)&b[10] = n;
    *(USHORT *)&b[12] = n + 2;
    memcpy(&b[16], to.data(), n);
    DWORD got;
    bool ok = DeviceIoControl(h, FSCTL_SET_REPARSE_POINT, b.data(), (DWORD)b.size(), 0, 0, &got, 0) != 0;
    CloseHandle(h);
    return ok;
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

    // ---- links in a mod: the player's own lead anywhere on this PC, but never to another computer
    put(top + L"\\else\\t.dds", "x");
    link(a + L"\\near", top + L"\\else");
    check("a link to a folder of this PC works", modFile(a, L"near\\t.dds") == a + L"\\near\\t.dds");
    bool afar = linkFar(a + L"\\far", L"\\??\\UNC\\192.0.2.1\\share");
    u64 asked = GetTickCount64();
    check("one to another computer doesn't", afar && modFile(a, L"far\\t.dds").empty() && modFile(a, L"far\\deep\\t.dds").empty(), afar ? "" : "the link couldn't be made");
    linkFar(a + L"\\two", L"\\??\\" + a + L"\\far");   // mklink would ask that computer
    check("nor one that leads there by another", there(a + L"\\two") && modFile(a, L"two\\t.dds").empty());
    link(a + L"\\round", a + L"\\round2");
    link(a + L"\\round2", a + L"\\round");
    check("links in a circle end", !there(a + L"\\round") || modFile(a, L"round\\t.dds").empty());
    mod("");
    check("its mods aren't looked for there, and that computer isn't asked", text(g_gameDir + L"\\windseal_loader.log").find("far isn't read: it leads to another computer") != std::string::npos && GetTickCount64() - asked < 1500,
          std::to_string(GetTickCount64() - asked) + " ms");
    for (auto *x : { L"\\far", L"\\two", L"\\near", L"\\round", L"\\round2" })
        RemoveDirectoryW((a + x).c_str());

    // ---- what can't be done is said, and what's asked for anyway isn't
    mod("[TextureOverrideA]\nhash = 0a1b2c3d\nmatch_first_vertex = 5\nfilter_index = 3\nstereomode = 1\nchecktextureoverride = ib\nhandling = skip\n[CustomShaderU]\nhs = u.hlsl\ngs = null\no0 = ResourceX\n"
        "topology = triangle_strip\n[CustomShaderV]\no0 = set_viewport bb\ndepth_enable = false\nfill = solid\n[KeyK]\nkey = F6\ntransition = 300\ndelay = 0\nsmart = true\n[PresetP]\n$x = 1\n");
    std::string said = text(g_gameDir + L"\\windseal_loader.log");
    int told = 0;
    for (auto *x : { "left out: match_first_vertex = 5", "left out: filter_index = 3", "left out: hs = u.hlsl", "left out: o0 = ResourceX", "left out: transition = 300", "left out: PresetP" })
        told += said.find(x) != std::string::npos;
    check("settings that can't be done are named", told == 6, std::to_string(told));
    check("and nothing else is", said.find("stereomode") == said.npos && said.find("checktexture") == said.npos && said.find("gs = null") == said.npos && said.find("set_viewport") == said.npos && said.find("depth_enable") == said.npos &&
                                     said.find("delay") == said.npos && said.find("smart") == said.npos && said.find("fill") == said.npos);

    put(g_modsDir + L"\\d3dx.ini", "[Include]\ninclude_recursive = Mods\ninclude_recursive = Gone\n");
    mod("");
    check("a folder that isn't there is named", text(g_gameDir + L"\\windseal_loader.log").find("the folder Gone can't be read") != std::string::npos);
    put(g_modsDir + L"\\d3dx.ini", "[Include]\ninclude_recursive = Mods\n");

    // ---- numbers written in the .ini
    auto data = [&](const char *format, const char *numbers, UINT array = 0, UINT stride = 0) {
        Resource r;
        r.format = format;
        r.data = numbers;
        r.arraySize = array;
        r.stride = stride;
        std::vector<BYTE> b;
        std::string why, hex;
        if (!dataOf(r, b, why))
            return "no: " + why;
        for (BYTE x : b) {
            char q[4];
            sprintf_s(q, "%02x", x);
            hex += q;
        }
        return hex;
    };
    check("data: floats, with or without commas", data("r32_float", "1.0 2, -0.5") == "0000803f00000040000000bf", data("r32_float", "1.0 2, -0.5"));
    check("data: smaller kinds", data("dxgi_format_r16_float", "1") == "003c" && data("r8g8b8a8_unorm", "1 0 0.5 2") == "ff0080ff" && data("r8g8b8a8_snorm", "-1 1 0 0") == "817f0000" &&
                                     data("r16_uint", "1 010 0x10") == "01000a001000" && data("r32_sint", "-1") == "ffffffff");
    check("data: the rest of the array is 0, and a half element is filled up", data("r32_uint", "7", 3) == "070000000000000000000000" && data("r32g32_uint", "7") == "0700000000000000");
    check("data: letters", data("r8_uint", "\"Hi, 1\"") == "48692c2031");
    check("data: what can't be read is refused, with the reason", data("", "1").find("no: its data needs a format") == 0 && data("r32_float", "1 two").find("no: its data isn't all numbers") == 0 &&
                                                                     data("r32_uint", "1.5").find("no: its format takes whole") == 0 && data("r32_float", "\"a\"").find("no: letters") == 0);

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
    // a: the mod's own index buffer, or 0 for the game's. How often it's drawn, of 100,000 times
    auto again = [](int kind, UINT count, UINT indices, UINT a) {
        St st;
        st.ib = { 0, indices * 2, DXGI_FORMAT_R16_UINT };
        Caller k = {};
        k.k = (decltype(k.k))kind;
        k.count = count;
        k.inst = 1;
        Run r;
        r.s = &st;
        r.c = &k;
        if (a) {
            r.ib = std::make_shared<GpuRes>();
            r.ib->fmt = DXGI_FORMAT_R16_UINT;
            r.ib->size = a * 2;
        }
        int n = 0;
        for (int i = 0; i < 100000; i++)
            n += r.again();
        return n;
    };
    quick("the game's own draw is repeated, but not without an end", [&] {
        return again(Caller::Indexed, 1000000, 1000000, 0) == 68 && again(Caller::Indirect, 0, 1000000, 0) == 68 && again(Caller::Plain, 1000000, 0, 0) == 68 && again(Caller::Indexed, 1u << 30, 1u << 30, 0) == 1;
    });
    // 0.22 counted every indirect one as a million points: of a body in 28 pieces only 17 were drawn (real game, 2026-12-30)
    quick("a body in dozens of pieces is drawn whole, whatever way the game draws it", [&] {
        int least = 1 << 30;
        for (int kind : { Caller::Indexed, Caller::Indirect })
            for (UINT piece : { 300u, 50000u, 200000u })
                least = std::min(least, again(kind, 300000, 300000, piece));
        return least >= 300;
    });
    quick("the whole index buffer is no way around it", [&] {
        UINT count = 500000000, inst = 4;
        Run r;
        r.sane(count, inst);
        return (u64)count * inst <= 1u << 24;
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

        // ---- pictures with a head that makes no sense. depth, layers, bytes of pixels
        gpuStart(dev.Get());
        auto loads = [&](UINT dim, UINT depth, UINT layers, UINT mips, size_t bytes) {
            std::string b(148 + bytes, 'x');
            auto u = [&](size_t o, UINT x_) { memcpy(&b[o], &x_, 4); };
            memset(&b[0], 0, 148);
            memcpy(&b[0], "DDS ", 4);
            u(4, 124); u(12, 64); u(16, 64); u(24, depth); u(28, mips); u(76, 32); u(80, 4);
            memcpy(&b[84], "DX10", 4);
            u(128, 28); u(132, dim); u(140, layers);
            put(g_modsDir + L"\\Mods\\A\\v.dds", b);
            static std::vector<std::shared_ptr<Mods>> keep;
            keep.push_back(mod("[ResourceV" + std::to_string(keep.size()) + "]\nfilename = v.dds\n"));
            Resource *r_ = keep.back()->res.begin()->second.get();
            wantResource(r_, keep.back());
            for (int i = 0; i < 1000 && r_->state < 2; i++)
                Sleep(10);
            return r_->state == 2;
        };
        const size_t one_ = 64 * 64 * 4;
        check("a flat picture, one with layers and a deep one load", loads(3, 0, 1, 1, one_) && loads(3, 0, 3, 1, 3 * one_) && loads(4, 4, 1, 1, 4 * one_));
        check("a deep one with layers doesn't", !loads(4, 4, 2, 1, 8 * one_) && !loads(4, 4, 8, 3, 32 * one_));
        check("nor one deeper than there can be", !loads(4, 0x10001, 1, 1, one_) && !loads(4, 0xffffffff, 1, 1, one_));
        check("nor one that's a byte short", !loads(3, 0, 1, 1, one_ - 1) && !loads(4, 4, 1, 1, 4 * one_ - 1) && !loads(3, 0, 0xffffffff, 1, one_));
    }
    std::string log = text(g_gameDir + L"\\windseal_loader.log");
    check("the log says what was left out, without a folder of this PC", log.find("a mod can only use files in the mods folder") != std::string::npos && log.find("never ends") != std::string::npos &&
                                                                             log.find(narrow(top)) == std::string::npos);
    check("nothing went wrong in the loader", !g_off && log.find("made a mistake") == std::string::npos);
    finish();
}
