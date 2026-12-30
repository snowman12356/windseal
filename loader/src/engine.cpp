// Windseal loader: follows the game's DirectX 12 calls and draws mods. GPL-3.0-or-later.
//
// The game keeps every texture in one table of about 835,000 entries. A mod's draw needs a changed copy of a small part
// of it, and a list can only use one table at a time, so the game's table is made a little bigger and the copies go in
// the extra room at its end. Such a table can't be read back, so a second one in normal memory gets the same writes.
#include "engine.h"
#include "pulse.h"
#include "hunt.h"

// ==== once a frame ====
struct Slot {
    ComPtr<ID3D12CommandAllocator> a;
    ComPtr<ID3D12GraphicsCommandList> l;
    ComPtr<ID3D12Resource> up;
    BYTE *map = nullptr;
    u64 frame = 0;
};

static Slot g_slot[6];
static ComPtr<ID3D12DescriptorHeap> g_rtv;
static UINT g_iniPitch;
static u64 g_t0;

static bool startEngine(ID3D12CommandQueue *q) {
    ComPtr<ID3D12Device> d;
    if (!works("start: the device of the game", q->GetDevice(IID_PPV_ARGS(&d))) || !gpuStart(d.Get()))
        return false;
    if (!works("start: a fence", d->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&g_done))))
        return false;
    D3D12_DESCRIPTOR_HEAP_DESC h = { D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV, 256 * 512, D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE },
                               rh = { D3D12_DESCRIPTOR_HEAP_TYPE_RTV, 8 };
    if (!works("start: the table for custom shaders", d->CreateDescriptorHeap(&h, IID_PPV_ARGS(&g_mineHeap))) ||
        !works("start: the table for the screen", d->CreateDescriptorHeap(&rh, IID_PPV_ARGS(&g_rtv))))
        return false;
    g_mine.init(g_mineHeap->GetCPUDescriptorHandleForHeapStart(), g_mineHeap->GetGPUDescriptorHandleForHeapStart(), g_inc, h.NumDescriptors);
    D3D12_HEAP_PROPERTIES hp = { D3D12_HEAP_TYPE_DEFAULT }, hu = { D3D12_HEAP_TYPE_UPLOAD };
    D3D12_RESOURCE_DESC t = { D3D12_RESOURCE_DIMENSION_TEXTURE1D, 0, _countof(g_ini), 1, 1, 1, DXGI_FORMAT_R32G32B32A32_FLOAT, { 1, 0 } },
                        b = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, sizeof g_ini + 512, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    g_iniPitch = (sizeof g_ini + 255) & ~255u;
    if (!works("start: the picture with the mods' numbers",
               d->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &t, D3D12_RESOURCE_STATE_COMMON, 0, IID_PPV_ARGS(&g_iniTex))))
        return false;
    g_iniSrv = cpuSlot();
    d->CreateShaderResourceView(g_iniTex.Get(), 0, g_iniSrv);
    for (auto &s : g_slot)
        if (!works("start: a command allocator", d->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&s.a))) ||
            !works("start: a command list", d->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, s.a.Get(), 0, IID_PPV_ARGS(&s.l))) ||
            !works("start: closing a command list", s.l->Close()) ||
            !works("start: upload memory", d->CreateCommittedResource(&hu, D3D12_HEAP_FLAG_NONE, &b, D3D12_RESOURCE_STATE_GENERIC_READ, 0, IID_PPV_ARGS(&s.up))) ||
            !works("start: opening upload memory", s.up->Map(0, 0, (void **)&s.map)))
            return false;
    if (!holdTest(d.Get()))
        warn("this DirectX counts who holds a thing in another way: finding and exporting miss meshes and pictures");
    huntStart();
    g_beat.up = true;
    say("ready");
    return true;
}

static u64 s_saveAt;   // when to write down the settings a key changed, 0 = nothing changed

static void saySize(const DXGI_SWAP_CHAIN_DESC &sd) {
    static UINT size[3];
    if (size[0] != sd.BufferDesc.Width || size[1] != sd.BufferDesc.Height || size[2] != (UINT)sd.BufferDesc.Format) {
        size[0] = sd.BufferDesc.Width;
        size[1] = sd.BufferDesc.Height;
        size[2] = sd.BufferDesc.Format;
        say("picture of %u x %u, format %u, %u buffers, %s", size[0], size[1], size[2], sd.BufferCount, sd.Windowed ? "in a window" : "full screen");
    }
}

