// The functions of DirectX the loader follows: what it notes there, and how it gets in. GPL-3.0-or-later.
#include "engine.h"
#include "pulse.h"
#include "hunt.h"
#include "../minhook/include/MinHook.h"

// ==== hooks ====
#define PASS (t_own || g_off)

// what the loader notes for itself. The game called DirectX, and an exception of ours may not come out of that
template <class F> static void note(F f) {
    try {
        f();
    } catch (const std::exception &) {   // no memory
        noMemory();
    }
}

static HRESULT STDMETHODCALLTYPE h_CreateGPS(Dev *d, const D3D12_GRAPHICS_PIPELINE_STATE_DESC *p, REFIID i, void **o) {
    HRESULT h = o_CreateGPS(d, p, i, o);
    if (SUCCEEDED(h) && p && !PASS) {
        g_made[0]++;
        note([&] { notePipe(o, p->VS, p->PS, p->InputLayout, [&](Kept &k) { keepDesc(k, *p); }, true, p); });
    }
    return h;
}

static HRESULT STDMETHODCALLTYPE h_CreatePS(Dev *d, const D3D12_PIPELINE_STATE_STREAM_DESC *p, REFIID i, void **o) {
    HRESULT h = o_CreatePS(d, p, i, o);
    if (SUCCEEDED(h) && !PASS) {
        g_made[1]++;
        note([&] { noteStream(o, p); });
    }
    return h;
}

static HRESULT STDMETHODCALLTYPE h_LibLoadG(void *l, LPCWSTR n, const D3D12_GRAPHICS_PIPELINE_STATE_DESC *p, REFIID i, void **o) {
    HRESULT h = o_LibLoadG(l, n, p, i, o);
    if (SUCCEEDED(h) && p && !PASS) {
        g_made[2]++;
        note([&] { notePipe(o, p->VS, p->PS, p->InputLayout, [&](Kept &k) { keepDesc(k, *p); }, true, p); });
    }
    return h;
}

static HRESULT STDMETHODCALLTYPE h_LibLoadS(void *l, LPCWSTR n, const D3D12_PIPELINE_STATE_STREAM_DESC *p, REFIID i, void **o) {
    HRESULT h = o_LibLoadS(l, n, p, i, o);
    if (SUCCEEDED(h) && !PASS) {
        g_made[3]++;
        note([&] { noteStream(o, p); });
    }
    return h;
}

static HRESULT STDMETHODCALLTYPE h_CreateLib(Dev *d, const void *b, SIZE_T n, REFIID i, void **o) {
    HRESULT h = o_CreateLib(d, b, n, i, o);
    static std::once_flag f;
    if (SUCCEEDED(h) && o && *o && !PASS)
        note([&] { std::call_once(f, [&] {
            ComPtr<ID3D12PipelineLibrary1> l;
            if (SUCCEEDED(((IUnknown *)*o)->QueryInterface(IID_PPV_ARGS(&l)))) {
                void **v = *(void ***)l.Get();
                hookAt(v[9], (void *)h_LibLoadG, (void **)&o_LibLoadG, "LoadGraphicsPipeline");
                hookAt(v[13], (void *)h_LibLoadS, (void **)&o_LibLoadS, "LoadPipeline");
                // on right now: the game takes most of its pipelines from here, and one that's missed can't be drawn, listed or changed later
                if (applyHooks("the game's cache of pipelines"))
                    say("following the game's cache of pipelines");
            } else
                warn("the game's cache of pipelines can't be followed: mods miss what's drawn with those");
        }); });
    return h;
}

