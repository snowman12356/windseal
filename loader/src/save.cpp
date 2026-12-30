// Exporting: what collect.cpp noted is read back from the graphics card and saved, on a thread and a queue of its own, see hunt.h. GPL-3.0-or-later.
#include "hunt.h"
#include "hunt_shaders.h"

// ---- saving, on a thread and a queue of its own ----
struct Out {
    char magic[8];
    UINT w, h, fmt, t;
    UINT64 ps, vs;
    UINT mips, srgb;
};

static ComPtr<ID3D12CommandQueue> h_q;
static ComPtr<ID3D12Fence> h_f;
static ComPtr<ID3D12RootSignature> h_rs;
static u64 h_fv;

static bool huntReady() {
    if (h_rs)
        return true;
    static bool failed;
    if (failed || !g_dev)
        return false;
    D3D12_COMMAND_QUEUE_DESC qd = {};
    D3D12_DESCRIPTOR_RANGE r = { D3D12_DESCRIPTOR_RANGE_TYPE_SRV, 1, 0, 0, 0 };
    D3D12_ROOT_PARAMETER p = {};
    p.ParameterType = D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
    p.DescriptorTable = { 1, &r };
    p.ShaderVisibility = D3D12_SHADER_VISIBILITY_PIXEL;
    D3D12_ROOT_SIGNATURE_DESC sd = { 1, &p };
    auto ser = (PFN_D3D12_SERIALIZE_ROOT_SIGNATURE)GetProcAddress(GetModuleHandleW(L"d3d12.dll"), "D3D12SerializeRootSignature");
    ComPtr<ID3DBlob> b, e;
    ComPtr<ID3D12RootSignature> rs;
    if (!ser || FAILED(ser(&sd, D3D_ROOT_SIGNATURE_VERSION_1, &b, &e)) ||
        FAILED(g_dev->CreateRootSignature(0, b->GetBufferPointer(), b->GetBufferSize(), IID_PPV_ARGS(&rs))) ||
        FAILED(g_dev->CreateCommandQueue(&qd, IID_PPV_ARGS(&h_q))) || FAILED(g_dev->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&h_f)))) {
        warn("exporting could not start");
        failed = true;
        return false;
    }
    h_rs = rs;
    return true;
}

static bool finish(List *l) {
    if (!works("closing an export", l->Close()))
        return false;
    ID3D12CommandList *x = l;
    h_q->ExecuteCommandLists(1, &x);
    h_q->Signal(h_f.Get(), ++h_fv);
    for (int i = 0; i < 2000 && h_f->GetCompletedValue() < h_fv; i++) {
        Sleep(2);
        g_h->addTick = GetTickCount();
    }
    bool ok = h_f->GetCompletedValue() >= h_fv;
    if (!ok)
        warn("the graphics card didn't finish an export (%llu of %llu, device %s)", h_f->GetCompletedValue(), h_fv,
             errorText(g_dev->GetDeviceRemovedReason()).c_str());
    return ok;
}

static bool cantWrite(const std::wstring &path, DWORD e) {   // always false
    warnOnce("write" + std::to_string(e), "can't write %s (Windows error %lu)", narrow(path).c_str(), e);
    return false;
}

