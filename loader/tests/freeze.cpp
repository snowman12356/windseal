// Freeze frame, and IDs that are read back, with the real loader: every picture has a colour of its own, and is read back after it was shown. No game needed
// cl /EHsc /std:c++17 freeze.cpp /Fe:wwm.exe, put dxgi.dll and a wwm_dx12.ini with a mods_dir beside it, set WWMTOOL_TEST_MEMORY,
// then: wwm.exe --commandline-dx12-control=1
#include <windows.h>
#include <d3d12.h>
#include <d3dcompiler.h>
#include <dxgi1_4.h>
#include <wrl/client.h>
#include <stdio.h>
#include <set>
#include <string>
#pragma comment(lib, "d3d12")
#pragma comment(lib, "dxgi")
#pragma comment(lib, "d3dcompiler")
#pragma comment(lib, "user32")
using Microsoft::WRL::ComPtr;
static int bad;

static void check(const char *what, bool ok, int extra = 0) {
    printf("%s %s (%d)\n", ok ? "ok   " : "BREAK", what, extra);
    bad += !ok;
}

#define CK(x)                                                                                                                                                  \
    if (FAILED(x)) {                                                                                                                                           \
        printf("BREAK line %d\n", __LINE__);                                                                                                                   \
        ExitProcess(9);                                                                                                                                        \
    }

static ComPtr<ID3D12Device> d;
static ComPtr<ID3D12CommandQueue> q;
static ComPtr<ID3D12CommandAllocator> a;
static ComPtr<ID3D12GraphicsCommandList> l;
static ComPtr<ID3D12Fence> f;
static ComPtr<IDXGISwapChain3> sc;
static ComPtr<ID3D12DescriptorHeap> rh;
static ComPtr<ID3D12Resource> rb;
static UINT64 fv;
static UINT W = 640, H = 360, n;
static ComPtr<ID3D12RootSignature> rs;
static ComPtr<ID3D12PipelineState> ps;
static ComPtr<ID3D12Resource> ib, up, shared, up2;   // shared: the same mesh, uploaded in one go with other things around it
static bool inShared;
static bool mesh = true, seen;   // is the mesh drawn, and was it in the picture that was shown

static void go() {
    CK(l->Close());
    ID3D12CommandList *x = l.Get();
    q->ExecuteCommandLists(1, &x);
}

static void wait() {
    q->Signal(f.Get(), ++fv);
    while (f->GetCompletedValue() < fv)
        Sleep(0);
    a->Reset();
    l->Reset(a.Get(), 0);
}

static void bar(ID3D12Resource *r, D3D12_RESOURCE_STATES x, D3D12_RESOURCE_STATES y) {
    D3D12_RESOURCE_BARRIER b = {};
    b.Transition = { r, 0, x, y };
    l->ResourceBarrier(1, &b);
}

static void makeMesh() {   // a green square in the middle, with an index buffer the loader can know it by
    const char *src = "float4 V(uint i : SV_VertexID) : SV_Position { return float4((i & 1) - .5, (i >> 1) - .5, 0, 1); }"
                      "float4 P() : SV_Target { return float4(0, 1, 0, 1); }";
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
    g.RasterizerState.FillMode = D3D12_FILL_MODE_SOLID;
    g.RasterizerState.CullMode = D3D12_CULL_MODE_NONE;
    g.BlendState.RenderTarget[0].RenderTargetWriteMask = 15;
    g.PrimitiveTopologyType = D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE;
    g.NumRenderTargets = 1;
    g.RTVFormats[0] = DXGI_FORMAT_R8G8B8A8_UNORM;
    g.SampleDesc.Count = 1;
    CK(d->CreateGraphicsPipelineState(&g, IID_PPV_ARGS(&ps)));
    USHORT ix[18] = { 0, 1, 2, 2, 1, 3, 0, 1, 2, 2, 1, 3, 0, 1, 2, 2, 1, 3 };
    D3D12_HEAP_PROPERTIES hu = { D3D12_HEAP_TYPE_UPLOAD }, hd = { D3D12_HEAP_TYPE_DEFAULT };
    D3D12_RESOURCE_DESC b = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, sizeof ix, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    CK(d->CreateCommittedResource(&hu, D3D12_HEAP_FLAG_NONE, &b, D3D12_RESOURCE_STATE_GENERIC_READ, 0, IID_PPV_ARGS(&up)));
    CK(d->CreateCommittedResource(&hd, D3D12_HEAP_FLAG_NONE, &b, D3D12_RESOURCE_STATE_COMMON, 0, IID_PPV_ARGS(&ib)));
    void *z;
    CK(up->Map(0, 0, &z));
    memcpy(z, ix, sizeof ix);
    l->CopyBufferRegion(ib.Get(), 0, up.Get(), 0, sizeof ix);
    bar(ib.Get(), D3D12_RESOURCE_STATE_COPY_DEST, D3D12_RESOURCE_STATE_INDEX_BUFFER);
    b.Width = 4096;
    CK(d->CreateCommittedResource(&hu, D3D12_HEAP_FLAG_NONE, &b, D3D12_RESOURCE_STATE_GENERIC_READ, 0, IID_PPV_ARGS(&up2)));
    CK(d->CreateCommittedResource(&hd, D3D12_HEAP_FLAG_NONE, &b, D3D12_RESOURCE_STATE_COMMON, 0, IID_PPV_ARGS(&shared)));
    CK(up2->Map(0, 0, &z));
    memset(z, 7, 4096);
    memcpy((BYTE *)z + 1024, ix, sizeof ix);
    l->CopyBufferRegion(shared.Get(), 0, up2.Get(), 0, 4096);
    bar(shared.Get(), D3D12_RESOURCE_STATE_COPY_DEST, D3D12_RESOURCE_STATE_INDEX_BUFFER);
    go();
    wait();
}