// h: what DirectX said last, also when it ends halfway
static HRESULT createHeap(Dev *d, const D3D12_DESCRIPTOR_HEAP_DESC *p, REFIID i, void **o, HRESULT &h) {
    UINT inc = d->GetDescriptorHandleIncrementSize(p->Type);
    auto plain = [&] {
        h = o_CreateHeap(d, p, i, o);
        if (SUCCEEDED(h) && *o)
            noteHeap((ID3D12DescriptorHeap *)*o, p->NumDescriptors, inc, nullptr);
        return h;
    };
    if (!(p->Flags & D3D12_DESCRIPTOR_HEAP_FLAG_SHADER_VISIBLE) || p->NumDescriptors < 100000)
        return plain();
    // when the game's own table grows, mods make do with less. Past a million entries only the newest kind of card may take it
    UINT extra = std::min(EXTRA, p->NumDescriptors < MOST ? (MOST - p->NumDescriptors) / Ring::CHUNK * Ring::CHUNK : 0);
    if (extra < LEAST) {
        D3D12_FEATURE_DATA_D3D12_OPTIONS q = {};
        if (FAILED(d->CheckFeatureSupport(D3D12_FEATURE_D3D12_OPTIONS, &q, sizeof q)) || q.ResourceBindingTier < D3D12_RESOURCE_BINDING_TIER_3) {
            warn("texture table of %u entries: no room for mods, so their pictures can't be used", p->NumDescriptors);
            return plain();
        }
        extra = EXTRA;
    }
    D3D12_DESCRIPTOR_HEAP_DESC e = *p;
    e.NumDescriptors += extra;
    h = o_CreateHeap(d, &e, i, o);
    if (FAILED(h) || !*o) {
        warn("texture table of %u entries: the graphics card doesn't take %u more, so pictures of mods can't be used (%s)", p->NumDescriptors, extra,
             errorText(h).c_str());
        return plain();
    }
    auto *heap = (ID3D12DescriptorHeap *)*o;
    auto *b = new Big();
    b->heap = heap;
    b->inc = inc;
    b->count = p->NumDescriptors;
    b->cpu = heap->GetCPUDescriptorHandleForHeapStart().ptr;
    b->end = b->cpu + (SIZE_T)b->count * inc;
    b->gpu = heap->GetGPUDescriptorHandleForHeapStart().ptr;
    b->gend = b->gpu + (u64)b->count * inc;
    D3D12_DESCRIPTOR_HEAP_DESC t = { p->Type, p->NumDescriptors, D3D12_DESCRIPTOR_HEAP_FLAG_NONE, p->NodeMask };
    if (!works("following a texture table", o_CreateHeap(d, &t, IID_PPV_ARGS(&b->twin)))) {
        delete b;
        noteHeap(heap, p->NumDescriptors, inc, nullptr);
        return h;
    }
    b->tw = b->twin->GetCPUDescriptorHandleForHeapStart();
    b->ring.init({ b->end }, { b->gend }, inc, extra);
    b->views = noteHeap(heap, p->NumDescriptors, inc, b);
    if (!b->views) {
        warn("texture table of %u entries: DirectX won't tell when it's gone, so it isn't followed", b->count);
        return h;
    }
    int n = 0, at = -1;
    for (int k = 0; k < (int)_countof(g_big) && at < 0; k++) {
        Big *q = nullptr;
        if (g_big[k].compare_exchange_strong(q, b))
            at = k;
        else if (q == &g_noBig && g_big[k].compare_exchange_strong(q, b))
            at = k;
    }
    for (auto &k : g_big) {
        Big *q = k.load();
        if (!q)
            break;
        n += q != &g_noBig;
    }
    say("texture table of %u entries, %u more added for mods (%d in use)", b->count, extra, n);
    if (at < 0)
        warn("too many texture tables: that one isn't followed, so mods can't change pictures drawn from it");
    return h;
}

static HRESULT STDMETHODCALLTYPE h_CreateHeap(Dev *d, const D3D12_DESCRIPTOR_HEAP_DESC *p, REFIID i, void **o) {
    if (PASS || !p || !o || p->Type != D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV)
        return o_CreateHeap(d, p, i, o);
    HRESULT h = E_OUTOFMEMORY;
    note([&] { createHeap(d, p, i, o, h); });
    return h;
}

static HRESULT STDMETHODCALLTYPE h_CreateRoot(Dev *d, UINT n, const void *b, SIZE_T z, REFIID i, void **o) {
    HRESULT h = o_CreateRoot(d, n, b, z, i, o);
    if (SUCCEEDED(h) && o && *o && !PASS) {
        ComPtr<ID3D12RootSignature> r;
        if (SUCCEEDED(((IUnknown *)*o)->QueryInterface(IID_PPV_ARGS(&r))))
            note([&] { noteRoot(r.Get(), b, z); });
    }
    return h;
}

