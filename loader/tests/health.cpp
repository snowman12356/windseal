// What the log says when things go wrong: a fault while a mod draws, a hang, a lost graphics card, broken mod files, and that folders stay out of it.
// No game needed, no wwm.exe and no dxgi.dll: the loader's source is built into this program
// cl /EHa /O2 /Z7 /MT /std:c++17 /utf-8 health.cpp, every .cpp of ..\src but main.cpp, ..\minhook\src\*.c ..\minhook\src\hde\hde64.c d3dcompiler.lib d3d12.lib,
// then: health <an empty folder> fine | fault | hang | lost | picked | wild | export | lines. For picked and export, set WWMTOOL_TEST_MEMORY to a name of its own, starting with Local\Wwm
#include "../src/engine.h"
#include "../src/pulse.h"
#include "../src/hunt.h"
#include "../minhook/include/MinHook.h"
#include "check_gpu.h"

static HWND shownIn;
static std::string logText(const wchar_t *n = L"\\windseal_loader.log") { return text(g_gameDir + n); }

static ComPtr<IDXGISwapChain3> sc;
static ComPtr<ID3D12DescriptorHeap> rh;
static ComPtr<ID3D12RootSignature> rs;
static ComPtr<ID3D12PipelineState> ps;
static ComPtr<ID3D12Resource> ib, up;
static const UINT BYTES = 600;

static void make() {
    ComPtr<IDXGIFactory4> fa;
    CK(D3D12CreateDevice(0, D3D_FEATURE_LEVEL_11_0, IID_PPV_ARGS(&d)));
    installDevice(d.Get());
    CK(CreateDXGIFactory2(0, IID_PPV_ARGS(&fa)));
    makeQueue();
    HWND w = CreateWindowW(L"STATIC", L"health", WS_OVERLAPPEDWINDOW, 0, 0, 320, 200, 0, 0, 0, 0);
    shownIn = w;
    DXGI_SWAP_CHAIN_DESC1 s = { 320, 200, DXGI_FORMAT_R8G8B8A8_UNORM, FALSE, { 1, 0 }, DXGI_USAGE_RENDER_TARGET_OUTPUT, 2, DXGI_SCALING_STRETCH, DXGI_SWAP_EFFECT_FLIP_DISCARD };
    ComPtr<IDXGISwapChain1> c;
    CK(fa->CreateSwapChainForHwnd(q.Get(), w, &s, 0, 0, &c));
    CK(c.As(&sc));
    D3D12_DESCRIPTOR_HEAP_DESC h = { D3D12_DESCRIPTOR_HEAP_TYPE_RTV, 1 };
    CK(d->CreateDescriptorHeap(&h, IID_PPV_ARGS(&rh)));
    const char *src = "float4 V(uint i : SV_VertexID) : SV_Position { return float4(i & 1, i >> 1, 0, 1); } float4 P() : SV_Target { return 1; }";
    ComPtr<ID3DBlob> v, p, r, e;
    CK(D3DCompile(src, strlen(src), 0, 0, 0, "V", "vs_5_0", 0, 0, &v, &e));
    CK(D3DCompile(src, strlen(src), 0, 0, 0, "P", "ps_5_0", 0, 0, &p, &e));
    D3D12_ROOT_SIGNATURE_DESC rd = {};
    CK(D3D12SerializeRootSignature(&rd, D3D_ROOT_SIGNATURE_VERSION_1, &r, &e));
    CK(d->CreateRootSignature(0, r->GetBufferPointer(), r->GetBufferSize(), IID_PPV_ARGS(&rs)));
    D3D12_GRAPHICS_PIPELINE_STATE_DESC g = {};
    g.pRootSignature = rs.Get();
    g.VS = { v->GetBufferPointer(), v->GetBufferSize() };
    g.PS = { p->GetBufferPointer(), p->GetBufferSize() };
    g.SampleMask = ~0u;
    g.RasterizerState = { D3D12_FILL_MODE_SOLID, D3D12_CULL_MODE_NONE };
    g.BlendState.RenderTarget[0].RenderTargetWriteMask = 15;
    g.PrimitiveTopologyType = D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE;
    g.NumRenderTargets = 1;
    g.RTVFormats[0] = DXGI_FORMAT_R8G8B8A8_UNORM;
    g.SampleDesc.Count = 1;
    CK(d->CreateGraphicsPipelineState(&g, IID_PPV_ARGS(&ps)));
    D3D12_HEAP_PROPERTIES hd = { D3D12_HEAP_TYPE_DEFAULT }, hu = { D3D12_HEAP_TYPE_UPLOAD };
    D3D12_RESOURCE_DESC b = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, BYTES, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    CK(d->CreateCommittedResource(&hd, D3D12_HEAP_FLAG_NONE, &b, D3D12_RESOURCE_STATE_COMMON, 0, IID_PPV_ARGS(&ib)));
    CK(d->CreateCommittedResource(&hu, D3D12_HEAP_FLAG_NONE, &b, D3D12_RESOURCE_STATE_GENERIC_READ, 0, IID_PPV_ARGS(&up)));
    USHORT *m;
    CK(up->Map(0, 0, (void **)&m));
    for (UINT i = 0; i < BYTES / 2; i++)
        m[i] = i % 3;
    l->CopyBufferRegion(ib.Get(), 0, up.Get(), 0, BYTES);
    run();
}

