// Finding and exporting for Windseal (part of engine.cpp). GPL-3.0-or-later.
// Shared memory "Local\WwmHuntV1": the loader lists the meshes being drawn, Windseal marks some of them and they blink.
// They are never kept hidden, and only blink while Windseal is running. The layout is the one Windseal already knows.
#include <sddl.h>
#include "hunt_shaders.h"
#pragma comment(lib, "advapi32")
#pragma pack(push, 4)

struct HuntRow {
    volatile LONG used;
    UINT ib, known, count;
    UINT64 vs, ps;
    volatile LONG draws, last;
    volatile UINT frame, flag;
};

struct Hunt {
    UINT magic, version;
    volatile UINT on, appTick, addTick, frame;
    volatile LONG rows, full;
    volatile UINT expSeq, expIb, expDone, expFiles;
    wchar_t expDir[260];
    volatile UINT reloadSeq, reloadDone;
    UINT pad[14];
    HuntRow row[8192];
};

#pragma pack(pop)
static_assert(sizeof(HuntRow) == 48 && offsetof(Hunt, row) == 632, "Windseal reads this layout");
static Hunt *g_h;
static const UINT HN = 8192;
static ULONGLONG g_until;
static UINT g_seq;

struct Grab {
    ComPtr<ID3D12Resource> res;
    DXGI_FORMAT fmt;
    UINT mip, t;
    u64 ps, vs;
};

struct MeshHead {
    char magic[8];
    UINT elems, slots, ibBytes, ibSize, ranges, hasB0, moving, pad;
};

struct MeshSlot {
    UINT slot, stride, bytes, pad;
};

struct Range {
    UINT count, first, base;
};

struct MeshGrab {
    bool have = false;
    std::vector<Elem> in;
    std::vector<MeshSlot> s;
    std::vector<ComPtr<ID3D12Resource>> res;
    std::vector<u64> off;
    UINT ibBytes = 0, ibSize = 2, b0ok = 0, moving = 0;
    float b0[37][4] = {};
    std::vector<Range> r;
};

struct Prev {
    Grab g;
    UINT ib;
};

// besides one mesh (its ID), Windseal can ask who wears what, or for all the meshes it marked with flag 4, each with one small picture
enum : UINT { ASK_WHO = 1, ASK_MANY = 2 };

struct Worn {
    UINT ib, indices, frame, pad;
    float at[12];
};

struct Taken {
    MeshGrab mesh;
    Grab pic;
    bool havePic = false;
};

static std::vector<Worn> g_worn;
static std::map<UINT, Taken> g_many;   // both under g_hl
static Lock g_hl;
static std::vector<Grab> g_grab;
static MeshGrab g_mesh;
static std::vector<Prev> g_prev;
static std::atomic<int> g_nprev;

static bool hunting() { return g_h && g_h->on && GetTickCount() - g_h->appTick < 2000; }

static HuntRow *rowOf(UINT ib, UINT count, u64 vs, u64 ps) {
    u64 k = (ib * 0x9E3779B97F4A7C15ull) ^ (vs * 0xBF58476D1CE4E5B9ull) ^ (ps * 0x94D049BB133111EBull) ^ (count * 0xD6E8FEB86659FD93ull);
    UINT i = (UINT)(k >> 40) % HN;
    for (UINT n = 0; n < 64; n++, i = (i + 1) % HN) {
        HuntRow &r = g_h->row[i];
        for (int spin = 0; spin < 10000; spin++) {
            LONG u = r.used;
            if (u == 2) {
                if (r.ib == ib && r.vs == vs && r.ps == ps && r.count == count)
                    return &r;
                break;
            }
            if (u == 0 && InterlockedCompareExchange(&r.used, 1, 0) == 0) {
                r.ib = ib;
                r.known = 1;
                r.count = count;
                r.vs = vs;
                r.ps = ps;
                r.draws = r.last = 0;
                r.frame = 0;
                r.flag = 0;
                InterlockedExchange(&r.used, 2);
                InterlockedIncrement(&g_h->rows);
                return &r;
            }
            YieldProcessor();
        }
    }
    InterlockedIncrement(&g_h->full);
    return nullptr;
}