static HRESULT STDMETHODCALLTYPE h_CreateSig(Dev *d, const D3D12_COMMAND_SIGNATURE_DESC *p, ID3D12RootSignature *r, REFIID i, void **o) {
    HRESULT h = o_CreateSig(d, p, r, i, o);
    if (SUCCEEDED(h) && o && *o && p && !PASS)
        note([&] { noteSig((ID3D12CommandSignature *)*o, *p); });
    return h;
}

static void STDMETHODCALLTYPE h_CBV(Dev *d, const D3D12_CONSTANT_BUFFER_VIEW_DESC *p, Cpu c) {
    o_CBV(d, p, c);
    if (t_own)
        return;
    noteView(c.ptr, nullptr, nullptr);
    if (Big *b = bigAt(c.ptr))
        o_CBV(d, p, twinOf(b, c.ptr));
}

static void STDMETHODCALLTYPE h_SRV(Dev *d, ID3D12Resource *r, const D3D12_SHADER_RESOURCE_VIEW_DESC *p, Cpu c) {
    o_SRV(d, r, p, c);
    if (t_own)
        return;
    note([&] { noteView(c.ptr, r, p); });
    if (Big *b = bigAt(c.ptr))
        o_SRV(d, r, p, twinOf(b, c.ptr));
}

static void STDMETHODCALLTYPE h_UAV(Dev *d, ID3D12Resource *r, ID3D12Resource *q, const D3D12_UNORDERED_ACCESS_VIEW_DESC *p, Cpu c) {
    o_UAV(d, r, q, p, c);
    if (t_own)
        return;
    noteView(c.ptr, nullptr, nullptr);
    if (Big *b = bigAt(c.ptr))
        o_UAV(d, r, q, p, twinOf(b, c.ptr));
}

static void STDMETHODCALLTYPE h_CopySimple(Dev *d, UINT n, Cpu to, Cpu from, D3D12_DESCRIPTOR_HEAP_TYPE t) {
    o_CopySimple(d, n, to, from, t);
    if (t_own || t != D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV)
        return;
    copyViews(to.ptr, from.ptr, n);
    if (Big *b = bigAt(to.ptr)) {
        Big *f = bigAt(from.ptr);
        o_CopySimple(d, n, twinOf(b, to.ptr), f ? twinOf(f, from.ptr) : from, t);
    }
}

static void STDMETHODCALLTYPE h_Copy(Dev *d, UINT nd, const Cpu *ds, const UINT *dn, UINT ns, const Cpu *ss, const UINT *sn, D3D12_DESCRIPTOR_HEAP_TYPE t) {
    o_Copy(d, nd, ds, dn, ns, ss, sn, t);
    if (t != D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV || !nd || !ns || t_own)
        return;
    static UINT inc = d->GetDescriptorHandleIncrementSize(t);
    for (UINT a = 0, b = 0, ao = 0, bo = 0; a < nd && b < ns;) {
        UINT x = (dn ? dn[a] : 1) - ao, y = (sn ? sn[b] : 1) - bo, n = std::min(x, y);
        if (n) {
            SIZE_T to = ds[a].ptr + (SIZE_T)ao * inc, from = ss[b].ptr + (SIZE_T)bo * inc;
            copyViews(to, from, n);
            if (Big *g = bigAt(to)) {
                Big *f = bigAt(from);
                o_CopySimple(d, n, twinOf(g, to), f ? twinOf(f, from) : Cpu{ from }, t);
            }
        }
        ao += n;
        bo += n;
        if (n == x) {
            a++;
            ao = 0;
        }
        if (n == y) {
            b++;
            bo = 0;
        }
    }
}

#define RES(n, params, args)                                                                                                                                   \
    static HRESULT STDMETHODCALLTYPE h_##n params {                                                                                                            \
        HRESULT h = o_##n args;                                                                                                                                \
        if (SUCCEEDED(h) && !PASS)                                                                                                                             \
            note([&] { noteRes(o); });                                                                                                                                        \
        return h;                                                                                                                                              \
    }