// all mods from their files again. The one place where the game may have to stand still for a moment
static void readMods() {
    Stage now(g_beat.stage, "reading the mods");
    Doing doing("reading the mods");
    u64 t = GetTickCount64();
    const UINT asked = g_reloadAsked;   // one that's asked for from here on gets a reading of its own
    if (s_saveAt) {   // a key was pressed just now: that has to be in the file before it's read again
        Wr w(g_ml);
        saveUser(*g_mods);
    }
    auto m = std::shared_ptr<Mods>(loadMods().release());
    Wr w(g_ml);
    if (g_mods)
        g_old.push_back({ g_now + 8, g_mods });
    g_mods = m;
    g_beat.modsAt = micros() / 1000000;
    t = GetTickCount64() - t;
    say("reading the mods took %llu ms%s", t, t > 500 ? "; the game stood still for that long" : "");
    if (g_h)
        g_h->reloadDone = asked;
}

// the mods' keys and [Present] sections. over: labels to draw on the picture, jobs: compute shaders to run
static void runMods(std::vector<Overlay> &over, std::vector<Job> &jobs) {
    static std::shared_ptr<Mods> seen;
    Stage now(g_beat.stage, "running the keys and [Present] of mods");
    Doing doing("running the keys and [Present] of mods");
    Wr w(g_ml);
    Mods &m = *g_mods;
    std::vector<float> was;
    if (g_mods != seen) {
        seen = g_mods;
        s_saveAt = 0;
    }
    for (auto &v : m.vars)
        if (v.second->persist)
            was.push_back(v.second->v);
    Run r;
    r.over = &over;
    r.jobs = &jobs;
    HWND fw = g_inFront();
    DWORD fp = 0;
    if (fw)
        GetWindowThreadProcessId(fw, &fp);
    pollKeys(m, fp == GetCurrentProcessId(), [&](Section *s, bool post) {
        if (s->ready == 3)
            return;
        r.steps = 0;
        r.exec(post ? s->post : s->cmds, 0);
        if (r.endless()) {
            warn("[%s] never ends: its lists run each other over and over. Keys don't run it any more", s->name.c_str());
            s->ready = 3;
        }
    });
    r.steps = 0;
    for (auto *s : m.present) {
        if (s->ready == 3)
            continue;
        for (auto *x : s->uses)
            if (!x->state)
                wantResource(x, g_mods);
        for (auto *x : s->shaders)
            if (!x->state)
                wantShader(x, g_mods);
        r.exec(s->cmds, 0);
        r.exec(s->post, 0);
        if (r.endless()) {
            warn("[%s] never ends: its lists run each other over and over. It stays off", s->name.c_str());
            s->ready = 3;
        }
        r.steps = 0;
    }
    size_t i = 0;
    bool ch = false;
    for (auto &v : m.vars)
        if (v.second->persist && was[i++] != v.second->v)
            ch = true;
    if (ch)
        s_saveAt = GetTickCount64() + 1000;
    if (s_saveAt && GetTickCount64() > s_saveAt) {
        s_saveAt = saveUser(m) ? 0 : GetTickCount64() + 1000;
    }
    while (!g_old.empty() && doneFrame() > g_old.front().first) {
        auto k = g_old.front().second;
        g_old.erase(g_old.begin());
        inBackground([k] {});
    }
}