// ---- pictures: what the pixel shader reads at each t number ----
static bool readable(DXGI_FORMAT f) {
    return f == 10 || f == 11 || f == 13 || f == 24 || f == 26 || f == 28 || f == 29 || f == 31 || f == 34 || f == 35 || f == 37 || f == 49 || f == 51 ||
           f == 54 || f == 56 || f == 61 || f == 63 || f == 71 || f == 72 || f == 74 || f == 75 || f == 77 || f == 78 || f == 80 || f == 81 || f == 83 ||
           f == 84 || f == 87 || f == 88 || f == 91 || f == 93 || f == 95 || f == 96 || f == 98 || f == 99;
}

static bool picAt(St &s, UINT t, Grab *g) {
    if (!s.root || !s.big || !s.big->views || t >= 128)
        return false;
    Place p = s.root->srv[1][t];
    if (p.kind != 1)
        return false;
    u64 h = s.arg[p.param];
    if (h < s.big->gpu || h >= s.big->gend)
        return false;
    size_t i = (size_t)((h - s.big->gpu) / s.big->inc) + p.off;
    auto &v = s.big->views->v;
    if (i >= v.size())
        return false;
    View w = v[i];
    if (w.kind != 1 || !w.res)
        return false;
    {
        Rd k(g_tl);
        auto l = g_live.find(w.res);
        if (l == g_live.end() || l->second != w.gen)
            return false;
        g->res = w.res;
    }
    g->fmt = (DXGI_FORMAT)w.fmt;
    g->mip = w.mip;
    g->t = t;
    g->ps = s.pipe->ps;
    g->vs = s.pipe->vs;
    return true;
}

static void grabPictures(St &s) {
    for (UINT t : s.pipe->psReads) {
        Grab g;
        if (!picAt(s, t, &g))
            continue;
        Wr w(g_hl);
        bool have = false;
        for (auto &x : g_grab)
            if (x.res == g.res && x.t == t && x.ps == g.ps)
                have = true;
        if (!have && g_grab.size() < 128)
            g_grab.push_back(g);
    }
}

static UINT bestPicture(St &s, Grab &best) {
    UINT score = 0;
    for (UINT t : s.pipe->psReads) {
        Grab g;
        if (t >= 12 || !picAt(s, t, &g))
            continue;
        auto q = g.res->GetDesc();
        if (!readable(g.fmt) || q.SampleDesc.Count != 1 || q.Width < 32 || q.Height < 32)
            continue;
        UINT v = t == 0 ? 100 : 40 - t;
        if (v > score) {
            score = v;
            best = g;
        }
    }
    return score;
}

static void grabPreview(St &s, HuntRow *r) {   // the colour picture of a mesh Windseal's list asks for
    if (g_nprev >= 64)
        return;
    Grab best;
    if (!bestPicture(s, best))
        return;
    Wr w(g_hl);
    if (g_prev.size() < 64) {
        g_prev.push_back({ best, r->ib });
        g_nprev++;
        InterlockedAnd((volatile LONG *)&r->flag, ~2);
    }
}

// ---- shapes ----
struct Sig {
    UINT stride, at;
};

static Lock g_sl;
static std::unordered_map<ID3D12CommandSignature *, Sig> g_sigs;
static ComPtr<ID3D12Resource> g_argBuf;
static BYTE *g_argMap;
static std::atomic<UINT> g_argN;
static const UINT ARGS = 512;
static UINT g_argOf[ARGS];

