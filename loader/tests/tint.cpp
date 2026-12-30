// What's picked turns yellow or pink: drawn into the same seven targets as the real game's people (its log, 2026-12-30), then every one is read back.
// No game needed, no wwm.exe and no dxgi.dll: the loader's source is built into this program.
// dxc -T vs_6_0 -E V -Fo tint_vs.bin and -T ps_6_0 -E P -Fo tint_ps.bin on tint.hlsl, then build like health.cpp. Run: tint <an empty folder> <the folder of the two>
#include "../src/engine.cpp"
#include <d3dcompiler.h>
#include <stdio.h>
#pragma comment(lib, "d3d12")
#pragma comment(lib, "dxgi")
#pragma comment(lib, "d3dcompiler")
#pragma comment(lib, "user32")
#pragma comment(lib, "ole32")
#pragma comment(lib, "dxguid")
static int bad;

static void check(const std::string &what, bool ok, const std::string &extra = "") {
    printf("%s %s%s\n", ok ? "ok   " : "BREAK", what.c_str(), extra.empty() ? "" : ("  [" + extra + "]").c_str());
    bad += !ok;
}

#define CK(x)                                                                                                                                                  \
    if (FAILED(x)) {                                                                                                                                           \
        printf("BREAK line %d\n", __LINE__);                                                                                                                   \
        ExitProcess(9);                                                                                                                                        \
    }

static const UINT W = 64, H = 64;
static ComPtr<ID3D12Device> d;
static ComPtr<ID3D12CommandQueue> q;
static ComPtr<ID3D12CommandAllocator> a;
static ComPtr<ID3D12GraphicsCommandList> l;
static ComPtr<ID3D12Fence> f;
static ComPtr<ID3D12DescriptorHeap> rh, dh;
static const UINT T = 7, COLOUR = 4;   // the fifth is the one with the colour
static ComPtr<ID3D12Resource> rt[T], ds, rb, ib, vb;
static UINT64 fv;
static const DXGI_FORMAT FMT[T] = { DXGI_FORMAT_R16G16B16A16_FLOAT, DXGI_FORMAT_R16G16B16A16_FLOAT, DXGI_FORMAT_R8G8B8A8_UNORM, DXGI_FORMAT_R8G8B8A8_UNORM, DXGI_FORMAT_R8G8B8A8_UNORM_SRGB,
                                   DXGI_FORMAT_R32_FLOAT, DXGI_FORMAT_R16G16_FLOAT };

static void run() {
    CK(l->Close());
    ID3D12CommandList *x = l.Get();
    q->ExecuteCommandLists(1, &x);
    q->Signal(f.Get(), ++fv);
    while (f->GetCompletedValue() < fv)
        Sleep(0);
    a->Reset();
    l->Reset(a.Get(), 0);
}

static ComPtr<ID3D12Resource> buffer(const void *p, UINT n) {
    ComPtr<ID3D12Resource> r;
    D3D12_HEAP_PROPERTIES h = { D3D12_HEAP_TYPE_UPLOAD };
    D3D12_RESOURCE_DESC b = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, n, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    CK(d->CreateCommittedResource(&h, D3D12_HEAP_FLAG_NONE, &b, D3D12_RESOURCE_STATE_GENERIC_READ, 0, IID_PPV_ARGS(&r)));
    void *z;
    CK(r->Map(0, 0, &z));
    memcpy(z, p, n);
    return r;
}

static std::vector<BYTE> file(const std::wstring &n) {
    std::vector<BYTE> b;
    if (!readFile(n, b))
        printf("BREAK can't read %ls\n", n.c_str());
    return b;
}