// what runMods asked for, and the still picture, in a list of the loader's own
static void paint(IDXGISwapChain *sc, ID3D12CommandQueue *q, std::vector<Overlay> &over, std::vector<Job> &jobs) {
    static UINT n;
    Slot &s = g_slot[n++ % _countof(g_slot)];
    if (s.frame && doneFrame() < s.frame) {   // the graphics card is that far behind
        g_beat.skipped++;
        return;
    }
    s.frame = g_now;
    if (HRESULT h = s.a->Reset(); FAILED(h) || FAILED(h = s.l->Reset(s.a.Get(), 0))) {
        g_beat.skipped++;
        warnOnce("reset" + std::to_string(h), "the loader's own drawing can't start (%s)", errorText(h).c_str());
        return;
    }
    Stage now(g_beat.stage, "drawing labels, custom shaders or the still picture");
    Doing doing("drawing labels, custom shaders or the still picture");
    List *l = s.l.Get();
    memcpy(s.map, g_ini, sizeof g_ini);
    D3D12_TEXTURE_COPY_LOCATION to = { g_iniTex.Get(), D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX },
                                from = { s.up.Get(), D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT };
    from.PlacedFootprint = { 0, { DXGI_FORMAT_R32G32B32A32_FLOAT, _countof(g_ini), 1, 1, g_iniPitch } };
    barrier(l, g_iniTex.Get(), D3D12_RESOURCE_STATE_COMMON, D3D12_RESOURCE_STATE_COPY_DEST);
    l->CopyTextureRegion(&to, 0, 0, 0, &from, 0);
    barrier(l, g_iniTex.Get(), D3D12_RESOURCE_STATE_COPY_DEST, D3D12_RESOURCE_STATE_COMMON);
    if (!jobs.empty())
        runJobs(l, jobs);
    ComPtr<IDXGISwapChain3> s3;
    ComPtr<ID3D12Resource> bb;
    if (!over.empty() && SUCCEEDED(sc->QueryInterface(IID_PPV_ARGS(&s3))) && SUCCEEDED(sc->GetBuffer(s3->GetCurrentBackBufferIndex(), IID_PPV_ARGS(&bb)))) {
        auto rtv = g_rtv->GetCPUDescriptorHandleForHeapStart();
        g_dev->CreateRenderTargetView(bb.Get(), 0, rtv);
        D3D12_RESOURCE_DESC bd = bb->GetDesc();
        barrier(l, bb.Get(), D3D12_RESOURCE_STATE_PRESENT, D3D12_RESOURCE_STATE_RENDER_TARGET);
        ID3D12DescriptorHeap *h = g_mineHeap.Get();
        l->SetDescriptorHeaps(1, &h);
        l->SetGraphicsRootSignature(g_shaderRoot.Get());
        l->OMSetRenderTargets(1, &rtv, 0, 0);
        D3D12_VIEWPORT vp = { 0, 0, (float)bd.Width, (float)bd.Height, 0, 1 };
        D3D12_RECT sr = { 0, 0, (LONG)bd.Width, (LONG)bd.Height };
        l->RSSetViewports(1, &vp);
        l->RSSetScissorRects(1, &sr);
        for (auto &o : over)
            if (auto *p = drawPipeline(o.s, o.g.get(), bd.Format)) {
                l->SetPipelineState(p);
                l->SetGraphicsRootDescriptorTable(0, o.table);
                l->IASetPrimitiveTopology(topologyOf(*o.s));
                l->DrawInstanced(o.count, 1, o.first, 0);
            }
        barrier(l, bb.Get(), D3D12_RESOURCE_STATE_RENDER_TARGET, D3D12_RESOURCE_STATE_PRESENT);
    }
    freezeFrame(l, sc);
    if (HRESULT h = l->Close(); FAILED(h)) {   // something in it wasn't allowed: a mod's custom shader, most likely
        g_beat.skipped++;
        warnOnce("close" + std::to_string(h), "the loader's own drawing was refused (%s); it had %zu custom shaders and %zu labels", errorText(h).c_str(), jobs.size(),
                 over.size());
        return;
    }
    ID3D12CommandList *x = l;
    q->ExecuteCommandLists(1, &x);
}

// once for each picture, just before the game shows it
static void frame(IDXGISwapChain *sc, ID3D12CommandQueue *q) {
    static int up = 0;
    if (up < 0)
        return;
    if (!up) {
        Stage now(g_beat.stage, "starting up");
        up = startEngine(q) ? 1 : -1;
        if (up < 0) {
            warn("the loader could not start: mods are off until the game restarts");
            g_off = true;
            return;
        }
    }
    DXGI_SWAP_CHAIN_DESC sd;
    if (HRESULT h = sc->GetDesc(&sd); FAILED(h)) {
        g_beat.skipped++;
        warnOnce("desc" + std::to_string(h), "the size of the picture can't be read (%s)", errorText(h).c_str());
        return;
    }
    saySize(sd);
    if (!g_t0)
        g_t0 = GetTickCount64();
    g_frame = { (GetTickCount64() - g_t0) / 1000.f, (float)sd.BufferDesc.Width, (float)sd.BufferDesc.Height };
    if (g_debug && GetFileAttributesW((g_gameDir + L"\\reload.now").c_str()) != INVALID_FILE_ATTRIBUTES) {
        DeleteFileW((g_gameDir + L"\\reload.now").c_str());
        g_reload = true;
    }   // for tests
    if (g_reload.exchange(false))
        readMods();
    overlayKeys();
    std::vector<Overlay> over;
    std::vector<Job> jobs;
    runMods(over, jobs);
    paint(sc, q, over, jobs);
}

void frameSafe(IDXGISwapChain *sc, ID3D12CommandQueue *q) {
    __try {
        frame(sc, q);
    } __except (fault(GetExceptionInformation())) {
        recover(GetExceptionCode());
    }
}