static void noteSig(ID3D12CommandSignature *o, const D3D12_COMMAND_SIGNATURE_DESC &d) {   // where the draw is in each command of an indirect draw
    UINT at = 0;
    bool ok = false;
    for (UINT i = 0; i < d.NumArgumentDescs && !ok; i++)
        switch (d.pArgumentDescs[i].Type) {
        case D3D12_INDIRECT_ARGUMENT_TYPE_DRAW_INDEXED: ok = true; break;
        case D3D12_INDIRECT_ARGUMENT_TYPE_CONSTANT: at += 4 * d.pArgumentDescs[i].Constant.Num32BitValuesToSet; break;
        case D3D12_INDIRECT_ARGUMENT_TYPE_VERTEX_BUFFER_VIEW:
        case D3D12_INDIRECT_ARGUMENT_TYPE_INDEX_BUFFER_VIEW: at += 16; break;
        case D3D12_INDIRECT_ARGUMENT_TYPE_CONSTANT_BUFFER_VIEW:
        case D3D12_INDIRECT_ARGUMENT_TYPE_SHADER_RESOURCE_VIEW:
        case D3D12_INDIRECT_ARGUMENT_TYPE_UNORDERED_ACCESS_VIEW: at += 8; break;
        default: i = d.NumArgumentDescs;
        }
    Wr w(g_sl);
    if (ok)
        g_sigs[o] = { d.ByteStride, at };
    else
        g_sigs.erase(o);
}

static void addRange(MeshGrab &m, UINT count, UINT first, UINT base) {
    if (!count)
        return;
    for (auto &r : m.r)
        if (r.count == count && r.first == first)
            return;
    if (m.r.size() < 32)
        m.r.push_back({ count, first, base });
}   // under g_hl

static bool constants(St &s, void *to,
                      size_t n) {   // the start of the first constants a mesh is drawn with: where it stands, and the box its packed positions are measured in
    if (!s.root)
        return false;
    Place p = s.root->cbv[0][0];
    if (p.kind != 2)
        return false;
    u64 va = s.arg[p.param];
    Rd r(g_bl);
    Buf *b = bufAt(va);
    if (!b || !b->map || va - b->va + n > b->width)
        return false;
    memcpy(to, b->map + (va - b->va), n);
    return true;
}

static void noteWorn(St &s) {   // meshes that move with bones, and where they stand
    bool bones = false;
    for (auto &e : s.pipe->in)
        if (!_stricmp(e.sem, "BLENDWEIGHT"))
            bones = true;
    if (!bones)
        return;
    Worn x = { s.id, s.ib.SizeInBytes / (s.ib.Format == DXGI_FORMAT_R32_UINT ? 4 : 2), (UINT)g_now, 0 };
    if (!constants(s, x.at, sizeof x.at))
        return;
    Wr w(g_hl);
    for (size_t i = g_worn.size(); i-- > 0 && g_worn[i].frame == x.frame;)
        if (g_worn[i].ib == x.ib && !memcmp(g_worn[i].at, x.at, sizeof x.at))
            return;
    if (g_worn.size() < 4096)
        g_worn.push_back(x);
}