RES(Com0,
    (Dev * d, const D3D12_HEAP_PROPERTIES *a, D3D12_HEAP_FLAGS b, const D3D12_RESOURCE_DESC *c, D3D12_RESOURCE_STATES e, const D3D12_CLEAR_VALUE *f, REFIID i,
     void **o),
    (d, a, b, c, e, f, i, o))
RES(Pla0, (Dev * d, ID3D12Heap *a, UINT64 b, const D3D12_RESOURCE_DESC *c, D3D12_RESOURCE_STATES e, const D3D12_CLEAR_VALUE *f, REFIID i, void **o),
    (d, a, b, c, e, f, i, o))
RES(Com1,
    (Dev * d, const D3D12_HEAP_PROPERTIES *a, D3D12_HEAP_FLAGS b, const D3D12_RESOURCE_DESC *c, D3D12_RESOURCE_STATES e, const D3D12_CLEAR_VALUE *f, void *g,
     REFIID i, void **o),
    (d, a, b, c, e, f, g, i, o))
RES(Com2,
    (Dev * d, const D3D12_HEAP_PROPERTIES *a, D3D12_HEAP_FLAGS b, const void *c, D3D12_RESOURCE_STATES e, const D3D12_CLEAR_VALUE *f, void *g, REFIID i,
     void **o),
    (d, a, b, c, e, f, g, i, o))
RES(Pla1, (Dev * d, ID3D12Heap *a, UINT64 b, const void *c, D3D12_RESOURCE_STATES e, const D3D12_CLEAR_VALUE *f, REFIID i, void **o), (d, a, b, c, e, f, i, o))
RES(Com3,
    (Dev * d, const D3D12_HEAP_PROPERTIES *a, D3D12_HEAP_FLAGS b, const void *c, int e, const D3D12_CLEAR_VALUE *f, void *g, UINT32 n, const DXGI_FORMAT *q,
     REFIID i, void **o),
    (d, a, b, c, e, f, g, n, q, i, o))
RES(Pla2, (Dev * d, ID3D12Heap *a, UINT64 b, const void *c, int e, const D3D12_CLEAR_VALUE *f, UINT32 n, const DXGI_FORMAT *q, REFIID i, void **o),
    (d, a, b, c, e, f, n, q, i, o))

static void setPso(St &s, ID3D12PipelineState *p) {
    s.pso = p;
    s.pipe = p ? pipeOf(p) : nullptr;
}

static struct {
    void *shared, *mine;
} g_fn[L_COUNT];

static void ownTable(List *l, St &s) {   // after a reset: get into the list's own table, if it has one
    void **v = *(void ***)l;
    for (int i = 0; i < L_COUNT; i++)
        if (g_fn[i].mine) {
            if (v[i] == g_fn[i].shared)
                s.fn[i] = nullptr;
            else {
                if (v[i] != g_fn[i].mine) {
                    MEMORY_BASIC_INFORMATION m;
                    if (!VirtualQuery(v + i, &m, sizeof m) || !(m.Protect & (PAGE_READWRITE | PAGE_WRITECOPY))) {
                        warnOnce("ro", "a command list's functions can't be followed; mods may be missing");
                        return;
                    }
                    s.kept[i] = v[i];
                    v[i] = g_fn[i].mine;
                    sayOnce("own", "command lists have their own functions here; following those");
                }
                s.fn[i] = s.kept[i];
            }
        }
}

static HRESULT STDMETHODCALLTYPE h_Close(List *l) {
    if (!PASS) {
        St &s = stOf(l);
        if (!s.jobs.empty()) {
            Own own;
            note([&] { runJobs(l, s.jobs); });
        }
        if (!s.argCopies.empty()) {
            Own own;
            note([&] { copyArgs(l, s); });
        }
        s.clear();
    }
    HRESULT h = o_Close(l);
    if (!t_own) {   // also when mods are off: the list gets its functions back at the next reset
        St &s = stOf(l);
        memset(s.fn, 0, sizeof s.fn);
    }
    return h;
}

static HRESULT STDMETHODCALLTYPE h_Reset(List *l, ID3D12CommandAllocator *a, ID3D12PipelineState *p) {
    HRESULT h = o_Reset(l, a, p);
    if (!t_own && SUCCEEDED(h)) {
        St &s = stOf(l);
        s.clear();
        ownTable(l, s);
        if (!g_off)
            setPso(s, p);
    }
    return h;
}