// half of the square has a hole in it, as hair and cloth do; a wall stands in front of its upper quarter
static ComPtr<ID3D12PipelineState> pipeline(const std::vector<BYTE> &v, const std::vector<BYTE> &p, ID3D12RootSignature *rs, UINT targets, int only = 0, bool glass = false) {
    D3D12_INPUT_ELEMENT_DESC il[] = { { "POSITION", 0, DXGI_FORMAT_R32G32B32_FLOAT, 0, 0, D3D12_INPUT_CLASSIFICATION_PER_VERTEX_DATA, 0 } };
    D3D12_GRAPHICS_PIPELINE_STATE_DESC g = {};
    g.pRootSignature = rs;
    g.VS = { v.data(), v.size() };
    g.PS = { p.data(), p.size() };
    g.InputLayout = { il, 1 };
    g.SampleMask = ~0u;
    g.RasterizerState = { D3D12_FILL_MODE_SOLID, D3D12_CULL_MODE_NONE };
    for (auto &b : g.BlendState.RenderTarget)
        b.RenderTargetWriteMask = 15;
    g.DepthStencilState.DepthEnable = TRUE;
    g.DepthStencilState.DepthWriteMask = D3D12_DEPTH_WRITE_MASK_ALL;
    g.DepthStencilState.DepthFunc = D3D12_COMPARISON_FUNC_GREATER;
    g.PrimitiveTopologyType = D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE;
    g.NumRenderTargets = targets;
    for (UINT i = 0; i < targets; i++)
        g.RTVFormats[i] = targets == 1 ? FMT[only] : FMT[i];
    if (glass) {   // with all seven: a part that glows, which blends in the first and is solid all the same
        g.BlendState.IndependentBlendEnable = TRUE;
        if (targets == 1)
            g.DepthStencilState.DepthWriteMask = D3D12_DEPTH_WRITE_MASK_ZERO;
        auto &b = g.BlendState.RenderTarget[0];
        b.BlendEnable = TRUE;
        b.SrcBlend = b.SrcBlendAlpha = b.DestBlend = b.DestBlendAlpha = D3D12_BLEND_ONE;
        b.BlendOp = b.BlendOpAlpha = D3D12_BLEND_OP_ADD;
    }
    g.DSVFormat = DXGI_FORMAT_D32_FLOAT_S8X24_UINT;
    g.SampleDesc.Count = 1;
    ComPtr<ID3D12PipelineState> s;
    CK(d->CreateGraphicsPipelineState(&g, IID_PPV_ARGS(&s)));
    return s;
}

struct Shot {
    float c[T][4];
};

static float half_(USHORT x) { int e = x >> 10 & 31; float k = (x & 1023) / 1024.f; return (x & 0x8000 ? -1 : 1) * (e ? ldexpf(1 + k, e - 15) : ldexpf(k, -14)); }

static Shot at(UINT x, UINT y) {
    Shot s = {};
    BYTE *z;
    CK(rb->Map(0, 0, (void **)&z));
    for (UINT i = 0; i < T; i++) {
        BYTE *p = z + i * 512 * H + y * 512;
        if (FMT[i] == DXGI_FORMAT_R16G16B16A16_FLOAT || FMT[i] == DXGI_FORMAT_R16G16_FLOAT) {
            int n = FMT[i] == DXGI_FORMAT_R16G16_FLOAT ? 2 : 4;
            for (int k = 0; k < n; k++)
                s.c[i][k] = half_(((USHORT *)p)[x * n + k]);
        } else if (FMT[i] == DXGI_FORMAT_R32_FLOAT)
            s.c[i][0] = ((float *)p)[x];
        else
            for (int k = 0; k < 4; k++)
                s.c[i][k] = p[x * 4 + k] / 255.f;
    }
    rb->Unmap(0, 0);
    return s;
}

static std::string text(const float *c) {
    char b[60];
    sprintf_s(b, "%.2f %.2f %.2f", c[0], c[1], c[2]);
    return b;
}

static bool is(const float *c, float r, float g, float b) { return fabsf(c[0] - r) < .03f && fabsf(c[1] - g) < .03f && fabsf(c[2] - b) < .03f; }

static ID3D12PipelineState *use;
static ID3D12RootSignature *sig;
static UINT many = T, only = 0, count = 120;