static void grabMesh(St &s, const Caller &c, MeshGrab &to) {
    if (c.k == Caller::Indexed) {
        Wr w(g_hl);
        addRange(to, c.count, c.first, (UINT)c.base);
    } else if (c.args) {
        Sig q;
        bool ok;
        {
            Rd r(g_sl);
            auto i = g_sigs.find(c.sig);
            ok = i != g_sigs.end();
            if (ok)
                q = i->second;
        }
        for (UINT k = 0; ok && k < std::min(c.max, 16u); k++) {
            u64 at = c.argOff + (u64)k * q.stride + q.at;
            const UINT *m = nullptr;
            UINT v[5];
            {
                Rd r(g_bl);
                auto i = g_byRes.find(c.args);
                if (i != g_byRes.end() && i->second->map && at + 20 <= i->second->width) {
                    m = (const UINT *)(i->second->map + at);
                    memcpy(v, m, 20);
                }
            }
            if (m) {
                if (v[1]) {
                    Wr w(g_hl);
                    addRange(to, v[0], v[2], v[3]);
                }
            } else if (s.argCopies.size() < 64 && at + 20 <= c.args->GetDesc().Width)
                s.argCopies.push_back({ c.args, at, s.id });
        }
    }
    {
        Rd r(g_hl);
        if (to.have)
            return;
    }
    MeshGrab g;
    g.in = s.pipe->in;
    if (g.in.empty())
        return;
    UINT mask = 0;
    u64 total = 0;
    for (auto &e : g.in)
        if (e.slot < 16 && !e.rate)
            mask |= 1u << e.slot;
    auto find = [&](u64 va, UINT bytes, UINT *got) {
        Rd r(g_bl);
        Buf *b = bufAt(va);
        if (!b)
            return false;
        g.res.push_back(b->res);
        g.off.push_back(va - b->va);
        *got = (UINT)std::min<u64>(bytes, b->width - (va - b->va));
        if (b->heap == D3D12_HEAP_TYPE_UPLOAD)
            g.moving = 1;
        total += *got;
        return true;
    };
    for (UINT k = 0; k < 16; k++)
        if (mask >> k & 1) {
            auto &v = s.vb[k];
            UINT n;
            if (g.s.size() >= 4 || !v.SizeInBytes || !v.StrideInBytes || !find(v.BufferLocation, v.SizeInBytes, &n))
                return;
            g.s.push_back({ k, v.StrideInBytes, n, 0 });
        }
    UINT was = g.moving, n;
    if (g.s.empty() || !find(s.ib.BufferLocation, s.ib.SizeInBytes, &n) || total > (256u << 20))
        return;
    g.moving = was;
    g.ibBytes = n;
    g.ibSize = s.ib.Format == DXGI_FORMAT_R32_UINT ? 4 : 2;
    g.b0ok = constants(s, g.b0, sizeof g.b0);
    Wr w(g_hl);
    if (!to.have) {
        g.r = to.r;
        g.have = true;
        to = std::move(g);
    }
}

static void grabMany(St &s, const Caller &c) {
    Taken *t;
    {
        Wr w(g_hl);
        if (g_many.size() >= 64 && !g_many.count(s.id))
            return;
        t = &g_many[s.id];
    }
    grabMesh(s, c, t->mesh);
    if (s.pipe->ps) {
        {
            Rd r(g_hl);
            if (t->havePic)
                return;
        }
        Grab best;
        if (bestPicture(s, best)) {
            Wr w(g_hl);
            t->pic = best;
            t->havePic = true;
        }
    }
}

static void copyArgs(List *l, St &s) {   // at the end of the list: take a copy of what the graphics card was told to draw
    std::set<ID3D12Resource *> u;
    if (g_argBuf)
        for (auto &a : s.argCopies)
            u.insert(a.res.Get());
    for (auto *r : u)
        barrier(l, r, D3D12_RESOURCE_STATE_INDIRECT_ARGUMENT, D3D12_RESOURCE_STATE_COPY_SOURCE);
    if (g_argBuf)
        for (auto &a : s.argCopies) {
            UINT i = g_argN++;
            if (i < ARGS) {
                g_argOf[i] = a.ib;
                o_CopyBuf(l, g_argBuf.Get(), (u64)i * 32, a.res.Get(), a.at, (u64)20);
            }
        }
    for (auto *r : u)
        barrier(l, r, D3D12_RESOURCE_STATE_COPY_SOURCE, D3D12_RESOURCE_STATE_INDIRECT_ARGUMENT);
    s.argCopies.clear();
}