static bool savePicture(const Grab &g, const wchar_t *path, bool thumb = false) {
    ID3D12Device *d = g_dev;
    D3D12_RESOURCE_DESC rd = g.res->GetDesc();
    UINT w = std::max(1u, (UINT)rd.Width >> g.mip), h = std::max(1u, rd.Height >> g.mip);
    if (!readable(g.fmt) || rd.SampleDesc.Count != 1 || w > 16384 || h > 16384 || (!thumb && (w > 8192 || h > 8192))) {
        sayOnce("kind" + std::to_string(g.fmt) + (w > 8192 || h > 8192 ? "big" : ""), "a picture can't be saved: %u x %u, format %d, %u samples", w, h, g.fmt,
                rd.SampleDesc.Count);
        return false;
    }
    if (thumb)
        w = h = 128;
    bool srgb = g.fmt == 29 || g.fmt == 72 || g.fmt == 75 || g.fmt == 78 || g.fmt == 91 || g.fmt == 93 || g.fmt == 99;
    DXGI_FORMAT rf = srgb ? DXGI_FORMAT_R8G8B8A8_UNORM_SRGB : DXGI_FORMAT_R8G8B8A8_UNORM;
    UINT pitch = (w * 4 + 255) & ~255u;
    ComPtr<ID3D12Resource> rt, rb;
    ComPtr<ID3D12DescriptorHeap> sh, rh;
    ComPtr<ID3D12PipelineState> ps;
    ComPtr<ID3D12CommandAllocator> al;
    ComPtr<ID3D12GraphicsCommandList> l;
    D3D12_HEAP_PROPERTIES hp = { D3D12_HEAP_TYPE_DEFAULT }, hr = { D3D12_HEAP_TYPE_READBACK };
    D3D12_RESOURCE_DESC td = { D3D12_RESOURCE_DIMENSION_TEXTURE2D,     0, w, h, 1, 1, rf, { 1, 0 }, D3D12_TEXTURE_LAYOUT_UNKNOWN,
                               D3D12_RESOURCE_FLAG_ALLOW_RENDER_TARGET },
                        bd = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, (UINT64)pitch * h, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    D3D12_DESCRIPTOR_HEAP_DESC h1 = { D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV, 1, D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE },
                               h2 = { D3D12_DESCRIPTOR_HEAP_TYPE_RTV, 1 };
    D3D12_GRAPHICS_PIPELINE_STATE_DESC p = {};
    p.pRootSignature = h_rs.Get();
    p.VS = { g_vs, sizeof g_vs };
    p.PS = { g_ps, sizeof g_ps };
    if (thumb)
        p.PS = { g_ps2, sizeof g_ps2 };
    p.SampleMask = ~0u;
    p.RasterizerState.FillMode = D3D12_FILL_MODE_SOLID;
    p.RasterizerState.CullMode = D3D12_CULL_MODE_NONE;
    p.BlendState.RenderTarget[0].RenderTargetWriteMask = 15;
    p.PrimitiveTopologyType = D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE;
    p.NumRenderTargets = 1;
    p.RTVFormats[0] = rf;
    p.SampleDesc.Count = 1;
    HRESULT why = S_OK;
    auto no = [&](HRESULT x) { return FAILED(why = x); };
    if (no(d->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &td, D3D12_RESOURCE_STATE_RENDER_TARGET, 0, IID_PPV_ARGS(&rt))) ||
        no(d->CreateCommittedResource(&hr, D3D12_HEAP_FLAG_NONE, &bd, D3D12_RESOURCE_STATE_COPY_DEST, 0, IID_PPV_ARGS(&rb))) ||
        no(d->CreateDescriptorHeap(&h1, IID_PPV_ARGS(&sh))) || no(d->CreateDescriptorHeap(&h2, IID_PPV_ARGS(&rh))) ||
        no(d->CreateGraphicsPipelineState(&p, IID_PPV_ARGS(&ps))) || no(d->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&al))) ||
        no(d->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, al.Get(), ps.Get(), IID_PPV_ARGS(&l)))) {
        warnOnce("picture" + std::to_string(why), "a picture of %u x %u, format %d, can't be read from the graphics card (%s)", w, h, g.fmt, errorText(why).c_str());
        return false;
    }
    D3D12_SHADER_RESOURCE_VIEW_DESC v = { g.fmt, D3D12_SRV_DIMENSION_TEXTURE2D, D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING };
    v.Texture2D.MostDetailedMip = g.mip;
    v.Texture2D.MipLevels = ~0u;
    d->CreateShaderResourceView(g.res.Get(), &v, sh->GetCPUDescriptorHandleForHeapStart());
    auto rtv = rh->GetCPUDescriptorHandleForHeapStart();
    d->CreateRenderTargetView(rt.Get(), 0, rtv);
    ID3D12DescriptorHeap *hh = sh.Get();
    l->SetDescriptorHeaps(1, &hh);
    l->SetGraphicsRootSignature(h_rs.Get());
    l->SetGraphicsRootDescriptorTable(0, sh->GetGPUDescriptorHandleForHeapStart());
    D3D12_VIEWPORT vp = { 0, 0, (float)w, (float)h, 0, 1 };
    D3D12_RECT sc = { 0, 0, (LONG)w, (LONG)h };
    l->RSSetViewports(1, &vp);
    l->RSSetScissorRects(1, &sc);
    l->OMSetRenderTargets(1, &rtv, 0, 0);
    l->IASetPrimitiveTopology(D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    l->DrawInstanced(3, 1, 0, 0);
    barrier(l.Get(), rt.Get(), D3D12_RESOURCE_STATE_RENDER_TARGET, D3D12_RESOURCE_STATE_COPY_SOURCE);
    D3D12_TEXTURE_COPY_LOCATION a = { rb.Get(), D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT }, c = { rt.Get(), D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX };
    a.PlacedFootprint = { 0, { rf, w, h, 1, pitch } };
    l->CopyTextureRegion(&a, 0, 0, 0, &c, 0);
    BYTE *z = 0;
    if (!finish(l.Get()) || FAILED(rb->Map(0, 0, (void **)&z)) || !z)
        return false;
    HANDLE f = CreateFileW(path, GENERIC_WRITE, 0, 0, CREATE_ALWAYS, 0, 0);
    if (f == INVALID_HANDLE_VALUE)
        return cantWrite(path, GetLastError());
    DWORD n;
    Out o = { { 'W', 'W', 'M', 'T', 'E', 'X', '1', 0 }, w, h, (UINT)g.fmt, g.t, g.ps, g.vs, rd.MipLevels, srgb };
    bool ok = WriteFile(f, &o, sizeof o, &n, 0) != 0;
    for (UINT y = 0; y < h; y++)
        ok = WriteFile(f, z + (SIZE_T)y * pitch, w * 4, &n, 0) && ok;
    if (!ok)
        cantWrite(path, GetLastError());
    CloseHandle(f);
    return ok;
}