static void STDMETHODCALLTYPE h_ClearState(List *l, ID3D12PipelineState *p) {
    o_ClearState(l, p);
    if (!PASS) {
        St &s = stOf(l);
        auto j = std::move(s.jobs);
        s.clear();
        s.jobs = std::move(j);
        setPso(s, p);
    }
}

static void STDMETHODCALLTYPE h_SetPso(List *l, ID3D12PipelineState *p) {
    o_SetPso(l, p);
    if (!PASS)
        setPso(stOf(l), p);
}

static void STDMETHODCALLTYPE h_SetHeaps(List *l, UINT n, ID3D12DescriptorHeap *const *h) {
    o_SetHeaps(l, n, h);
    if (!PASS) {
        St &s = stOf(l);
        s.big = nullptr;
        for (UINT i = 0; i < n; i++)
            if (Big *b = bigOf(h[i]))
                s.big = b;
    }
}

static void STDMETHODCALLTYPE h_SetRoot(List *l, ID3D12RootSignature *r) {
    o_SetRoot(l, r);
    if (!PASS) {
        St &s = stOf(l);
        if (s.rs != r) {
            s.rs = r;
            s.root = rootOf(r);
            memset(s.arg, 0, sizeof s.arg);
        }
    }
}

static void STDMETHODCALLTYPE h_SetTable(List *l, UINT i, Gpu g) {
    o_SetTable(l, i, g);
    if (!PASS && i < 64)
        stOf(l).arg[i] = g.ptr;
}

static void STDMETHODCALLTYPE h_SetRootCbv(List *l, UINT i, D3D12_GPU_VIRTUAL_ADDRESS a) {
    o_SetRootCbv(l, i, a);
    if (!PASS && i < 64)
        stOf(l).arg[i] = a;
}

static void STDMETHODCALLTYPE h_SetRootSrv(List *l, UINT i, D3D12_GPU_VIRTUAL_ADDRESS a) {
    o_SetRootSrv(l, i, a);
    if (!PASS && i < 64)
        stOf(l).arg[i] = a;
}

static void STDMETHODCALLTYPE h_SetIb(List *l, const D3D12_INDEX_BUFFER_VIEW *v) {
    o_SetIb(l, v);
    if (!PASS) {
        St &s = stOf(l);
        s.idKnown = false;
        s.id = 0;
        s.hasIb = v != nullptr;
        s.ib = v ? *v : D3D12_INDEX_BUFFER_VIEW{};
    }
}

static void STDMETHODCALLTYPE h_SetVb(List *l, UINT a, UINT n, const D3D12_VERTEX_BUFFER_VIEW *v) {
    o_SetVb(l, a, n, v);
    if (!PASS) {
        St &s = stOf(l);
        for (UINT i = 0; i < n && a + i < 16; i++)
            s.vb[a + i] = v ? v[i] : D3D12_VERTEX_BUFFER_VIEW{};
    }
}

static void STDMETHODCALLTYPE h_CopyBuf(List *l, ID3D12Resource *d, UINT64 a, ID3D12Resource *s, UINT64 b, UINT64 n) {
    o_CopyBuf(l, d, a, s, b, n);
    if (!PASS)
        note([&] { copied(d, a, s, b, n); });
}

static void STDMETHODCALLTYPE h_CopyRes(List *l, ID3D12Resource *d, ID3D12Resource *s) {
    o_CopyRes(l, d, s);
    if (!PASS) {
        u64 n = 0;
        {
            Rd r(g_bl);
            auto i = g_byRes.find(d);
            if (i != g_byRes.end())
                n = i->second->width;
        }
        if (n)
            note([&] { copied(d, 0, s, 0, n); });
    }
}

static void STDMETHODCALLTYPE h_Draw(List *l, UINT a, UINT b, UINT c, UINT d) {
    if (!PASS) {
        Caller k = {};
        k.k = Caller::Plain;
        k.count = a;
        k.inst = b;
        k.first = c;
        k.inst0 = d;
        if (drawSafe(l, k))
            return;
    }
    o_Draw(l, a, b, c, d);
}