static void picture() {
    D3D12_CPU_DESCRIPTOR_HANDLE h[T], z = dh->GetCPUDescriptorHandleForHeapStart();
    UINT inc = d->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_RTV);
    for (UINT i = 0; i < T; i++) {
        h[i] = { rh->GetCPUDescriptorHandleForHeapStart().ptr + i * inc };
        float c[4] = {};
        l->ClearRenderTargetView(h[i], c, 0, 0);
    }
    l->ClearDepthStencilView(z, D3D12_CLEAR_FLAG_DEPTH, 0, 0, 0, 0);
    D3D12_RECT wall = { 0, 0, (LONG)W, (LONG)H / 4 };
    l->ClearDepthStencilView(z, D3D12_CLEAR_FLAG_DEPTH, 1, 0, 1, &wall);
    l->OMSetRenderTargets(many, many == 1 ? &h[only] : h, FALSE, &z);
    D3D12_VIEWPORT vp = { 0, 0, (float)W, (float)H, 0, 1 };
    D3D12_RECT r = { 0, 0, (LONG)W, (LONG)H };
    l->RSSetViewports(1, &vp);
    l->RSSetScissorRects(1, &r);
    l->SetPipelineState(use);
    l->SetGraphicsRootSignature(sig);
    D3D12_INDEX_BUFFER_VIEW iv = { ib->GetGPUVirtualAddress(), 240, DXGI_FORMAT_R16_UINT };
    D3D12_VERTEX_BUFFER_VIEW vv = { vb->GetGPUVirtualAddress(), 48, 12 };
    l->IASetIndexBuffer(&iv);
    l->IASetVertexBuffers(0, 1, &vv);
    l->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    l->DrawIndexedInstanced(count, 1, 0, 0, 0);
    for (UINT i = 0; i < T; i++) {
        barrier(l.Get(), rt[i].Get(), D3D12_RESOURCE_STATE_RENDER_TARGET, D3D12_RESOURCE_STATE_COPY_SOURCE);
        D3D12_TEXTURE_COPY_LOCATION to = { rb.Get(), D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT }, from = { rt[i].Get(), D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX };
        to.PlacedFootprint = { i * 512ull * H, { FMT[i], W, H, 1, 512 } };
        l->CopyTextureRegion(&to, 0, 0, 0, &from, 0);
        barrier(l.Get(), rt[i].Get(), D3D12_RESOURCE_STATE_COPY_SOURCE, D3D12_RESOURCE_STATE_RENDER_TARGET);
    }
    run();
    g_now++;
}