static void drawMesh(D3D12_CPU_DESCRIPTOR_HANDLE at) {
    D3D12_VIEWPORT vp = { 0, 0, (float)W, (float)H, 0, 1 };
    D3D12_RECT r = { 0, 0, (LONG)W, (LONG)H };
    D3D12_INDEX_BUFFER_VIEW v = { inShared ? shared->GetGPUVirtualAddress() + 1024 : ib->GetGPUVirtualAddress(), 36, DXGI_FORMAT_R16_UINT };
    l->SetPipelineState(ps.Get());
    l->SetGraphicsRootSignature(rs.Get());
    l->RSSetViewports(1, &vp);
    l->RSSetScissorRects(1, &r);
    l->OMSetRenderTargets(1, &at, 0, 0);
    l->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    l->IASetIndexBuffer(&v);
    l->DrawIndexedInstanced(18, 1, 0, 0, 0);
}

static int frame(bool *whole = nullptr) {   // draws one, shows it, and says which one was really shown
    ComPtr<ID3D12Resource> b;
    n = n % 250 + 1;
    CK(sc->GetBuffer(sc->GetCurrentBackBufferIndex(), IID_PPV_ARGS(&b)));
    auto at = rh->GetCPUDescriptorHandleForHeapStart();
    d->CreateRenderTargetView(b.Get(), 0, at);
    float c[4] = { n / 255.f, 0, 0, 1 };
    bar(b.Get(), D3D12_RESOURCE_STATE_PRESENT, D3D12_RESOURCE_STATE_RENDER_TARGET);
    l->ClearRenderTargetView(at, c, 0, 0);
    if (mesh && ps)
        drawMesh(at);
    bar(b.Get(), D3D12_RESOURCE_STATE_RENDER_TARGET, D3D12_RESOURCE_STATE_PRESENT);
    go();
    CK(sc->Present(0, 0));
    wait();
    UINT pitch = (W * 4 + 255) & ~255u;
    D3D12_TEXTURE_COPY_LOCATION to = { rb.Get(), D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT }, from = { b.Get(), D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX };
    to.PlacedFootprint = { 0, { DXGI_FORMAT_R8G8B8A8_UNORM, W, H, 1, pitch } };
    bar(b.Get(), D3D12_RESOURCE_STATE_PRESENT, D3D12_RESOURCE_STATE_COPY_SOURCE);
    l->CopyTextureRegion(&to, 0, 0, 0, &from, 0);
    bar(b.Get(), D3D12_RESOURCE_STATE_COPY_SOURCE, D3D12_RESOURCE_STATE_PRESENT);
    go();
    wait();
    BYTE *z;
    CK(rb->Map(0, 0, (void **)&z));
    int r = z[0];
    seen = z[(SIZE_T)(H / 2) * pitch + (W / 2) * 4 + 1] == 255;
    if (whole)
        *whole = z[(SIZE_T)(H - 1) * pitch + (W - 1) * 4] == r;
    rb->Unmap(0, 0);
    Sleep(2);
    return r;
}