static void STDMETHODCALLTYPE h_DrawIx(List *l, UINT a, UINT b, UINT c, INT d, UINT e) {
    if (!PASS) {
        Caller k = {};
        k.k = Caller::Indexed;
        k.count = a;
        k.inst = b;
        k.first = c;
        k.base = d;
        k.inst0 = e;
        if (drawSafe(l, k))
            return;
    }
    o_DrawIx(l, a, b, c, d, e);
}

static void STDMETHODCALLTYPE h_Indirect(List *l, ID3D12CommandSignature *s, UINT n, ID3D12Resource *a, UINT64 ao, ID3D12Resource *c, UINT64 co) {
    if (!PASS) {
        Caller k = {};
        k.k = Caller::Indirect;
        k.sig = s;
        k.max = n;
        k.args = a;
        k.argOff = ao;
        k.counts = c;
        k.countOff = co;
        if (drawSafe(l, k))
            return;
    }
    o_Indirect(l, s, n, a, ao, c, co);
}

static void STDMETHODCALLTYPE h_Bundle(List *l, List *b) {   // these two only for the log
    if (!PASS && askingWho())
        note([&] { noteBlind(stOf(l), "a bundle", 0); });
    o_Bundle(l, b);
}

static void STDMETHODCALLTYPE h_Mesh(List *l, UINT x, UINT y, UINT z) {
    if (!PASS && askingWho())
        note([&] { noteBlind(stOf(l), "DispatchMesh", x * y * z); });
    o_Mesh(l, x, y, z);
}

static Lock g_cl;
static std::map<IDXGISwapChain *, ComPtr<ID3D12CommandQueue>> g_chains;
static std::vector<std::pair<std::string, void *>> g_wanted;   // asked for with hookAt, not on yet. Both under g_hm

template <class F> static HRESULT present(IDXGISwapChain *sc, UINT flags, F go) {
    if (t_own || (flags & DXGI_PRESENT_TEST))
        return go();
    if (g_off) {
        HRESULT h = go();
        shown(h);
        return h;
    }
    ComPtr<ID3D12CommandQueue> q;
    {
        Rd r(g_cl);
        auto i = g_chains.find(sc);
        if (i != g_chains.end())
            q = i->second;
    }
    if (!q)
        return go();
    Own own;
    u64 t = micros();
    frameSafe(sc, q.Get());
    t = micros() - t;
    g_beat.own += t;
    most(g_beat.ownMost, t);
    HRESULT h = go();
    shown(h);
    if (g_done && !g_off)
        q->Signal(g_done.Get(), g_now++);
    return h;
}

static HRESULT STDMETHODCALLTYPE h_Present(IDXGISwapChain *s, UINT a, UINT f) {
    return present(s, f, [&] { return o_Present(s, a, f); });
}

static HRESULT STDMETHODCALLTYPE h_Present1(IDXGISwapChain *s, UINT a, UINT f, const DXGI_PRESENT_PARAMETERS *p) {
    return present(s, f, [&] { return o_Present1(s, a, f, p); });
}

static void noteChain(IUnknown *dev, IDXGISwapChain *sc) {
    ComPtr<ID3D12CommandQueue> q;
    if (!dev || !sc || FAILED(dev->QueryInterface(IID_PPV_ARGS(&q))))
        return;
    static std::once_flag f;
    std::call_once(f, [&] {
        ComPtr<IDXGISwapChain1> s1;
        void **v = *(void ***)sc;
        hookAt(v[8], (void *)h_Present, (void **)&o_Present, "Present");
        if (SUCCEEDED(sc->QueryInterface(IID_PPV_ARGS(&s1))))
            hookAt((*(void ***)s1.Get())[22], (void *)h_Present1, (void **)&o_Present1, "Present1");
        applyHooks("the game's window");
    });
    g_beat.chain = true;
    Wr w(g_cl);
    g_chains[sc] = q;
    say("swap chain %p", sc);
}

static HRESULT STDMETHODCALLTYPE h_Chain(IDXGIFactory *f, IUnknown *d, DXGI_SWAP_CHAIN_DESC *p, IDXGISwapChain **o) {
    HRESULT h = o_Chain(f, d, p, o);
    if (SUCCEEDED(h) && o && !PASS)
        note([&] { noteChain(d, *o); });
    return h;
}