// true = leave this draw out (the dark half of a blink)
static bool hunt(St &s, const Caller &c) {
    if (c.k == Caller::Plain || !s.hasIb)
        return false;
    if (!s.idKnown) {
        s.id = meshId(s.ib.BufferLocation, s.ib.SizeInBytes, s.ib.Format);
        s.idKnown = true;
    }
    if (!s.id)
        return false;
    UINT count = c.k == Caller::Indexed ? c.count : 0;
    HuntRow *r = rowOf(s.id, count, s.pipe->vs, s.pipe->ps);
    if (!r)
        return false;
    UINT f = (UINT)g_now, was = r->frame;
    g_h->frame = f;
    if (was != f && InterlockedCompareExchange((volatile LONG *)&r->frame, f, was) == (LONG)was)
        InterlockedExchange(&r->last, InterlockedExchange(&r->draws, 0));
    InterlockedIncrement(&r->draws);
    if (g_until && GetTickCount64() < g_until) {
        UINT ask = g_h->expIb;
        if (ask == ASK_WHO) {
            if (s.pipe->ps)
                noteWorn(s);
        } else if (ask == ASK_MANY) {
            if (r->flag & 4)
                grabMany(s, c);
        } else if (s.id == ask) {
            if (s.pipe->ps)
                grabPictures(s);
            grabMesh(s, c, g_mesh);
        }
    }
    if ((r->flag & 2) && s.pipe->ps)
        grabPreview(s, r);
    return (r->flag & 1) && (GetTickCount64() / 300 & 1);
}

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
        say("exporting could not start");
        failed = true;
        return false;
    }
    h_rs = rs;
    return true;
}

static bool finish(List *l) {
    if (FAILED(l->Close()))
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
        say("the graphics card didn't finish an export (%llu of %llu, device %08lx)", h_f->GetCompletedValue(), h_fv, g_dev->GetDeviceRemovedReason());
    return ok;
}

static bool savePicture(const Grab &g, const wchar_t *path, bool thumb = false) {
    ID3D12Device *d = g_dev;
    D3D12_RESOURCE_DESC rd = g.res->GetDesc();
    UINT w = std::max(1u, (UINT)rd.Width >> g.mip), h = std::max(1u, rd.Height >> g.mip);
    if (!readable(g.fmt) || rd.SampleDesc.Count != 1 || w > 16384 || h > 16384 || (!thumb && (w > 8192 || h > 8192)))
        return false;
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
    if (FAILED(d->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &td, D3D12_RESOURCE_STATE_RENDER_TARGET, 0, IID_PPV_ARGS(&rt))) ||
        FAILED(d->CreateCommittedResource(&hr, D3D12_HEAP_FLAG_NONE, &bd, D3D12_RESOURCE_STATE_COPY_DEST, 0, IID_PPV_ARGS(&rb))) ||
        FAILED(d->CreateDescriptorHeap(&h1, IID_PPV_ARGS(&sh))) || FAILED(d->CreateDescriptorHeap(&h2, IID_PPV_ARGS(&rh))) ||
        FAILED(d->CreateGraphicsPipelineState(&p, IID_PPV_ARGS(&ps))) || FAILED(d->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&al))) ||
        FAILED(d->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, al.Get(), ps.Get(), IID_PPV_ARGS(&l))))
        return false;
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
        return false;
    DWORD n;
    Out o = { { 'W', 'W', 'M', 'T', 'E', 'X', '1', 0 }, w, h, (UINT)g.fmt, g.t, g.ps, g.vs, rd.MipLevels, srgb };
    bool ok = WriteFile(f, &o, sizeof o, &n, 0) != 0;
    for (UINT y = 0; y < h; y++)
        ok = WriteFile(f, z + (SIZE_T)y * pitch, w * 4, &n, 0) && ok;
    CloseHandle(f);
    return ok;
}

static bool saveMesh(const MeshGrab &m, const wchar_t *path) {
    u64 total = m.ibBytes;
    for (auto &x : m.s)
        total += (x.bytes + 255) & ~255u;
    ComPtr<ID3D12Resource> b;
    ComPtr<ID3D12CommandAllocator> a;
    ComPtr<ID3D12GraphicsCommandList> l;
    D3D12_HEAP_PROPERTIES hp = { D3D12_HEAP_TYPE_READBACK };
    D3D12_RESOURCE_DESC rd = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, total, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    if (FAILED(g_dev->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_RESOURCE_STATE_COPY_DEST, 0, IID_PPV_ARGS(&b))) ||
        FAILED(g_dev->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&a))) ||
        FAILED(g_dev->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, a.Get(), 0, IID_PPV_ARGS(&l))))
        return false;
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
        return false;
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
    CloseHandle(f);
    return ok;
}