// a buffer to copy into and read, and a list to do the copying with
static HRESULT readBack(u64 bytes, ComPtr<ID3D12Resource> &b, ComPtr<ID3D12CommandAllocator> &a, ComPtr<ID3D12GraphicsCommandList> &l) {
    D3D12_HEAP_PROPERTIES hp = { D3D12_HEAP_TYPE_READBACK };
    D3D12_RESOURCE_DESC rd = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, bytes, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    HRESULT h = g_dev->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_RESOURCE_STATE_COPY_DEST, 0, IID_PPV_ARGS(&b));
    if (SUCCEEDED(h))
        h = g_dev->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&a));
    return FAILED(h) ? h : g_dev->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, a.Get(), 0, IID_PPV_ARGS(&l));
}

static bool saveMesh(const MeshGrab &m, const wchar_t *path) {
    u64 total = m.ibBytes;
    for (auto &x : m.s)
        total += (x.bytes + 255) & ~255u;
    ComPtr<ID3D12Resource> b;
    ComPtr<ID3D12CommandAllocator> a;
    ComPtr<ID3D12GraphicsCommandList> l;
    HRESULT why = readBack(total, b, a, l);
    if (FAILED(why)) {
        warn("a shape of %llu bytes can't be read from the graphics card (%s)", total, errorText(why).c_str());
        return false;
    }
    std::vector<u64> at;
    u64 p = 0;
    for (size_t k = 0; k <= m.s.size(); k++) {
        UINT n = k < m.s.size() ? m.s[k].bytes : m.ibBytes;
        at.push_back(p);
        l->CopyBufferRegion(b.Get(), p, m.res[k].Get(), m.off[k], n);
        p += (n + 255) & ~255u;
    }
    BYTE *z = 0;
    if (!finish(l.Get()) || FAILED(b->Map(0, 0, (void **)&z)) || !z)
        return false;
    HANDLE f = CreateFileW(path, GENERIC_WRITE, 0, 0, CREATE_ALWAYS, 0, 0);
    if (f == INVALID_HANDLE_VALUE)
        return cantWrite(path, GetLastError());
    bool ok = true;
    auto W = [&](const void *q, size_t s) {
        DWORD n;
        ok = WriteFile(f, q, (DWORD)s, &n, 0) && n == s && ok;
    };
    MeshHead h = {
        { 'W', 'W', 'M', 'M', 'E', 'S', 'H', '1' }, (UINT)m.in.size(), (UINT)m.s.size(), m.ibBytes, m.ibSize, (UINT)m.r.size(), m.b0ok, m.moving, 0
    };
    W(&h, sizeof h);
    W(m.in.data(), m.in.size() * sizeof(Elem));
    W(m.s.data(), m.s.size() * sizeof(MeshSlot));
    W(m.r.data(), m.r.size() * sizeof(Range));
    W(m.b0, sizeof m.b0);
    for (size_t k = 0; k < m.s.size(); k++)
        W(z + at[k], m.s[k].bytes);
    W(z + at.back(), m.ibBytes);
    if (!ok)
        cantWrite(path, GetLastError());
    CloseHandle(f);
    return ok;
}