static HRESULT STDMETHODCALLTYPE h_ChainHwnd(IDXGIFactory2 *f, IUnknown *d, HWND w, const DXGI_SWAP_CHAIN_DESC1 *p, const DXGI_SWAP_CHAIN_FULLSCREEN_DESC *q,
                                             IDXGIOutput *u, IDXGISwapChain1 **o) {
    HRESULT h = o_ChainHwnd(f, d, w, p, q, u, o);
    if (SUCCEEDED(h) && o && !PASS)
        note([&] { noteChain(d, *o); });
    return h;
}

static HRESULT STDMETHODCALLTYPE h_ChainComp(IDXGIFactory2 *f, IUnknown *d, const DXGI_SWAP_CHAIN_DESC1 *p, IDXGIOutput *u, IDXGISwapChain1 **o) {
    HRESULT h = o_ChainComp(f, d, p, u, o);
    if (SUCCEEDED(h) && o && !PASS)
        note([&] { noteChain(d, *o); });
    return h;
}

bool hookAt(void *t, void *mine, void **orig, const char *name) {
    MH_STATUS s = MH_CreateHook(t, mine, orig);
    if (s == MH_OK)
        s = MH_QueueEnableHook(t);
    if (s != MH_OK)
        warn("couldn't follow %s (%s)", name, MH_StatusToString(s));
    else {
        std::lock_guard<std::mutex> l(g_hm);
        g_wanted.push_back({ name, t });
    }
    return s == MH_OK;
}

// what was asked for is only on after this. Looked at one by one: up to 0.11 some were asked for and never switched on, and nothing said so
bool applyHooks(const char *of) {
    MH_STATUS s = MH_ApplyQueued();
    if (s != MH_OK)
        warn("couldn't switch on what follows %s (%s)", of, MH_StatusToString(s));
    std::lock_guard<std::mutex> l(g_hm);
    for (auto &x : g_wanted) {
        Hooked h = { x.first, (BYTE *)x.second };
        memcpy(h.is, h.at, sizeof h.is);
        if (h.is[0] != 0xE9 && h.is[0] != 0xEB)   // the two jumps MinHook puts there
            warn("%s isn't followed, though it was asked for", x.first.c_str());
        else
            g_hooked.push_back(h);
    }
    g_wanted.clear();
    return s == MH_OK;
}

void installFactory() {
    auto mk = (HRESULT(WINAPI *)(UINT, REFIID, void **))GetProcAddress(systemDll(L"dxgi.dll"), "CreateDXGIFactory2");
    ComPtr<IDXGIFactory2> f;
    if (!mk || FAILED(mk(0, IID_PPV_ARGS(&f)))) {
        warn("no DXGI factory: the game's window can't be followed, so mods won't work");
        return;
    }
    void **v = *(void ***)f.Get();
    hookAt(v[10], (void *)h_Chain, (void **)&o_Chain, "CreateSwapChain");
    hookAt(v[15], (void *)h_ChainHwnd, (void **)&o_ChainHwnd, "CreateSwapChainForHwnd");
    hookAt(v[24], (void *)h_ChainComp, (void **)&o_ChainComp, "CreateSwapChainForComposition");
    applyHooks("the making of windows");
}