int wmain(int c, wchar_t **v) {
    if (c < 3)
        return 1;
    g_gameDir = v[1];
    g_modsDir = std::wstring(v[1]) + L"\\none";
    ComPtr<ID3D12Debug> dbg;
    bool debug = SUCCEEDED(D3D12GetDebugInterface(IID_PPV_ARGS(&dbg)));
    if (debug)
        dbg->EnableDebugLayer();
    MH_Initialize();
    {
        Own own;
        installFactory();
    }
    CK(D3D12CreateDevice(0, D3D_FEATURE_LEVEL_12_0, IID_PPV_ARGS(&d)));
    installDevice(d.Get());
    g_dev = d.Get();   // the game's window does this, long before anything can be picked
    D3D12_COMMAND_QUEUE_DESC qd = {};
    CK(d->CreateCommandQueue(&qd, IID_PPV_ARGS(&q)));
    CK(d->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&a)));
    CK(d->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, a.Get(), 0, IID_PPV_ARGS(&l)));
    CK(d->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&f)));
    D3D12_DESCRIPTOR_HEAP_DESC hr = { D3D12_DESCRIPTOR_HEAP_TYPE_RTV, T }, hz = { D3D12_DESCRIPTOR_HEAP_TYPE_DSV, 1 };
    CK(d->CreateDescriptorHeap(&hr, IID_PPV_ARGS(&rh)));
    CK(d->CreateDescriptorHeap(&hz, IID_PPV_ARGS(&dh)));
    D3D12_HEAP_PROPERTIES hd = { D3D12_HEAP_TYPE_DEFAULT }, hb = { D3D12_HEAP_TYPE_READBACK };
    for (UINT i = 0; i <= T; i++) {
        D3D12_RESOURCE_DESC t = { D3D12_RESOURCE_DIMENSION_TEXTURE2D, 0, W, H, 1, 1, i < T ? FMT[i] : DXGI_FORMAT_D32_FLOAT_S8X24_UINT, { 1, 0 }, D3D12_TEXTURE_LAYOUT_UNKNOWN,
                                  i < T ? D3D12_RESOURCE_FLAG_ALLOW_RENDER_TARGET : D3D12_RESOURCE_FLAG_ALLOW_DEPTH_STENCIL };
        CK(d->CreateCommittedResource(&hd, D3D12_HEAP_FLAG_NONE, &t, i < T ? D3D12_RESOURCE_STATE_RENDER_TARGET : D3D12_RESOURCE_STATE_DEPTH_WRITE, 0, __uuidof(ID3D12Resource), (void **)(i < T ? rt[i] : ds).GetAddressOf()));
        if (i < T)
            d->CreateRenderTargetView(rt[i].Get(), 0, { rh->GetCPUDescriptorHandleForHeapStart().ptr + i * d->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_RTV) });
        else
            d->CreateDepthStencilView(ds.Get(), 0, dh->GetCPUDescriptorHandleForHeapStart());
    }
    D3D12_RESOURCE_DESC b = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, T * 512 * H, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    CK(d->CreateCommittedResource(&hb, D3D12_HEAP_FLAG_NONE, &b, D3D12_RESOURCE_STATE_COPY_DEST, 0, IID_PPV_ARGS(&rb)));
    static const UINT N = 120;
    USHORT ix[N];
    for (UINT i = 0; i < N; i++)
        ix[i] = "\0\1\2\2\1\3"[i % 6];
    float vx[12] = { -1, -1, .5f, 1, -1, .5f, -1, 1, .5f, 1, 1, .5f };
    auto up = buffer(ix, sizeof ix);   // as games do: uploaded, then copied to the graphics card
    D3D12_RESOURCE_DESC bi = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, sizeof ix, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    CK(d->CreateCommittedResource(&hd, D3D12_HEAP_FLAG_NONE, &bi, D3D12_RESOURCE_STATE_COMMON, 0, IID_PPV_ARGS(&ib)));
    l->CopyBufferRegion(ib.Get(), 0, up.Get(), 0, sizeof ix);
    run();
    vb = buffer(vx, sizeof vx);
    ComPtr<ID3DBlob> r, e;
    D3D12_ROOT_SIGNATURE_DESC rd = {};
    rd.Flags = D3D12_ROOT_SIGNATURE_FLAG_ALLOW_INPUT_ASSEMBLER_INPUT_LAYOUT;
    CK(D3D12SerializeRootSignature(&rd, D3D_ROOT_SIGNATURE_VERSION_1, &r, &e));
    ComPtr<ID3D12RootSignature> rs;
    CK(d->CreateRootSignature(0, r->GetBufferPointer(), r->GetBufferSize(), IID_PPV_ARGS(&rs)));
    sig = rs.Get();

    static Hunt hunt = {};
    g_h = &hunt;
    hunt.on = 1;
    std::wstring from = v[2];
    auto src = file(from + L"\\tint.hlsl");
    auto old = [&](const char *entry, const char *kind) {
        ComPtr<ID3DBlob> x;
        CK(D3DCompile(src.data(), src.size(), 0, 0, 0, entry, kind, 0, 0, &x, &e));
        return std::vector<BYTE>((BYTE *)x->GetBufferPointer(), (BYTE *)x->GetBufferPointer() + x->GetBufferSize());
    };
    auto row = [&]() -> HuntRow * {
        for (auto &x : hunt.row)
            if (x.used == 2 && x.vs == pipeOf(use)->vs && x.ps == pipeOf(use)->ps)
                return &x;
        return nullptr;
    };
    auto settle = [&](int k = 60) {
        for (int i = 0; i < k; i++) {
            hunt.appTick = GetTickCount();
            picture();
            Sleep(3);
        }
    };
    for (int dxil = 0; dxil < 2; dxil++) {
        std::string kind = dxil ? "DXIL: " : "DXBC: ";
        auto pso = dxil ? pipeline(file(from + L"\\tint_vs.bin"), file(from + L"\\tint_ps.bin"), sig, T) : pipeline(old("V", "vs_5_0"), old("P", "ps_5_0"), sig, T);
        use = pso.Get();
        settle(80);   // the index buffer is read back for its ID
        HuntRow *w = row();
        check(kind + "the mesh is listed", w != nullptr);
        if (!w)
            continue;
        Shot plain = at(16, 40);
        check(kind + "as the game draws it", is(plain.c[0], .2f, .1f, .3f) && is(plain.c[1], .5f, -.25f, .75f) && is(plain.c[6], .1f, -.2f, 0), text(plain.c[COLOUR]));
        hunt.look = 1;
        w->flag = 1;
        settle();
        Shot y = at(16, 40);
        check(kind + "picked: yellow", y.c[COLOUR][0] > .98f && fabsf(y.c[COLOUR][1] - .906f) < .02f && y.c[COLOUR][2] < .02f, text(y.c[COLOUR]));
        bool rest = y.c[COLOUR][3] == plain.c[COLOUR][3];
        for (UINT i = 0; i < T; i++)
            rest &= i == COLOUR || !memcmp(y.c[i], plain.c[i], 16);
        check(kind + "everything else in the seven stays, also the fourth part of the colour", rest);
        check(kind + "a hole in it stays a hole", is(at(48, 40).c[COLOUR], 0, 0, 0));
        check(kind + "what's behind a wall isn't shown", is(at(16, 4).c[COLOUR], 0, 0, 0));
        int same = 0;
        for (int i = 0; i < 100; i++) {
            hunt.appTick = GetTickCount();
            picture();
            same += is(at(16, 40).c[COLOUR], 1, .906f, 0);
            Sleep(8);
        }
        check(kind + "it's steady, no blinking", same == 100, std::to_string(same));
        w->flag = 9;
        settle();
        check(kind + "changed by a mod: pink", is(at(16, 40).c[COLOUR], 1, .22f, .735f), text(at(16, 40).c[COLOUR]));
        const float more[4][3] = { { .05f, 1, .1f }, { 1, .35f, 0 }, { .05f, .35f, 1 }, { .55f, .1f, 1 } };
        int right = 0;
        for (UINT i = 0; i < 6; i++) {
            w->flag = 1 | (i + 2) << 3;
            settle(40);
            const float *m = more[std::min(i, 3u)];   // numbers that have no colour get the last one
            auto srgb = [](float x) { return x <= .0031308f ? x * 12.92f : 1.055f * powf(x, 1 / 2.4f) - .055f; };
            right += is(at(16, 40).c[COLOUR], srgb(m[0]), srgb(m[1]), srgb(m[2]));
        }
        check(kind + "green, orange, blue, purple, and numbers past them", right == 6, std::to_string(right));
        w->flag = 0;
        settle(5);
        check(kind + "let go: as it was", !memcmp(at(16, 40).c, plain.c, sizeof plain.c));
        hunt.look = 0;
        w->flag = 1;
        int out = 0, in = 0;
        for (int i = 0; i < 150; i++) {
            hunt.appTick = GetTickCount();
            picture();
            is(at(16, 40).c[1], 0, 0, 0) ? out++ : in++;
            Sleep(8);
        }
        check(kind + "an older Windseal, that knows no colours: it blinks", out > 20 && in > 20, std::to_string(out) + " " + std::to_string(in));
        w->flag = 1;
        hunt.look = 1;
        g_show = 2;
        settle(5);
        check(kind + "while Freeze frame wants it without: as it was", !memcmp(at(16, 40).c, plain.c, sizeof plain.c));
        g_show = 0;
        w->flag = 0;
    }
    // straight into the light, as effects are: what's there is tinted, however bright it is
    many = 1;
    auto lit = pipeline(old("V", "vs_5_0"), old("L", "ps_5_0"), sig, 1, 0);
    use = lit.Get();
    count = 6;   // each of its triangles once, as in a real mesh: light on light adds up
    settle(10);
    HuntRow *w = row();
    Shot before = at(16, 40);
    if (w)
        w->flag = 1;
    settle();
    Shot after = at(16, 40);
    check("into light: yellow, and brighter than it was", w && before.c[0][0] > 49 && fabsf(after.c[0][0] - 3 * (1 + before.c[0][0])) < 1 && fabsf(after.c[0][1] - 2.4f * (1 + before.c[0][1])) < 1 && after.c[0][2] < .01f,
          text(before.c[0]) + " > " + text(after.c[0]));
    if (w)
        w->flag = 0;
    // a part that glows
    many = T;
    count = 120;
    auto glows = pipeline(old("V", "vs_5_0"), old("P", "ps_5_0"), sig, T, 0, true);
    use = glows.Get();
    for (auto &x : hunt.row)
        x.flag = 0;
    settle(10);
    if (HuntRow *k = [&]() -> HuntRow * {
            for (auto &x : hunt.row)
                if (x.used == 2 && x.vs == pipeOf(use)->vs && x.ps == pipeOf(use)->ps)
                    return &x;
            return nullptr;
        }())
        k->flag = 1;
    settle();
    check("a part that glows is yellow too", is(at(16, 40).c[COLOUR], 1, .906f, 0), text(at(16, 40).c[COLOUR]));
    many = 1;
    // where no colour can go it has to blink, unless the mesh shows one elsewhere. See-through light is tinted, not added up
    auto speed = pipeline(old("V", "vs_5_0"), old("S", "ps_5_0"), sig, 1, 6), glass = pipeline(old("V", "vs_5_0"), old("L", "ps_5_0"), sig, 1, 0, true);
    for (int k = 0; k < 2; k++) {
        only = k ? 0 : 6;
        use = k ? glass.Get() : speed.Get();
        for (auto &x : hunt.row)
            x.flag = 0;
        settle(10);
        for (auto &x : hunt.row)
            if (x.used == 2 && x.vs == pipeOf(use)->vs && x.ps == pipeOf(use)->ps)
                x.flag = 1;
        settle(10);
        int out = 0, in = 0;
        for (int i = 0; i < 150; i++) {
            hunt.appTick = GetTickCount();
            picture();
            fabsf(at(16, 40).c[only][0]) < .01f ? out++ : in++;
            Sleep(8);
        }
        if (!k) {
            check("its shadow, speed and the like go on, now that the mesh shows a colour", !out, std::to_string(out));
            g_shows.clear();
            out = in = 0;
            for (int i = 0; i < 150; i++) {
                hunt.appTick = GetTickCount();
                picture();
                fabsf(at(16, 40).c[only][0]) < .01f ? out++ : in++;
                Sleep(8);
            }
            check("nowhere at all to put a colour: it blinks", out > 20 && in > 20, std::to_string(out) + " " + std::to_string(in));
        } else {
            auto c = at(16, 40).c[0];
            check("see-through light: yellow and steady, 20 layers deep, and not brighter", !out && c[0] > 49 && c[0] < 1001 && c[1] > .25f * c[0] && c[1] < c[0] && c[2] < .01f, text(c));
        }
    }
    // the overlay's keys, with a keyboard and a window in front that are made up
    static bool held[256];
    static HWND asked;
    g_keyDown = [](int k) { return held[k]; };
    HWND mine = CreateWindowW(L"STATIC", L"game", 0, 0, 0, 9, 9, 0, 0, 0, 0);
    static HWND infront;
    infront = mine;
    g_inFront = [] { return infront; };
    g_toFront = [](HWND h) -> BOOL { asked = h; return TRUE; };
    auto press = [&](int k) {
        held[k] = true;
        for (int i = 0; i < 5; i++)
            overlayKeys();
        held[k] = false;
        overlayKeys();
    };
    press(VK_INSERT);
    check("without Windseal no key is watched", !hunt.pressed[0]);
    hunt.app = GetCurrentProcessId();
    hunt.key[0] = VK_INSERT;
    hunt.key[1] = VK_CAPITAL;
    press(VK_INSERT);
    press(VK_INSERT);
    press('W');
    check("two presses are two, however long they're held, and other keys don't count", hunt.pressed[0] == 2 && !hunt.pressed[1], std::to_string(hunt.pressed[0]));
    held[VK_CAPITAL] = true;
    overlayKeys();
    bool down = hunt.down == 2 && hunt.pressed[1] == 1;
    held[VK_CAPITAL] = false;
    overlayKeys();
    check("holding the other one, and letting go", down && !hunt.down);
    infront = GetDesktopWindow();
    press(VK_INSERT);
    check("in another program they're left alone", hunt.pressed[0] == 2);
    hunt.front = (LONG)(LONG_PTR)mine;
    overlayKeys();
    check("nor is anything brought to the front there", !asked && !hunt.front);
    infront = mine;
    hunt.front = (LONG)(LONG_PTR)GetDesktopWindow();
    overlayKeys();
    check("another program's window isn't either", !asked);
    hunt.front = (LONG)(LONG_PTR)mine;
    overlayKeys();
    overlayKeys();
    check("Windseal's is, once", asked == mine && !hunt.front);
    std::vector<BYTE> t;
    readFile(g_gameDir + L"\\windseal_loader.log", t);
    std::string log(t.begin(), t.end());
    check("the log says which targets", log.find("targets of format 10 10 28 28 29 41 34, depth 20 test 5 written; written: number 5") != std::string::npos);
    check("nothing went wrong in the loader", log.find("made a mistake") == std::string::npos && !g_off);
    ComPtr<ID3D12InfoQueue> iq;
    if (debug && SUCCEEDED(d.As(&iq))) {
        UINT64 n = iq->GetNumStoredMessages(), errors = 0;
        for (UINT64 i = 0; i < n; i++) {
            SIZE_T len = 0;
            iq->GetMessage(i, 0, &len);
            std::vector<BYTE> m(len);
            auto *x = (D3D12_MESSAGE *)m.data();
            iq->GetMessage(i, x, &len);
            if (x->Severity <= D3D12_MESSAGE_SEVERITY_ERROR && errors++ < 3)
                printf("      %s\n", x->pDescription);
        }
        check("DirectX has no complaint", !errors, std::to_string(errors));
    } else
        puts("      DirectX's own checks aren't installed on this PC, so they didn't run");
    printf("%s\n", bad ? "BROKEN" : "== all fine");
    fflush(stdout);
    ExitProcess(bad);
}