void readIds() {
    std::vector<AskId> l;
    u64 total = 0;
    {
        Wr w(g_al);
        u64 done = doneFrame();
        // the upload may only just have been written down: wait until the graphics card has done it
        for (size_t i = 0; i < g_asks.size() && l.size() < 256;)
            if (done >= g_asks[i].frame + 4 && total + g_asks[i].size <= READMOST) {
                total += (g_asks[i].size + 15) & ~15u;
                l.push_back(std::move(g_asks[i]));
                g_asks[i] = std::move(g_asks.back());
                g_asks.pop_back();
            } else
                i++;
    }
    if (l.empty() || !huntReady())
        return;
    ComPtr<ID3D12Resource> b;
    ComPtr<ID3D12CommandAllocator> a;
    ComPtr<ID3D12GraphicsCommandList> c;
    HRESULT why = readBack(total, b, a, c);
    if (FAILED(why)) {
        warn("%zu meshes stay without an ID: %llu bytes can't be read back (%s)", l.size(), total, errorText(why).c_str());
        return;
    }
    u64 at = 0;
    for (auto &x : l) {
        c->CopyBufferRegion(b.Get(), at, x.res.Get(), x.off, x.size);
        at += (x.size + 15) & ~15u;
    }
    BYTE *z = nullptr;
    if (!finish(c.Get()) || FAILED(b->Map(0, 0, (void **)&z)) || !z) {
        warn("%zu meshes stay without an ID: reading them back failed", l.size());
        return;
    }
    at = 0;
    for (auto &x : l) {
        // the same sum as for a mesh that was uploaded by itself into a shared buffer
        UINT d[6] = { x.size, 1, 2, 0, 0, x.step }, id = crc32c(crc32cStream(0, z + at, x.size), d, sizeof d);
        at += (x.size + 15) & ~15u;
        Wr w(g_bl);
        auto i = g_byRes.find(x.res.Get());
        if (i == g_byRes.end())
            continue;
        auto k = i->second->read.find(x.off);
        if (k == i->second->read.end() || k->second.turn != x.turn)
            continue;   // something else is there by now
        k->second.id = id;
        i->second->ids[x.off << 2 | x.step >> 1] = id;
    }
    static UINT all;
    all += (UINT)l.size();
    sayOnce("readids", "some meshes aren't uploaded by themselves: their IDs come from reading them back");
    if (all / 500 != (all - (UINT)l.size()) / 500)
        say("%u meshes read back so far", all);
}

void previews() {
    std::vector<Prev> p;
    {
        Wr w(g_hl);
        while (p.size() < 8 && !g_prev.empty()) {
            p.push_back(g_prev.back());
            g_prev.pop_back();
            g_nprev--;
        }
    }
    if (p.empty())
        return;
    bool ok = huntReady();
    std::wstring dir = g_gameDir + L"\\wwm_dx12";
    CreateDirectoryW(dir.c_str(), 0);
    dir += L"\\previews";
    CreateDirectoryW(dir.c_str(), 0);
    for (auto &x : p) {
        wchar_t n[32];
        swprintf_s(n, L"\\%08x", x.ib);
        std::wstring a = dir + n + L".part", b = dir + n + L".wwmtex";
        if (ok && savePicture(x.g, a.c_str(), true))
            MoveFileExW(a.c_str(), b.c_str(), MOVEFILE_REPLACE_EXISTING);
        g_h->addTick = GetTickCount();
    }
}

static void addParts(MeshGrab &m, UINT ib) {   // what the graphics card said it drew of this mesh; 0 = whichever was asked for
    UINT parts = m.ibSize ? m.ibBytes / m.ibSize : 0;
    for (UINT i = 0; i < std::min<UINT>(g_argN, ARGS) && g_argMap; i++) {
        auto *v = (const UINT *)(g_argMap + i * 32);
        if ((!ib || g_argOf[i] == ib) && v[1] && v[0] && (u64)v[0] + v[2] <= parts)
            addRange(m, v[0], v[2], v[3]);
    }
}

static void waitFor(int n) {
    for (int i = 0; i < n; i++) {
        Sleep(50);
        g_h->addTick = GetTickCount();
    }
}