static void previews() {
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
    }
    g_until = GetTickCount64() + 400;
    waitFor(8);
    g_until = 0;
    waitFor(1);
    std::vector<Worn> l;
    {
        Wr w(g_hl);
        l.swap(g_worn);
    }
    g_h->expFiles = 0;
    HANDLE f = CreateFileW((std::wstring(dir) + L"\\who.bin").c_str(), GENERIC_WRITE, 0, 0, CREATE_ALWAYS, 0, 0);
    if (f == INVALID_HANDLE_VALUE)
        return;
    DWORD n;
    UINT c = (UINT)l.size();
    bool ok = WriteFile(f, "WWMWHO1", 8, &n, 0) && WriteFile(f, &c, 4, &n, 0) && WriteFile(f, l.data(), (DWORD)(c * sizeof(Worn)), &n, 0);
    CloseHandle(f);
    g_h->expFiles = ok ? c : 0;
    say("who wears what: %u entries", c);
}

static void exportMany(const wchar_t *dir) {
    {
        Wr w(g_hl);
        g_many.clear();
    }
    g_argN = 0;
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
}

static void exportOne() {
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
    say("export of %08x: %zu pictures found, %u saved; mesh %s, %zu parts; %llu ms", g_h->expIb, g.size(), ok,
        sm       ? "saved"
        : m.have ? "not saved"
                 : "not found",
        m.r.size(), GetTickCount64() - t0);
    g_h->expFiles = ok;
}

static void huntLoop() {
    Own own;
    for (;; Sleep(50)) {
        if (g_off)
            continue;
        g_h->addTick = GetTickCount();
        if (g_h->reloadSeq != g_h->reloadDone) {
            UINT q = g_h->reloadSeq;
            reloadMods();
            g_h->reloadDone = q;
            say("reload asked for by Windseal");
        }
        if (g_nprev)
            previews();
        if (!hunting() || g_h->expSeq == g_seq)
            continue;
        g_seq = g_h->expSeq;
        exportOne();
        g_h->expDone = g_seq;
    }
}

static DWORD WINAPI huntThread(void *) {
    __try {
        huntLoop();
    } __except (fault(GetExceptionInformation())) {
    }
    return 0;
}

static void huntStart() {
    D3D12_HEAP_PROPERTIES hp = { D3D12_HEAP_TYPE_READBACK };
    D3D12_RESOURCE_DESC rd = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, ARGS * 32, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    if (SUCCEEDED(g_dev->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_RESOURCE_STATE_COPY_DEST, 0, IID_PPV_ARGS(&g_argBuf))))
        g_argBuf->Map(0, 0, (void **)&g_argMap);
    wchar_t name[128] = L"Local\\WwmHuntV1";
    GetEnvironmentVariableW(L"WWMTOOL_TEST_MEMORY", name, 128);
    SECURITY_ATTRIBUTES sa = { sizeof sa };
    ConvertStringSecurityDescriptorToSecurityDescriptorW(L"D:(A;;GA;;;IU)(A;;GA;;;BA)(A;;GA;;;SY)S:(ML;;NW;;;ME)", SDDL_REVISION_1, &sa.lpSecurityDescriptor,
                                                         0);
    HANDLE m = CreateFileMappingW(INVALID_HANDLE_VALUE, sa.lpSecurityDescriptor ? &sa : 0, PAGE_READWRITE, 0, sizeof(Hunt), name);
    Hunt *h = m ? (Hunt *)MapViewOfFile(m, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(Hunt)) : nullptr;
    if (!h) {
        say("Windseal can't connect (%lu)", GetLastError());
        return;
    }
    g_seq = h->expSeq;
    h->reloadDone = h->reloadSeq;
    h->version = 6;
    h->magic = 0x544E5548;
    g_h = h;
    CloseHandle(CreateThread(0, 0, huntThread, 0, 0, 0));
    say("ready for finding and exporting");
}