static ComPtr<ID3D12Resource> rb;

static HRESULT picture(UINT *seen = nullptr) {   // seen: a pixel of what was really shown
    ComPtr<ID3D12Resource> bb;
    CK(sc->GetBuffer(sc->GetCurrentBackBufferIndex(), IID_PPV_ARGS(&bb)));
    auto rt = rh->GetCPUDescriptorHandleForHeapStart();
    d->CreateRenderTargetView(bb.Get(), 0, rt);
    barrier(l.Get(), bb.Get(), D3D12_RESOURCE_STATE_PRESENT, D3D12_RESOURCE_STATE_RENDER_TARGET);
    l->OMSetRenderTargets(1, &rt, 0, 0);
    float black[4] = {};
    l->ClearRenderTargetView(rt, black, 0, 0);
    D3D12_VIEWPORT vp = { 0, 0, 320, 200, 0, 1 };
    D3D12_RECT all = { 0, 0, 320, 200 };
    l->RSSetViewports(1, &vp);
    l->RSSetScissorRects(1, &all);
    l->SetGraphicsRootSignature(rs.Get());
    l->SetPipelineState(ps.Get());
    D3D12_INDEX_BUFFER_VIEW v = { ib->GetGPUVirtualAddress(), BYTES, DXGI_FORMAT_R16_UINT };
    l->IASetIndexBuffer(&v);
    l->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    l->DrawIndexedInstanced(BYTES / 2, 1, 0, 0, 0);
    barrier(l.Get(), bb.Get(), D3D12_RESOURCE_STATE_RENDER_TARGET, D3D12_RESOURCE_STATE_PRESENT);
    run();
    HRESULT h = sc->Present(0, 0);
    if (seen) {
        if (!rb) {
            D3D12_HEAP_PROPERTIES hb = { D3D12_HEAP_TYPE_READBACK };
            D3D12_RESOURCE_DESC b = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, 1280 * 200, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
            CK(d->CreateCommittedResource(&hb, D3D12_HEAP_FLAG_NONE, &b, D3D12_RESOURCE_STATE_COPY_DEST, 0, IID_PPV_ARGS(&rb)));
        }
        D3D12_TEXTURE_COPY_LOCATION to = { rb.Get(), D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT }, from = { bb.Get(), D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX };
        to.PlacedFootprint = { 0, { DXGI_FORMAT_R8G8B8A8_UNORM, 320, 200, 1, 1280 } };
        barrier(l.Get(), bb.Get(), D3D12_RESOURCE_STATE_PRESENT, D3D12_RESOURCE_STATE_COPY_SOURCE);
        l->CopyTextureRegion(&to, 0, 0, 0, &from, 0);
        barrier(l.Get(), bb.Get(), D3D12_RESOURCE_STATE_COPY_SOURCE, D3D12_RESOURCE_STATE_PRESENT);
        run();
        BYTE *z;
        CK(rb->Map(0, 0, (void **)&z));
        *seen = *(UINT *)(z + 80 * 1280 + 200 * 4) & 0xFFFFFF;
        rb->Unmap(0, 0);
    }
    return h;
}

static void pictures(DWORD ms) {
    for (u64 t = GetTickCount64(); GetTickCount64() - t < ms; Sleep(15))
        picture();
}