static void exportWho(const wchar_t *dir) {
    {
        Wr w(g_hl);
        g_worn.clear();
        g_stood.clear();
    }
    g_until = GetTickCount64() + 400;
    waitFor(8);
    g_until = 0;
    waitFor(1);
    std::vector<Worn> l;
    size_t still;
    {
        Wr w(g_hl);
        l.swap(g_worn);
        still = g_stood.size();
        for (auto &x : g_stood)
            l.insert(l.end(), x.second.begin(), x.second.end());
        g_stood.clear();
    }
    g_h->expFiles = 0;
    HANDLE f = CreateFileW((std::wstring(dir) + L"\\who.bin").c_str(), GENERIC_WRITE, 0, 0, CREATE_ALWAYS, 0, 0);
    if (f == INVALID_HANDLE_VALUE) {
        cantWrite(std::wstring(dir) + L"\\who.bin", GetLastError());
        return;
    }
    DWORD n;
    UINT c = (UINT)l.size();
    bool ok = WriteFile(f, "WWMWHO1", 8, &n, 0) && WriteFile(f, &c, 4, &n, 0) && WriteFile(f, l.data(), (DWORD)(c * sizeof(Worn)), &n, 0);
    CloseHandle(f);
    g_h->expFiles = ok ? c : 0;
    say("who wears what, and what stands where: %u entries, %zu meshes without bones", c, still);
    sayUnlisted();
    sayBlind();
}

static void exportMany(const wchar_t *dir) {
    {
        Wr w(g_hl);
        g_many.clear();
    }
    g_argN = 0;
    g_noMesh = "";
    u64 t0 = GetTickCount64();
    g_until = t0 + 600;
    waitFor(12);
    g_until = 0;
    waitFor(4);
    std::map<UINT, Taken> l;
    {
        Wr w(g_hl);
        l.swap(g_many);
    }
    bool can = huntReady();
    UINT ok = 0;
    for (auto &x : l) {
        auto &t = x.second;
        addParts(t.mesh, x.first);
        wchar_t n[32];
        swprintf_s(n, L"\\%08x", x.first);
        std::wstring p = std::wstring(dir) + n;
        if (!can || !t.mesh.have || !saveMesh(t.mesh, (p + L".wwmmesh").c_str()))
            continue;
        ok++;
        if (t.havePic) {
            auto d = t.pic.res->GetDesc();
            while (t.pic.mip + 1 < d.MipLevels && std::max((UINT)d.Width, d.Height) >> t.pic.mip > 512)
                t.pic.mip++;
            savePicture(t.pic, (p + L".wwmtex").c_str());
        }
        g_h->addTick = GetTickCount();
    }
    g_h->expFiles = ok;
    say("read %u of %zu meshes together; %llu ms", ok, l.size(), GetTickCount64() - t0);
    for (auto &x : l)
        if (!x.second.mesh.have)
            say("no shape of %08x: %s", x.first, *g_noMesh.load() ? g_noMesh.load() : "it was seen, but never whole");
}

void exportOne() {
    if (g_h->expIb == ASK_WHO || g_h->expIb == ASK_MANY) {
        wchar_t to[260];
        wcsncpy_s(to, (const wchar_t *)g_h->expDir, 259);
        g_h->expIb == ASK_WHO ? exportWho(to) : exportMany(to);
        return;
    }
    {
        Wr w(g_hl);
        g_mesh = MeshGrab();
        g_grab.clear();
    }
    g_argN = 0;
    g_noMesh = "";
    wchar_t dir[260];
    wcsncpy_s(dir, (const wchar_t *)g_h->expDir, 259);
    u64 t0 = GetTickCount64();
    g_until = t0 + 1200;
    waitFor(26);
    g_until = 0;
    waitFor(4);
    std::vector<Grab> g;
    MeshGrab m;
    {
        Wr w(g_hl);
        g.swap(g_grab);
        m = std::move(g_mesh);
        g_mesh = MeshGrab();
    }
    addParts(m, 0);
    bool can = huntReady();
    UINT ok = 0;
    int i = 0;
    for (auto &x : g) {
        wchar_t n[80];
        swprintf_s(n, L"\\t%02u_%016llx_%d.wwmtex", x.t, x.ps, i++);
        if (can && savePicture(x, (std::wstring(dir) + n).c_str()))
            ok++;
        g_h->addTick = GetTickCount();
    }
    bool sm = can && m.have && saveMesh(m, (std::wstring(dir) + L"\\mesh.wwmmesh").c_str());
    const char *no = g_noMesh;
    say("export of %08x: %zu pictures found, %u saved; mesh %s%s%s, %zu parts; %llu ms", g_h->expIb, g.size(), ok,
        sm       ? "saved"
        : m.have ? "not saved"
                 : "not found",
        m.have ? "" : ": ", m.have ? "" : *no ? no : "the game didn't draw it in that time", m.r.size(), GetTickCount64() - t0);
    g_h->expFiles = ok;
}