int main() {
    setvbuf(stdout, 0, _IONBF, 0);
    ComPtr<IDXGIFactory4> fa;
    CK(CreateDXGIFactory1(IID_PPV_ARGS(&fa)));
    CK(D3D12CreateDevice(0, D3D_FEATURE_LEVEL_12_0, IID_PPV_ARGS(&d)));
    D3D12_COMMAND_QUEUE_DESC qd = {};
    CK(d->CreateCommandQueue(&qd, IID_PPV_ARGS(&q)));
    CK(d->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&f)));
    CK(d->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&a)));
    CK(d->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, a.Get(), 0, IID_PPV_ARGS(&l)));
    D3D12_DESCRIPTOR_HEAP_DESC hd = { D3D12_DESCRIPTOR_HEAP_TYPE_RTV, 1 };
    CK(d->CreateDescriptorHeap(&hd, IID_PPV_ARGS(&rh)));
    D3D12_HEAP_PROPERTIES hp = { D3D12_HEAP_TYPE_READBACK };
    D3D12_RESOURCE_DESC rd = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, 1024 * 4 * 1024, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    CK(d->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_RESOURCE_STATE_COPY_DEST, 0, IID_PPV_ARGS(&rb)));
    WNDCLASSA wc = {};
    wc.lpfnWndProc = DefWindowProcA;
    wc.lpszClassName = "f";
    RegisterClassA(&wc);
    HWND w = CreateWindowA("f", "f", WS_OVERLAPPEDWINDOW, 0, 0, 256, 256, 0, 0, 0, 0);
    DXGI_SWAP_CHAIN_DESC1 sd = { W, H, DXGI_FORMAT_R8G8B8A8_UNORM, FALSE, { 1, 0 }, DXGI_USAGE_RENDER_TARGET_OUTPUT, 3, DXGI_SCALING_STRETCH,
                                 DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL };
    ComPtr<IDXGISwapChain1> s1;
    CK(fa->CreateSwapChainForHwnd(q.Get(), w, &sd, 0, 0, &s1));
    CK(s1.As(&sc));

    makeMesh();

    char name[128] = "";
    GetEnvironmentVariableA("WWMTOOL_TEST_MEMORY", name, 128);
    if (!*name) {
        puts("BREAK set WWMTOOL_TEST_MEMORY first");
        return 1;
    }
    HANDLE m = CreateFileMappingA(INVALID_HANDLE_VALUE, 0, PAGE_READWRITE, 0, 632 + 48 * 8192, name);
    volatile UINT *g = m ? (UINT *)MapViewOfFile(m, FILE_MAP_ALL_ACCESS, 0, 0, 0) : nullptr;
    if (!g)
        return 1;
    for (int i = 0; i < 300 && g[0] != 0x544E5548; i++)
        frame();
    check("the loader is there, and knows Freeze frame", g[0] == 0x544E5548 && g[1] >= 7, g[1]);
    auto beat = [&] { g[3] = GetTickCount(); };
    auto moving = [&](int k, bool alive) {
        int same = 0;
        for (int i = 0; i < k; i++) {
            if (alive)
                beat();
            same += frame() == (int)n;
        }
        return same;
    };
    auto still = [&](int k, int *what) {
        int same = 0;
        bool whole = false;
        beat();
        *what = frame();
        for (int i = 0; i < k; i++) {
            beat();
            same += frame(&whole) == *what && whole;
        }
        return same;
    };
    int c, was, k;
    auto first = [&]() -> volatile UINT * {
        for (int i = 0; i < 8192; i++)
            if (g[158 + i * 12] == 2)
                return g + 158 + i * 12;
        return nullptr;
    };
    inShared = true;
    beat();
    g[2] = 1;
    for (int i = 0; i < 200 && !first(); i++) {
        beat();
        frame();
    }
    UINT read = first() ? first()[1] : 0;
    check("a mesh uploaded together with other things is listed too", read != 0);
    g[2] = 0;
    for (int i = 0; i < 5; i++)
        frame();
    for (int i = 0; i < 8192 * 12; i++)
        g[158 + i] = 0;
    inShared = false;
    beat();
    g[2] = 1;
    for (int i = 0; i < 5; i++)
        frame();
    check("with the same ID as when it's uploaded by itself", first() && first()[1] == read, (int)read);
    k = moving(60, true);
    check("not frozen: every picture is its own", k == 60, k);
    g[144] = 1;
    k = still(400, &c);
    check("frozen: 400 times the same one, without a flash", k == 400, k);
    g[144] = 0;
    k = moving(60, true);
    check("unfrozen: it goes on at once", k == 60, k);
    was = c;
    g[144] = 1;
    k = still(60, &c);
    check("frozen again: a new picture, not the old one", k == 60 && c != was, k);
    // marked while frozen: it has to blink in the still picture
    HANDLE m2 = OpenFileMappingA(FILE_MAP_ALL_ACCESS, FALSE, (std::string(name) + "-hidden").c_str());
    volatile UINT *hid = m2 ? (UINT *)MapViewOfFile(m2, FILE_MAP_ALL_ACCESS, 0, 0, 0) : nullptr;
    check("the loader blinks in a frozen picture, and has its list of hidden things", g[1] >= 8 && hid, g[1]);
    if (!hid)
        return 1;
    volatile UINT *row = first();
    check("the loader lists the mesh", row != nullptr);
    if (!row)
        return 1;
    // shown for a while: how many different pictures with the mesh, how many without, how often it changed
    auto look = [&](int ms, int *with, int *without, int *turns, int *one) {
        std::set<int> a, b;
        int last = -1;
        *turns = 0;
        for (ULONGLONG t = GetTickCount64(); GetTickCount64() - t < (ULONGLONG)ms;) {
            beat();
            int x = frame();
            (seen ? a : b).insert(x);
            *turns += last >= 0 && last != (int)seen;
            last = seen;
            *one = x;
        }
        *with = (int)a.size();
        *without = (int)b.size();
    };
    int with, without, turns, one;
    row[11] |= 1;
    for (int i = 0; i < 30; i++) {
        beat();
        frame();
    }
    look(1500, &with, &without, &turns, &one);
    check("marked while frozen: one picture with it and one without, in turn", with == 1 && without == 1 && turns >= 3, turns);
    row[11] &= ~1u;
    beat();
    frame();
    look(700, &with, &without, &turns, &one);
    check("no longer marked: it stays, and stands still", with == 1 && without == 0, with * 10 + without);
    was = one;
    mesh = false;
    for (int i = 0; i < 40; i++) {
        beat();
        frame();
    }
    row[11] |= 1;
    look(700, &with, &without, &turns, &one);
    check("marked when it has left the screen: the picture stays as it was", with == 1 && without == 0 && one == was, one - was);
    mesh = true;
    row[11] &= ~1u;
    look(300, &with, &without, &turns, &one);
    hid[2] = row[1];
    hid[0] = 1;
    for (int i = 0; i < 30; i++) {
        beat();
        frame();
    }
    look(700, &with, &without, &turns, &one);
    check("hidden for now while frozen: one new picture, without it", with == 0 && without == 1 && one != was, with * 10 + without);
    hid[0] = 0;
    row[11] |= 1;
    g[144] = 0;
    for (int i = 0; i < 10; i++) {
        beat();
        frame();
    }
    g[144] = 1;
    for (int i = 0; i < 30; i++) {
        beat();
        frame();
    }
    look(1500, &with, &without, &turns, &one);
    check("marked first, frozen after: the same", with == 1 && without == 1 && turns >= 3, turns);
    W = 800;
    H = 450;
    CK(sc->ResizeBuffers(3, W, H, DXGI_FORMAT_UNKNOWN, 0));
    for (int i = 0; i < 30; i++) {
        beat();
        frame();
    }
    look(1500, &with, &without, &turns, &one);
    check("another window size while frozen", with == 1 && without == 1 && turns >= 3, turns);
    ULONGLONG t0 = GetTickCount64();
    // three in a row: the colours come round again, so a frozen picture can look like the newest one by chance
    int own = 0, chance = 0;
    while (own < 3 && GetTickCount64() - t0 < 6000)
        if (frame() == (int)n)
            own++;
        else {
            chance += own > 0;
            own = 0;
        }
    check("Windseal gone: it goes on by itself, in milliseconds", GetTickCount64() - t0 < 3000, (int)(GetTickCount64() - t0));
    printf("      a frozen picture had the newest one's colour %d times\n", chance);
    k = moving(60, false);
    check("and stays that way", k == 60, k);
    check("the graphics card is fine", d->GetDeviceRemovedReason() == S_OK);
    puts(bad ? "== broken" : "== all fine");
    fflush(stdout);
    TerminateProcess(GetCurrentProcess(), bad);
}