int wmain(int c, wchar_t **v) {
    if (c < 3)
        return 1;
    std::wstring how = v[2];
    g_gameDir = std::wstring(v[1]) + L"\\Jane Doe\\game";
    g_modsDir = fullPath(std::wstring(v[1]) + L"\\Jane Doe\\her mods");
    for (auto &x : { std::wstring(v[1]) + L"\\Jane Doe", g_gameDir, g_modsDir, g_modsDir + L"\\Mods" })
        CreateDirectoryW(x.c_str(), 0);
    USHORT m[BYTES / 2];
    for (UINT i = 0; i < BYTES / 2; i++)
        m[i] = i % 3;
    UINT k[6] = { BYTES, 1, 2, 0, 0, 2 }, id = crc32c(crc32c(0, m, BYTES), k, sizeof k);
    char h[20];
    sprintf_s(h, "%08x", id);
    put(g_modsDir + L"\\d3dx.ini", "[Include]\ninclude_recursive = Mods\n");
    put(g_modsDir + L"\\Mods\\a.ini", std::string("[TextureOverrideCoat]\nhash = ") + h + "\nps-t0 = ResourceGone\n$nothing = 1\ndrawindexed = auto\nhandling = skip\n"
                                          "[TextureOverrideFar]\nhash = 12345678\nhandling = skip\n[ResourceGone]\nfilename = gone.dds\n[ResourceBad]\nfilename = a.ini\n");
    if (how == L"export") {
        wchar_t n[128];
        if (GetEnvironmentVariableW(L"WWMTOOL_TEST_MEMORY", n, 100))
            CreateEventW(0, 0, 0, (std::wstring(n) + L"-hidden").c_str());
    }
    if (how == L"wild") {   // numbers no graphics card can do anything with
        put(g_modsDir + L"\\Mods\\c.hlsl", "[numthreads(1, 1, 1)] void main() {}");
        put(g_modsDir + L"\\Mods\\wild.ini", std::string("[Constants]\nglobal $big = 0\nglobal $none = 0\n[TextureOverrideWild]\nhash = ") + h +
                                                "\n$big = 1 / 0\n$none = $big - $big\ndrawindexed = 4000000000, 0, 0\ndrawindexed = $big, $big, $big\ndrawindexed = $none, $none, $none\n"
                                                "drawindexed = -5, -5, -5\ndrawindexedinstanced = 300, 4000000000, 0, -900000000000, $big\ndraw = $big, 0\ndrawinstanced = 3, $big, $none, -1\npost run = CommandListOn\n[KeyLoop]\nkey = F6\nrun = CommandListOn\n"
                                                "[PresentA]\nrun = CustomShaderC\n[PresentB]\nrun = CommandListOn\n[CustomShaderC]\ncs = c.hlsl\ndispatch = 1000000000, 1, 1\ndispatch = 4, 1, 1\ndispatch = $big, $none, -1\n"
                                                "[CommandListOn]\nrun = CommandListOn\nrun = CommandListOn\nrun = CommandListOn\nrun = CommandListOn\n");
    }
    if (how == L"wild") {
        CreateDirectoryW((g_modsDir + L"\\ShaderFixes_DX12").c_str(), 0);
        put(g_modsDir + L"\\ShaderFixes_DX12\\0123456789abcdef-vs.dxil", "this isn't a shader, though it's more than 32 bytes long");
        put(g_modsDir + L"\\ShaderFixes_DX12\\hello-vs.dxil", "x");
    }
    if (how == L"lines") {   // all yellow, and then a line across it that takes the green away
        put(g_modsDir + L"\\Mods\\all.hlsl", "#ifdef VERTEX_SHADER\nfloat4 main(uint i : SV_VertexID) : SV_Position { return float4(i == 1 ? 3 : -1, i == 2 ? 3 : -1, 0, 1); }\n#else\nfloat4 main() : SV_Target { return float4(1, 1, 0, 1); }\n#endif\n");
        put(g_modsDir + L"\\Mods\\line.hlsl", "#ifdef VERTEX_SHADER\nfloat4 main(uint i : SV_VertexID) : SV_Position { return float4(i ? 1 : -1, 0.195, 0, 1); }\n#else\nfloat4 main() : SV_Target { return float4(0, 1, 0, 1); }\n#endif\n");
        put(g_modsDir + L"\\Mods\\lines.ini", "[PresentL]\nrun = CustomShaderAll\nrun = CustomShaderLine\n[CustomShaderAll]\nvs = all.hlsl\nps = all.hlsl\ndraw = 3, 0\n"
                                             "[CustomShaderLine]\nvs = line.hlsl\nps = line.hlsl\ntopology = line_list\nblend = REV_SUBTRACT ONE ONE\ndraw = 2, 0\n"
                                             "[PresentO]\nrun = CustomShaderOdd\n[CustomShaderOdd]\nvs = all.hlsl\nps = all.hlsl\ntopology = circles\nblend = MIX ONE ONE\ndraw = 0, 0\n");
    }
    put(g_gameDir + L"\\windseal_loader.log", "the one before\n");
    MH_Initialize();
    {
        Own own;
        installFactory();
    }
    watch();
    make();
    if (how == L"fault") {
        pictures(1500);
        {   // a mod that draws with a list that isn't there
            Wr w(g_ml);
            Cmd x = {};
            x.k = Cmd::RunList;
            g_mods->byMesh[id].at(0)->cmds.insert(g_mods->byMesh[id].at(0)->cmds.begin(), std::move(x));
        }
        pictures(1500);
    } else if (how == L"picked") {   // the mod draws the mesh itself here, and the game's own is left out
        auto look = [&](int k) {   // the last picture, and whether they were all the same
            UINT p = 0, was = 0;
            bool same = true;
            for (int i = 0; i < k; i++) {
                g_h->appTick = GetTickCount();
                picture(&p);
                same &= i < k / 2 + 1 || p == was;
                was = p;
                Sleep(8);
            }
            return same ? p : 0xBAD;
        };
        pictures(1500);
        if (!g_h) {
            puts("BREAK the shared memory isn't there");
            ExitProcess(9);
        }
        g_h->on = 1;
        g_h->look = 1;
        UINT plain = look(60);
        HuntRow *w = nullptr;
        for (auto &x : g_h->row)
            if (x.used == 2 && x.ib == id)
                w = &x;
        check("the mesh is listed, though a mod draws it", w && plain != 0xBAD);
        if (w) {
            auto set = [&](UINT f) { w->flag = f; };
            const UINT PINK = 0x800AFF, YELLOW = 0x00CCFF;
            auto near_ = [](UINT a, UINT b) { return abs((int)(a & 255) - (int)(b & 255)) < 4 && abs((int)(a >> 8 & 255) - (int)(b >> 8 & 255)) < 4 && abs((int)(a >> 16) - (int)(b >> 16)) < 4; };
            auto say_ = [](const char *s, UINT p) { printf("      %s %06x\n", s, p); };
            set(9);
            UINT p = look(80);
            say_("picked", p);
            check("what the mod draws is pink", near_(p, PINK));
            g_h->freeze = 1;
            p = look(80);
            check("frozen: pink, and steady", near_(p, PINK));
            set(1);
            p = look(80);
            say_("yellow, frozen", p);
            check("another colour while frozen: a new still picture", near_(p, YELLOW));
            set(0);
            p = look(80);
            say_("let go, frozen", p);
            check("let go while frozen: as it was, not left in colour", p == plain);
            g_h->freeze = 0;
            p = look(40);
            check("unfrozen: as it was", p == plain);
            g_h->look = 0;
            set(1);
            g_h->freeze = 1;
            look(30);
            int a = 0, b = 0;
            for (int i = 0; i < 160; i++) {
                g_h->appTick = GetTickCount();
                picture(&p);
                p == plain ? a++ : b++;
                Sleep(8);
            }
            check("without colours it still blinks, also frozen", a > 20 && b > 20);
        }
        g_h->on = 0;
        g_h->freeze = 0;
    } else if (how == L"export") {
        pictures(1500);
        if (!g_h) {
            puts("BREAK the shared memory isn't there");
            ExitProcess(9);
        }
        std::wstring own = g_gameDir + L"\\wwm_dx12\\export", else_ = std::wstring(v[1]) + L"\\else";
        CreateDirectoryW(else_.c_str(), 0);
        auto there = [](const std::wstring &f) { return GetFileAttributesW(f.c_str()) != INVALID_FILE_ATTRIBUTES; };
        auto ask = [&](UINT what) {   // as a program that wants it saved somewhere else
            wcscpy_s(g_h->expDir, else_.c_str());
            g_h->expIb = what;
            UINT q = ++g_h->expSeq;
            u64 t = GetTickCount64();
            while (g_h->expDone != q && GetTickCount64() - t < 15000) {
                g_h->appTick = GetTickCount();
                picture();
                Sleep(8);
            }
            return GetTickCount64() - t;
        };
        // another program holds the name of the list of hidden things as something else
        check("without that list, only hiding is off", g_h->noHide == 1 && !g_hidden);
        // a reload counts as done once the mods were read, and that takes a picture
        UINT q = ++g_h->reloadSeq;
        Sleep(600);
        bool early = g_h->reloadDone == q;
        pictures(300);
        check("a reload is answered after it, not before", !early && g_h->reloadDone == q);
        check("the loader says where it saves", g_h->version >= 11 && own == (const wchar_t *)g_h->expDir);
        g_h->appTick = GetTickCount();
        g_h->on = 1;
        ask(ASK_WHO);
        check("it's saved there, and not where someone else wants it", there(own + L"\\who.bin") && !there(else_ + L"\\who.bin"));
        put(own + L"\\old.wwmmesh", "x");
        put(own + L"\\mine.txt", "x");
        u64 ms = ask(ASK_WHO);
        check("who is where is told every 2 seconds at most", ms > 1200, std::to_string(ms) + " ms");
        check("what the last one left is gone, and nothing else", !there(own + L"\\old.wwmmesh") && there(own + L"\\mine.txt"));
        DeleteFileW((own + L"\\mine.txt").c_str());
        DeleteFileW((own + L"\\who.bin").c_str());
        RemoveDirectoryW(own.c_str());
        put(else_ + L"\\who.bin", "precious");
        _wsystem((L"mklink /J \"" + own + L"\" \"" + else_ + L"\" >nul").c_str());
        ask(ASK_WHO);
        check("a folder that leads elsewhere isn't written in", there(own + L"\\who.bin") && text(else_ + L"\\who.bin") == "precious");
        g_h->on = 0;
    } else if (how == L"lines") {
        UINT p = 0;
        for (int i = 0; i < 100 && p != 0x0000FF; i++) {   // the shaders are made in the background
            pictures(50);
            picture(&p);
        }
        char q[20];
        sprintf_s(q, "%06x", p);
        check("a line is drawn as a line, and its blend takes away instead of adding", p == 0x0000FF, q);
    } else if (how == L"wild") {
        g_keyDown = [](int k) { return k == VK_F6; };
        g_inFront = [] { return shownIn; };
        pictures(12000);
    } else if (how == L"hang") {
        pictures(1500);
        Sleep(12500);
        pictures(2500);
    } else if (how == L"lost") {
        pictures(1500);
        ComPtr<ID3D12Device5> d5;
        CK(d.As(&d5));
        d5->RemoveDevice();
        sc->Present(0, 0);
        Sleep(2500);
    } else
        pictures(12000);
    std::string t = logText();
    auto has = [&](const char *s) { return t.find(s) != std::string::npos; };
    check("the log of the start before is kept", logText(L"\\windseal_loader.1.log") == "the one before\n");
    check("nobody's name or folder is in it", !has("Jane") && !has("her mods") && !has(":\\"));
    check("no function was asked for and left off", !has("isn't followed, though"));
    check("a missing file is named, with the reason", has("! [") && has("Windows error 2") && has("<mods>\\Mods\\gone.dds"));
    if (how == L"fault") {
        check("a fault says where", has("! the loader made a mistake (c0000005") && has("! where: ") && has("reading from address"));
        check("and at what", has("! while: section") && has("[TextureOverrideCoat]") && has("drawing with a mod mesh") && has(h));
        check("and how it got there", has("! called from: "));
        check("the game goes on, without mods", SUCCEEDED(picture()) && g_off);
    } else if (how == L"wild") {
        check("the graphics card is fine", d->GetDeviceRemovedReason() == S_OK && SUCCEEDED(picture()));
        check("a shader that wants too much is named", has("[CustomShaderC] wants 1000000000 x 1 x 1 groups"));
        check("a list that never ends is named, and off", has("! [PresentB] never ends"));
        check("also one that a key runs", has("! [CommandListOn] never ends") && t.find("[CommandListOn] never ends") == t.rfind("[CommandListOn] never ends"));
        check("and one after the draw", has("[TextureOverrideWild] never ends after the draw"));
        check("a replacement shader that can't be used is named", has("0123456789abcdef-vs.dxil isn't used: it isn't a finished") && has("hello-vs.dxil isn't used: its name"));
        check("nothing went wrong in the loader", !has("made a mistake") && !g_off);
    } else if (how == L"lines") {
        check("a kind of line or blend that isn't known is named", has("topology = circles isn't known") && has("blend = mix one one isn't known"));
        check("nothing went wrong in the loader", !has("made a mistake") && !g_off);
    } else if (how == L"export") {
        check("nothing went wrong in the loader", !has("made a mistake") && !g_off);
    } else if (how == L"hang") {
        check("a hang is noticed, and isn't blamed on the loader", has("no new picture for 10 s. The loader isn't in the way"));
        check("and that it's over", has("pictures go on, after"));
    } else if (how == L"lost") {
        check("a lost graphics card is named", has("! the graphics card was lost: 887a00"));
        check("also by the picture that failed", has("! showing a picture failed: 887a00"));
    } else {
        check("the graphics card and driver are there", has("graphics card: "));
        check("how it's running", has("running 10 s: ") && !has(": 0 pictures a second") && has("drawn by mods") && has("follows "));
        check("which part of a mod never showed", has("1 not drawn yet"));
        check("nothing went wrong", !has("made a mistake") && !g_off);
    }
    finish();
}