void installDevice(ID3D12Device *d) {
    static std::mutex m;
    static void *known;
    std::lock_guard<std::mutex> g(m);
    void **v = *(void ***)d;
    if (known) {
        if (known != (void *)v)
            warnOnce("dev2", "another kind of DirectX 12 device: not followed");
        return;
    }
    known = v;
    g_beat.device = true;
    Own own;
    loadFixes();
    g_deser =
        (PFN_D3D12_CREATE_VERSIONED_ROOT_SIGNATURE_DESERIALIZER)GetProcAddress(GetModuleHandleW(L"d3d12.dll"), "D3D12CreateVersionedRootSignatureDeserializer");
    if (!g_deser)
        warn("root signatures can't be read: mods can't change pictures");
    int n = 0;
#define HK(tab, i, name) n += hookAt(tab[i], (void *)h_##name, (void **)&o_##name, #name)
    ComPtr<ID3D12Device2> d2;
    ComPtr<ID3D12Device4> d4;
    ComPtr<ID3D12Device8> d8;
    ComPtr<ID3D12Device10> d10;
    ComPtr<ID3D12Device1> d1;
    HK(v, D_CreateGraphicsPipelineState, CreateGPS);
    HK(v, D_CreateDescriptorHeap, CreateHeap);
    HK(v, D_CreateRootSignature, CreateRoot);
    HK(v, 41, CreateSig);
    HK(v, D_CreateCBV, CBV);
    HK(v, D_CreateSRV, SRV);
    HK(v, D_CreateUAV, UAV);
    HK(v, D_CopyDescriptors, Copy);
    HK(v, D_CopyDescriptorsSimple, CopySimple);
    HK(v, D_CreateCommitted, Com0);
    HK(v, D_CreatePlaced, Pla0);
    if (SUCCEEDED(d->QueryInterface(IID_PPV_ARGS(&d1)))) {
        void **t = *(void ***)d1.Get();
        HK(t, D_CreatePipelineLibrary, CreateLib);
    }
    if (SUCCEEDED(d->QueryInterface(IID_PPV_ARGS(&d2)))) {
        void **t = *(void ***)d2.Get();
        HK(t, D_CreatePipelineState, CreatePS);
    }
    if (SUCCEEDED(d->QueryInterface(IID_PPV_ARGS(&d4)))) {
        void **t = *(void ***)d4.Get();
        HK(t, D_CreateCommitted1, Com1);
    }
    if (SUCCEEDED(d->QueryInterface(IID_PPV_ARGS(&d8)))) {
        void **t = *(void ***)d8.Get();
        HK(t, D_CreateCommitted2, Com2);
        HK(t, D_CreatePlaced1, Pla1);
    }
    if (SUCCEEDED(d->QueryInterface(IID_PPV_ARGS(&d10)))) {
        void **t = *(void ***)d10.Get();
        HK(t, D_CreateCommitted3, Com3);
        HK(t, D_CreatePlaced2, Pla2);
    }
    ComPtr<ID3D12CommandAllocator> a;
    ComPtr<ID3D12GraphicsCommandList> l;
    if (FAILED(d->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&a))) ||
        FAILED(d->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, a.Get(), 0, IID_PPV_ARGS(&l)))) {
        warn("no command list to learn from: mods won't work");
        return;
    }
    void **t = *(void ***)l.Get();   // the shared one
#undef HK
#define HK(tab, i, name)                                                                                                                                       \
    if (hookAt(tab[i], (void *)h_##name, (void **)&o_##name.t, #name)) {                                                                                       \
        n++;                                                                                                                                                   \
        g_fn[i] = { tab[i], (void *)h_##name };                                                                                                                \
    }
    HK(t, L_Close, Close);
    HK(t, L_Reset, Reset);
    HK(t, L_ClearState, ClearState);
    HK(t, L_DrawInstanced, Draw);
    HK(t, L_DrawIndexedInstanced, DrawIx);
    HK(t, L_CopyBufferRegion, CopyBuf);
    HK(t, L_CopyResource, CopyRes);
    HK(t, L_SetPipelineState, SetPso);
    HK(t, L_SetDescriptorHeaps, SetHeaps);
    HK(t, L_SetGraphicsRootSignature, SetRoot);
    HK(t, L_SetGraphicsTable, SetTable);
    HK(t, L_SetGraphicsCBV, SetRootCbv);
    HK(t, L_SetGraphicsSRV, SetRootSrv);
    HK(t, L_IASetIndexBuffer, SetIb);
    HK(t, L_IASetVertexBuffers, SetVb);
    HK(t, L_ExecuteIndirect, Indirect);
    HK(t, L_ExecuteBundle, Bundle);
    ComPtr<ID3D12GraphicsCommandList6> l6;
    if (SUCCEEDED(l->QueryInterface(IID_PPV_ARGS(&l6))) && *(void ***)l6.Get() == t)
        HK(t, L_DispatchMesh, Mesh);
    l->Close();
    bool on = applyHooks("DirectX 12");
    say("following DirectX 12: %d functions", n);
    if (!on)
        g_off = true;
}
