// Windseal loader: follows the game's DirectX 12 calls and draws mods. GPL-3.0-or-later.
//
// The game keeps every texture in one table of about 835,000 entries. A mod's draw needs a changed copy of a small part
// of it, and a list can only use one table at a time, so the game's table is made a little bigger and the copies go in
// the extra room at its end. Such a table can't be read back, so a second one in normal memory gets the same writes.
#include "stream.h"
#include "engine.h"
#include "../minhook/include/MinHook.h"
#include <algorithm>
#include <string.h>

// ---- function numbers in DirectX's own tables ----
enum {
    D_CreateGraphicsPipelineState = 10,
    D_CreateDescriptorHeap = 14,
    D_CreateRootSignature = 16,
    D_CreateCBV = 17,
    D_CreateSRV = 18,
    D_CreateUAV = 19,
    D_CopyDescriptors = 23,
    D_CopyDescriptorsSimple = 24,
    D_CreateCommitted = 27,
    D_CreatePlaced = 29,
    D_CreatePipelineLibrary = 44,
    D_CreatePipelineState = 47,
    D_CreateCommitted1 = 53,
    D_CreateCommitted2 = 69,
    D_CreatePlaced1 = 70,
    D_CreateCommitted3 = 76,
    D_CreatePlaced2 = 77
};

enum {
    L_Close = 9,
    L_Reset = 10,
    L_ClearState = 11,
    L_DrawInstanced = 12,
    L_DrawIndexedInstanced = 13,
    L_CopyBufferRegion = 15,
    L_CopyResource = 17,
    L_SetPipelineState = 25,
    L_SetDescriptorHeaps = 28,
    L_SetGraphicsRootSignature = 30,
    L_SetGraphicsTable = 32,
    L_SetGraphicsCBV = 38,
    L_SetGraphicsSRV = 40,
    L_IASetIndexBuffer = 43,
    L_IASetVertexBuffers = 44,
    L_ExecuteIndirect = 59,
    L_ExecuteBundle = 27,
    L_DispatchMesh = 79,
    L_COUNT = 80
};

typedef ID3D12Device Dev;
typedef ID3D12GraphicsCommandList List;
#define H(ret, name, ...)                                                                                                                                      \
    typedef ret(STDMETHODCALLTYPE *F_##name)(__VA_ARGS__);                                                                                                     \
    static F_##name o_##name;
H(HRESULT, CreateGPS, Dev *, const D3D12_GRAPHICS_PIPELINE_STATE_DESC *, REFIID, void **)
H(HRESULT, CreatePS, Dev *, const D3D12_PIPELINE_STATE_STREAM_DESC *, REFIID, void **)
H(HRESULT, CreateLib, Dev *, const void *, SIZE_T, REFIID, void **)
H(HRESULT, LibLoadG, void *, LPCWSTR, const D3D12_GRAPHICS_PIPELINE_STATE_DESC *, REFIID, void **)
H(HRESULT, LibLoadS, void *, LPCWSTR, const D3D12_PIPELINE_STATE_STREAM_DESC *, REFIID, void **)
H(HRESULT, CreateHeap, Dev *, const D3D12_DESCRIPTOR_HEAP_DESC *, REFIID, void **)
H(HRESULT, CreateSig, Dev *, const D3D12_COMMAND_SIGNATURE_DESC *, ID3D12RootSignature *, REFIID, void **)
H(HRESULT, CreateRoot, Dev *, UINT, const void *, SIZE_T, REFIID, void **)
H(void, CBV, Dev *, const D3D12_CONSTANT_BUFFER_VIEW_DESC *, Cpu)
H(void, SRV, Dev *, ID3D12Resource *, const D3D12_SHADER_RESOURCE_VIEW_DESC *, Cpu)
H(void, UAV, Dev *, ID3D12Resource *, ID3D12Resource *, const D3D12_UNORDERED_ACCESS_VIEW_DESC *, Cpu)
H(void, Copy, Dev *, UINT, const Cpu *, const UINT *, UINT, const Cpu *, const UINT *, D3D12_DESCRIPTOR_HEAP_TYPE)
H(void, CopySimple, Dev *, UINT, Cpu, Cpu, D3D12_DESCRIPTOR_HEAP_TYPE)
H(HRESULT, Com0, Dev *, const D3D12_HEAP_PROPERTIES *, D3D12_HEAP_FLAGS, const D3D12_RESOURCE_DESC *, D3D12_RESOURCE_STATES, const D3D12_CLEAR_VALUE *, REFIID,
  void **)
H(HRESULT, Pla0, Dev *, ID3D12Heap *, UINT64, const D3D12_RESOURCE_DESC *, D3D12_RESOURCE_STATES, const D3D12_CLEAR_VALUE *, REFIID, void **)
H(HRESULT, Com1, Dev *, const D3D12_HEAP_PROPERTIES *, D3D12_HEAP_FLAGS, const D3D12_RESOURCE_DESC *, D3D12_RESOURCE_STATES, const D3D12_CLEAR_VALUE *, void *,
  REFIID, void **)
H(HRESULT, Com2, Dev *, const D3D12_HEAP_PROPERTIES *, D3D12_HEAP_FLAGS, const void *, D3D12_RESOURCE_STATES, const D3D12_CLEAR_VALUE *, void *, REFIID,
  void **)
H(HRESULT, Pla1, Dev *, ID3D12Heap *, UINT64, const void *, D3D12_RESOURCE_STATES, const D3D12_CLEAR_VALUE *, REFIID, void **)
H(HRESULT, Com3, Dev *, const D3D12_HEAP_PROPERTIES *, D3D12_HEAP_FLAGS, const void *, int, const D3D12_CLEAR_VALUE *, void *, UINT32, const DXGI_FORMAT *,
  REFIID, void **)
H(HRESULT, Pla2, Dev *, ID3D12Heap *, UINT64, const void *, int, const D3D12_CLEAR_VALUE *, UINT32, const DXGI_FORMAT *, REFIID, void **)
// A list's functions. Newer DirectX versions (the game brings one) give each list a table of its own when it is reset, which
// leads straight into the graphics driver, so what to call in the end depends on the list.
static void *&ownFn(List *l, int slot);
#define HL(ret, name, slot, ...)                                                                                                                               \
    typedef ret(STDMETHODCALLTYPE *F_##name)(__VA_ARGS__);                                                                                                     \
    static struct {                                                                                                                                            \
        F_##name t;                                                                                                                                            \
        template <class... A> ret operator()(List *l, A... a) const {                                                                                          \
            void *f = ownFn(l, slot);                                                                                                                          \
            return (f ? (F_##name)f : t)(l, a...);                                                                                                             \
        }                                                                                                                                                      \
    } o_##name;
HL(HRESULT, Close, L_Close, List *)
HL(HRESULT, Reset, L_Reset, List *, ID3D12CommandAllocator *, ID3D12PipelineState *)
HL(void, ClearState, L_ClearState, List *, ID3D12PipelineState *)
HL(void, Draw, L_DrawInstanced, List *, UINT, UINT, UINT, UINT)
HL(void, DrawIx, L_DrawIndexedInstanced, List *, UINT, UINT, UINT, INT, UINT)
HL(void, CopyBuf, L_CopyBufferRegion, List *, ID3D12Resource *, UINT64, ID3D12Resource *, UINT64, UINT64)
HL(void, CopyRes, L_CopyResource, List *, ID3D12Resource *, ID3D12Resource *)
HL(void, SetPso, L_SetPipelineState, List *, ID3D12PipelineState *)
HL(void, SetHeaps, L_SetDescriptorHeaps, List *, UINT, ID3D12DescriptorHeap *const *)
HL(void, SetRoot, L_SetGraphicsRootSignature, List *, ID3D12RootSignature *)
HL(void, SetTable, L_SetGraphicsTable, List *, UINT, Gpu)
HL(void, SetRootCbv, L_SetGraphicsCBV, List *, UINT, D3D12_GPU_VIRTUAL_ADDRESS)
HL(void, SetRootSrv, L_SetGraphicsSRV, List *, UINT, D3D12_GPU_VIRTUAL_ADDRESS)
HL(void, SetIb, L_IASetIndexBuffer, List *, const D3D12_INDEX_BUFFER_VIEW *)
HL(void, SetVb, L_IASetVertexBuffers, List *, UINT, UINT, const D3D12_VERTEX_BUFFER_VIEW *)
HL(void, Bundle, L_ExecuteBundle, List *, List *)
HL(void, Mesh, L_DispatchMesh, List *, UINT, UINT, UINT)
HL(void, Indirect, L_ExecuteIndirect, List *, ID3D12CommandSignature *, UINT, ID3D12Resource *, UINT64, ID3D12Resource *, UINT64)
H(HRESULT, Present, IDXGISwapChain *, UINT, UINT)
H(HRESULT, Present1, IDXGISwapChain *, UINT, UINT, const DXGI_PRESENT_PARAMETERS *)
H(HRESULT, Chain, IDXGIFactory *, IUnknown *, DXGI_SWAP_CHAIN_DESC *, IDXGISwapChain **)
H(HRESULT, ChainHwnd, IDXGIFactory2 *, IUnknown *, HWND, const DXGI_SWAP_CHAIN_DESC1 *, const DXGI_SWAP_CHAIN_FULLSCREEN_DESC *, IDXGIOutput *,
  IDXGISwapChain1 **)
H(HRESULT, ChainComp, IDXGIFactory2 *, IUnknown *, const DXGI_SWAP_CHAIN_DESC1 *, IDXGIOutput *, IDXGISwapChain1 **)

struct Lock {
    SRWLOCK l = SRWLOCK_INIT;
};

struct Rd {
    Lock &k;

    Rd(Lock &x) : k(x) { AcquireSRWLockShared(&k.l); }

    ~Rd() { ReleaseSRWLockShared(&k.l); }
};

struct Wr {
    Lock &k;

    Wr(Lock &x) : k(x) { AcquireSRWLockExclusive(&k.l); }

    ~Wr() { ReleaseSRWLockExclusive(&k.l); }
};

// ---- for the log ----
static const char IDLE[] = "idle";
static u64 micros();

static struct {   // see health.inl
    std::atomic<u64> pictures, skipped, since, last, gap, own, ownMost, modsAt;
    std::atomic<bool> device, chain, up;
    std::atomic<const char *> stage{ IDLE }, finding{ IDLE };   // what the loader is doing for the picture, and for Windseal
} g_beat;

struct Stage {
    std::atomic<const char *> &a;
    const char *was;

    Stage(std::atomic<const char *> &x, const char *now) : a(x), was(x.exchange(now)) {}

    ~Stage() { a = was; }
};

enum { T_DRAWS, T_NOPIPE, T_NOID, T_MOD, T_DROPPED, T_COUNT };
static std::atomic<u64> g_tally[T_COUNT];   // each list counts for itself and adds it here when it's closed, so threads don't wait for each other

// ---- frames: what the graphics card has finished ----
static std::atomic<u64> g_now{ 1 };
static ComPtr<ID3D12Fence> g_done;

static u64 doneFrame() { return g_done ? g_done->GetCompletedValue() : 0; }

struct Ring {   // descriptors handed out in blocks and used again once the frames that saw them are over
    static const UINT CHUNK = 256;
    Cpu cpu{};
    Gpu gpu{};
    UINT inc = 0, count = 0, cur = 0;
    std::vector<u64> stamp;
    Lock l;

    void init(Cpu c, Gpu g, UINT i, UINT n) {
        cpu = c;
        gpu = g;
        inc = i;
        count = n / CHUNK * CHUNK;
        stamp.assign(count / CHUNK, 0);
        cur = 0;
    }

    bool take(UINT n, Cpu *c, Gpu *g) {
        if (!n || n > count)
            return false;
        Wr w(l);
        UINT at = cur + n > count ? 0 : cur, a = at / CHUNK, b = (at + n - 1) / CHUNK;
        u64 done = doneFrame(), now = g_now;
        bool shared = at && at % CHUNK;
        for (UINT k = a; k <= b; k++)
            if (!(k == a && shared) && stamp[k] && done < stamp[k])
                return false;
        for (UINT k = a; k <= b; k++)
            stamp[k] = now + 3;
        cur = at + n;
        c->ptr = cpu.ptr + (SIZE_T)at * inc;
        g->ptr = gpu.ptr + (u64)at * inc;
        return true;
    }
};

// ---- the game's big tables ----
struct Views;

struct Big {
    Views *views;
    ID3D12DescriptorHeap *heap;
    SIZE_T cpu, end;
    u64 gpu, gend;
    UINT inc, count;
    ComPtr<ID3D12DescriptorHeap> twin;
    Cpu tw;
    Ring ring;
    std::atomic<bool> live{ true };
};

static std::atomic<Big *> g_big[64];
static const UINT EXTRA = 0x20000, MOST = 1000000, LEAST = 0x2000;   // room for mods; what every graphics card takes; less is no use
static Big g_noBig{};   // marks a place that is free again

static Big *bigAt(SIZE_T c) {
    for (auto &b : g_big) {
        Big *x = b.load(std::memory_order_acquire);
        if (!x)
            break;
        if (c >= x->cpu && c < x->end && x->live)
            return x;
    }
    return nullptr;
}

static Big *bigOf(ID3D12DescriptorHeap *h) {
    for (auto &b : g_big) {
        Big *x = b.load(std::memory_order_acquire);
        if (!x)
            break;
        if (x->heap == h && x->live)
            return x;
    }
    return nullptr;
}

static Cpu twinOf(Big *b, SIZE_T c) { return { b->tw.ptr + (c - b->cpu) }; }

// ---- told when a thing of the game's is gone ----
static const GUID GONE = { 0x3f1c7a52, 0x6b1e, 0x4e0d, { 0x9a, 0x57, 0x21, 0x8c, 0x66, 0x0f, 0xd4, 0x1b } };

struct Gone : IUnknown {
    std::atomic<ULONG> n{ 1 };
    void (*f)(void *);
    void *p;

    Gone(void (*a)(void *), void *b) : f(a), p(b) {}

    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID r, void **o) override {
        if (r == __uuidof(IUnknown)) {
            *o = this;
            AddRef();
            return S_OK;
        }
        *o = 0;
        return E_NOINTERFACE;
    }

    ULONG STDMETHODCALLTYPE AddRef() override { return ++n; }

    ULONG STDMETHODCALLTYPE Release() override {
        ULONG k = --n;
        if (!k) {
            f(p);
            delete this;
        }
        return k;
    }
};

static void whenGone(ID3D12Object *o, void (*f)(void *), void *p) {
    Gone *g = new Gone(f, p);
    if (FAILED(o->SetPrivateDataInterface(GONE, g)))
        g->p = nullptr;
    g->Release();
}

// ---- which picture is behind each entry of the game's tables (for exporting) ----
struct View {
    ID3D12Resource *res;
    UINT gen;
    USHORT fmt;
    BYTE mip, kind;
};   // kind 1 = a plain 2D picture

struct Views {
    ID3D12DescriptorHeap *heap;
    SIZE_T cpu, end;
    UINT inc;
    std::vector<View> v;
    Big *big = nullptr;
};

static Lock g_vl;
static std::map<SIZE_T, Views *> g_views;
static std::atomic<u64> g_viewsEpoch{ 1 };
static Lock g_tl;
static std::unordered_map<ID3D12Resource *, UINT> g_live;
static UINT g_gen;

static Views *viewsAt(SIZE_T c) {
    static thread_local Views *last[3];
    static thread_local u64 ep;
    static thread_local UINT at;
    u64 e = g_viewsEpoch.load(std::memory_order_acquire);
    if (ep != e) {
        ep = e;
        last[0] = last[1] = last[2] = nullptr;
    }
    for (auto *x : last)
        if (x && c >= x->cpu && c < x->end)
            return x;
    Rd r(g_vl);
    auto i = g_views.upper_bound(c);
    if (i == g_views.begin())
        return nullptr;
    Views *x = std::prev(i)->second;
    if (c >= x->end)
        return nullptr;
    last[at++ % 3] = x;
    return x;
}

static void heapGone(void *p) {
    if (!p)
        return;
    Views *x = (Views *)p;
    {
        Wr w(g_vl);
        auto i = g_views.find(x->cpu);
        if (i != g_views.end() && i->second == x)
            g_views.erase(i);
        g_viewsEpoch++;
    }
    if (Big *b = x->big) {
        b->live = false;
        b->views = nullptr;
        for (auto &s : g_big) {
            Big *q = b;
            if (s.compare_exchange_strong(q, &g_noBig))
                break;
        }
        b->twin.Reset();
        b->ring.stamp = {};
        b->ring.count = 0;
    }   // the small rest stays: a list may still point at it
    delete x;
}

static Views *noteHeap(ID3D12DescriptorHeap *h, UINT n, UINT inc, Big *big) {
    auto *x = new Views{ h, h->GetCPUDescriptorHandleForHeapStart().ptr };
    x->inc = inc;
    x->end = x->cpu + (SIZE_T)n * inc;
    x->v.resize(n);
    x->big = big;
    {
        Wr w(g_vl);
        g_views[x->cpu] = x;
        g_viewsEpoch++;
    }
    whenGone(h, heapGone, x);
    return x;
}

static void texGone(void *p) {
    if (p) {
        Wr w(g_tl);
        g_live.erase((ID3D12Resource *)p);
    }
}

static UINT liveGen(ID3D12Resource *r) {
    {
        Rd k(g_tl);
        auto i = g_live.find(r);
        if (i != g_live.end())
            return i->second;
    }
    UINT g;
    {
        Wr k(g_tl);
        g = g_live[r] = ++g_gen;
    }
    whenGone(r, texGone, r);
    return g;
}

static void noteView(SIZE_T c, ID3D12Resource *r, const D3D12_SHADER_RESOURCE_VIEW_DESC *d) {
    Views *x = viewsAt(c);
    if (!x)
        return;
    View v = {};
    if (r) {
        D3D12_RESOURCE_DESC q = r->GetDesc();
        if (q.Dimension == D3D12_RESOURCE_DIMENSION_TEXTURE2D && q.DepthOrArraySize == 1 &&
            (!d || d->ViewDimension == D3D12_SRV_DIMENSION_TEXTURE2D || d->ViewDimension == D3D12_SRV_DIMENSION_TEXTURE2DARRAY))
            v = { r, liveGen(r), (USHORT)(d && d->Format ? d->Format : q.Format), (BYTE)(d ? d->Texture2D.MostDetailedMip : 0), 1 };
    }
    x->v[(c - x->cpu) / x->inc] = v;
}

static void copyViews(SIZE_T to, SIZE_T from, UINT n) {
    Views *a = viewsAt(to);
    if (!a)
        return;
    size_t i = (to - a->cpu) / a->inc;
    n = (UINT)std::min<size_t>(n, a->v.size() - i);
    Views *b = viewsAt(from);
    if (!b) {
        memset((void *)&a->v[i], 0, n * sizeof(View));
        return;
    }
    size_t j = (from - b->cpu) / b->inc;
    n = (UINT)std::min<size_t>(n, b->v.size() - j);
    memmove((void *)&a->v[i], &b->v[j], n * sizeof(View));
}

// ---- buffers, and the checksum of what the game put in them: that is how a mesh is known ----
struct Seg {
    u64 len;
    UINT crc;
};

struct ReadId {   // a mesh whose ID comes from reading it back from the graphics card
    UINT size, step, id;
    u64 turn;
};

struct Buf {
    ID3D12Resource *res;
    u64 va, width;
    D3D12_HEAP_TYPE heap;
    BYTE *map;
    std::map<u64, Seg> segs;
    std::unordered_map<u64, UINT> ids;
    std::map<u64, ReadId> read;
};

static Lock g_bl;
static std::map<u64, Buf *> g_byVa;
static std::unordered_map<ID3D12Resource *, Buf *> g_byRes;

static void bufGone(void *p) {
    if (!p)
        return;
    Buf *b = (Buf *)p;
    Wr w(g_bl);
    auto i = g_byRes.find(b->res);
    if (i != g_byRes.end() && i->second == b)
        g_byRes.erase(i);
    auto v = g_byVa.find(b->va);
    if (v != g_byVa.end() && v->second == b)
        g_byVa.erase(v);
    delete b;
}

static void noteRes(void **pp) {
    if (!pp || !*pp || t_own)
        return;
    ComPtr<ID3D12Resource> r;
    if (FAILED(((IUnknown *)*pp)->QueryInterface(IID_PPV_ARGS(&r))))
        return;
    D3D12_RESOURCE_DESC d = r->GetDesc();
    if (d.Dimension != D3D12_RESOURCE_DIMENSION_BUFFER)
        return;
    D3D12_HEAP_PROPERTIES hp = {};
    if (FAILED(r->GetHeapProperties(&hp, 0)))
        return;
    auto *b = new Buf{ r.Get(), r->GetGPUVirtualAddress(), d.Width, hp.Type, nullptr };
    if (hp.Type == D3D12_HEAP_TYPE_UPLOAD) {
        D3D12_RANGE none = {};
        r->Map(0, &none, (void **)&b->map);
    }
    {
        Wr w(g_bl);
        g_byRes[b->res] = b;
        if (b->va)
            g_byVa[b->va] = b;
    }
    whenGone(r.Get(), bufGone, b);
}

static Buf *bufAt(u64 va) {
    auto i = g_byVa.upper_bound(va);
    if (i == g_byVa.begin())
        return nullptr;
    --i;
    Buf *b = i->second;
    return va < b->va + b->width ? b : nullptr;
}   // under g_bl

static void copied(ID3D12Resource *dst, u64 at, ID3D12Resource *src, u64 from, u64 n) {
    BYTE *p = nullptr;
    {
        Rd r(g_bl);
        auto s = g_byRes.find(src), d = g_byRes.find(dst);
        if (d == g_byRes.end() || d->second->heap != D3D12_HEAP_TYPE_DEFAULT)
            return;
        if (s != g_byRes.end() && s->second->map && from + n <= s->second->width)
            p = s->second->map + from;
    }
    UINT c = p && n >= 24 && n <= (64u << 20) ? crc32cStream(0, p, (size_t)n) : 0;
    if (p && !(n >= 24 && n <= (64u << 20)))
        p = nullptr;
    Wr w(g_bl);
    auto d = g_byRes.find(dst);
    if (d == g_byRes.end())
        return;
    Buf *b = d->second;
    auto i = b->segs.lower_bound(at);
    if (i != b->segs.begin()) {
        auto k = std::prev(i);
        if (k->first + k->second.len > at)
            i = k;
    }
    while (i != b->segs.end() && i->first < at + n)
        i = b->segs.erase(i);
    if (b->segs.size() > 20000)
        b->segs.clear();
    if (p)
        b->segs[at] = { n, c };
    b->ids.clear();
    for (auto k = b->read.begin(); k != b->read.end() && k->first < at + n;)
        k = k->first + k->second.size > at ? b->read.erase(k) : std::next(k);
}

// 3DMigoto's mesh ID: the bytes from here to the end of the buffer, then the description DirectX 11 would have had
static UINT meshId(u64 va, UINT size, DXGI_FORMAT f) {
    if (!va || !size)
        return 0;
    UINT step = f == DXGI_FORMAT_R32_UINT ? 4 : 2;
    {
        Rd r(g_bl);
        Buf *b = bufAt(va);
        if (!b || b->segs.empty())
            return 0;
        auto i = b->ids.find((va - b->va) << 2 | step >> 1);
        if (i != b->ids.end())
            return i->second;
    }
    Wr w(g_bl);
    Buf *b = bufAt(va);
    if (!b)
        return 0;
    u64 off = va - b->va, end = off;
    UINT c = 0;
    UINT id = 0;
    u64 one = 0;
    UINT oneCrc = 0;
    for (auto i = b->segs.find(off); i != b->segs.end() && i->first == end; ++i) {
        c = end == off ? i->second.crc : crc32cJoin(c, i->second.crc, i->second.len);
        end += i->second.len;
        if (end == off + size) {
            one = size;
            oneCrc = c;
        }
        if (end == b->width)
            break;
    }
    u64 n = end == b->width ? end - off : one ? one : 0;
    if (n) {
        UINT d[6] = { (UINT)n, 1, 2, 0, 0, step };
        id = crc32c(end == b->width ? c : oneCrc, d, sizeof d);
    }   // a mesh inside a shared buffer: only its own part
    else if (auto k = b->read.find(off); k != b->read.end() && k->second.size == size && k->second.step == step)
        id = k->second.id;
    b->ids[off << 2 | step >> 1] = id;
    return id;
}

// ---- root signatures: where t0, t1... of a shader are ----
struct Place {
    BYTE kind = 0;
    BYTE param = 0;
    UINT off = 0;
};   // 1 in a table, 2 set by address

struct Root {
    Place srv[2][128], cbv[2][14];
    UINT size[64] = {};
};   // [0] vertex, [1] pixel shader; size 0 = no table, or one without an end

static Lock g_rl;
static std::unordered_map<ID3D12RootSignature *, Root *> g_roots;
static PFN_D3D12_CREATE_VERSIONED_ROOT_SIGNATURE_DESERIALIZER g_deser;

static void noteRoot(ID3D12RootSignature *rs, const void *blob, SIZE_T n) {
    ComPtr<ID3D12VersionedRootSignatureDeserializer> ds;
    const D3D12_VERSIONED_ROOT_SIGNATURE_DESC *v = 0;
    if (!g_deser || FAILED(g_deser(blob, n, IID_PPV_ARGS(&ds))) || FAILED(ds->GetRootSignatureDescAtVersion(D3D_ROOT_SIGNATURE_VERSION_1_1, &v)) || !v)
        return;
    auto *r = new Root();
    auto &d = v->Desc_1_1;
    for (UINT p = 0; p < d.NumParameters && p < 64; p++) {
        auto &q = d.pParameters[p];
        bool see[2] = { q.ShaderVisibility == D3D12_SHADER_VISIBILITY_ALL || q.ShaderVisibility == D3D12_SHADER_VISIBILITY_VERTEX,
                        q.ShaderVisibility == D3D12_SHADER_VISIBILITY_ALL || q.ShaderVisibility == D3D12_SHADER_VISIBILITY_PIXEL };
        auto put = [&](int s, bool cb, UINT reg, BYTE kind, UINT off) {
            if (see[s] && reg < (cb ? 14u : 128u))
                (cb ? r->cbv[s][reg] : r->srv[s][reg]) = { kind, (BYTE)p, off };
        };
        if (q.ParameterType == D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE) {
            UINT at = 0;
            bool open = false;
            for (UINT i = 0; i < q.DescriptorTable.NumDescriptorRanges; i++) {
                auto &g = q.DescriptorTable.pDescriptorRanges[i];
                UINT o = g.OffsetInDescriptorsFromTableStart == D3D12_DESCRIPTOR_RANGE_OFFSET_APPEND ? at : g.OffsetInDescriptorsFromTableStart;
                bool cb = g.RangeType == D3D12_DESCRIPTOR_RANGE_TYPE_CBV;
                if (g.RegisterSpace == 0 && (cb || g.RangeType == D3D12_DESCRIPTOR_RANGE_TYPE_SRV))
                    for (UINT k = 0; k < std::min(g.NumDescriptors, 128u); k++)
                        for (int s = 0; s < 2; s++)
                            put(s, cb, g.BaseShaderRegister + k, 1, o + k);
                if (g.NumDescriptors > 8192)
                    open = true;
                else {
                    at = o + g.NumDescriptors;
                    r->size[p] = std::max(r->size[p], at);
                }
            }
            if (open)
                r->size[p] = 0;
        } else if (q.ParameterType != D3D12_ROOT_PARAMETER_TYPE_32BIT_CONSTANTS && q.ParameterType != D3D12_ROOT_PARAMETER_TYPE_UAV &&
                   q.Descriptor.RegisterSpace == 0)
            for (int s = 0; s < 2; s++)
                put(s, q.ParameterType == D3D12_ROOT_PARAMETER_TYPE_CBV, q.Descriptor.ShaderRegister, 2, 0);
    }
    Wr w(g_rl);
    g_roots[rs] = r;
}

static Root *rootOf(ID3D12RootSignature *rs) {
    Rd r(g_rl);
    auto i = g_roots.find(rs);
    return i == g_roots.end() ? nullptr : i->second;
}

// ---- pipelines, and the replaced vertex shaders of ShaderFixes_DX12 ----
struct Fix {
    std::vector<BYTE> code;
    std::vector<UINT> reads;
};

struct Kept {
    D3D12_GRAPHICS_PIPELINE_STATE_DESC d{};
    std::vector<BYTE> stream;
    std::vector<std::unique_ptr<BYTE[]>> mem;
    ComPtr<ID3D12RootSignature> root;

    template <class T> const T *own(const T *p, size_t n) {
        if (!p || !n)
            return nullptr;
        mem.emplace_back(new BYTE[n * sizeof(T)]);
        memcpy(mem.back().get(), p, n * sizeof(T));
        return (const T *)mem.back().get();
    }
};

struct Elem {
    char sem[32];
    UINT idx, fmt, slot, off, rate;
};

struct Look {   // all of a pipeline but its shaders and what comes in, to make one like it in a plain colour
    D3D12_GRAPHICS_PIPELINE_STATE_DESC d{};
    ComPtr<ID3D12RootSignature> root;
};

static const int COLOURS = 6;   // yellow, pink, green, orange, blue, purple: tint_shaders.h

struct Tint {
    std::atomic<int> state{ 0 };   // 1 being made, 2 there, 3 can't be
    ComPtr<ID3D12PipelineState> pso;
};

struct Pipe {
    std::unique_ptr<Look> look;
    Tint tint[2][COLOURS];   // [with the mod's vertex shader][which colour]
    std::vector<Elem> in;
    std::vector<UINT> psReads;
    u64 vs = 0, ps = 0;
    bool bones = false;
    const Fix *fix = nullptr;
    std::vector<UINT> needs;
    std::unique_ptr<Kept> kept;
    std::atomic<int> state{ 0 };
    ComPtr<ID3D12PipelineState> made;
};

static Lock g_pl;
static std::unordered_map<ID3D12PipelineState *, Pipe *> g_pipes;
static std::atomic<UINT> g_made[4];   // how many pipelines were seen being made: described whole, as a stream, and both of those from the game's cache
static std::unordered_map<ID3D12PipelineState *, std::string> g_lost;   // pipelines whose draws can't be followed, and why. Under g_pl
static std::unordered_map<u64, Fix> g_fixes;

static std::vector<UINT> reads(const void *p, size_t n) {   // which t numbers a DXIL shader reads, from its PSV0 part
    std::vector<UINT> r;
    auto *b = (const BYTE *)p;
    auto u = [&](size_t i) {
        return i + 4 <= n ? *(const UINT *)(b + i) : 0u;
    };
    if (n < 40 || memcmp(b, "DXBC", 4))
        return r;
    for (UINT i = 0, k = u(28); i < k && i < 64; i++) {
        size_t o = u(32 + 4 * i);
        if (o + 8 > n || memcmp(b + o, "PSV0", 4))
            continue;
        size_t q = o + 8;
        UINT ri = u(q), nr = u(q + 4 + ri);
        if (!nr || nr > 4096)
            break;
        UINT rs = u(q + 8 + ri);
        if (rs < 16)
            break;
        for (UINT z = 0; z < nr; z++) {
            size_t e = q + 12 + ri + (size_t)rs * z;
            UINT t = u(e), sp = u(e + 4), lo = u(e + 8), hi = u(e + 12);
            if (t >= 3 && t <= 5 && !sp)
                for (UINT x = lo; x <= hi && x < 128; x++)
                    r.push_back(x);
        }
        break;
    }
    return r;
}

static void fixesIn(const std::wstring &dir) {
    WIN32_FIND_DATAW d;
    HANDLE h = FindFirstFileW((dir + L"\\*-vs.dxil").c_str(), &d);
    if (h == INVALID_HANDLE_VALUE)
        return;
    do {
        u64 id = wcstoull(d.cFileName, 0, 16);
        Fix f;
        if (id && !g_fixes.count(id) && readFile(dir + L"\\" + d.cFileName, f.code) && f.code.size() > 32 && !memcmp(f.code.data(), "DXBC", 4)) {
            f.reads = reads(f.code.data(), f.code.size());
            g_fixes[id] = std::move(f);
        }
    } while (FindNextFileW(h, &d));
    FindClose(h);
}

// a mod can bring its own, in a folder of that name. Mods that are off count too: they may be switched on while the game runs, and a shader is only used by a
// mod that draws
static void fixesUnder(const std::wstring &at, int depth) {
    WIN32_FIND_DATAW d;
    HANDLE h = FindFirstFileW((at + L"\\*").c_str(), &d);
    if (h == INVALID_HANDLE_VALUE)
        return;
    do {
        std::wstring n = d.cFileName;
        if (!(d.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) || n == L"." || n == L"..")
            continue;
        if (!_wcsicmp(n.c_str(), L"ShaderFixes_DX12"))
            fixesIn(at + L"\\" + n);
        else if (depth < 8)
            fixesUnder(at + L"\\" + n, depth + 1);
    } while (FindNextFileW(h, &d));
    FindClose(h);
}

static void loadFixes() {
    fixesIn(g_modsDir + L"\\ShaderFixes_DX12");
    fixesUnder(g_modsDir + L"\\Mods", 0);
    say("%zu replacement vertex shaders", g_fixes.size());
}

#include "tint.inl"

static void notePipe(void **pp, const D3D12_SHADER_BYTECODE &vs, const D3D12_SHADER_BYTECODE &ps, const D3D12_INPUT_LAYOUT_DESC &il,
                     const std::function<void(Kept &)> &keep, bool whole = true, const D3D12_GRAPHICS_PIPELINE_STATE_DESC *desc = nullptr) {
    if (!pp || !*pp || t_own)
        return;
    ComPtr<ID3D12PipelineState> s;
    if (FAILED(((IUnknown *)*pp)->QueryInterface(IID_PPV_ARGS(&s))))
        return;
    auto *p = new Pipe();
    if (vs.pShaderBytecode)
        p->vs = shaderHash(vs.pShaderBytecode, vs.BytecodeLength);
    if (ps.pShaderBytecode) {
        p->ps = shaderHash(ps.pShaderBytecode, ps.BytecodeLength);
        p->psReads = reads(ps.pShaderBytecode, ps.BytecodeLength);
    }
    for (UINT k = 0; il.pInputElementDescs && k < il.NumElements && k < 16; k++) {
        auto &q = il.pInputElementDescs[k];
        Elem x = {};
        strncpy_s(x.sem, q.SemanticName, 31);
        x.idx = q.SemanticIndex;
        x.fmt = q.Format;
        x.slot = q.InputSlot;
        x.off = q.AlignedByteOffset;
        x.rate = q.InstanceDataStepRate;
        p->in.push_back(x);
        p->bones |= !_stricmp(x.sem, "BLENDWEIGHT");
    }
    auto f = g_fixes.find(p->vs);
    if (whole && f != g_fixes.end()) {
        p->fix = &f->second;
        auto was = reads(vs.pShaderBytecode, vs.BytecodeLength);
        for (UINT t : f->second.reads)
            if (std::find(was.begin(), was.end(), t) == was.end())
                p->needs.push_back(t);
        p->kept = std::make_unique<Kept>();
        keep(*p->kept);
    }
    if (desc)
        keepLook(p, *desc);
    Wr w(g_pl);
    g_lost.erase(s.Get());
    g_pipes[s.Get()] = p;   // an old one stays: a list may still point at it, and they are small
}

static void ownInput(Kept &k, D3D12_INPUT_LAYOUT_DESC &il) {
    auto *e = (D3D12_INPUT_ELEMENT_DESC *)k.own(il.pInputElementDescs, il.NumElements);
    for (UINT i = 0; e && i < il.NumElements; i++)
        e[i].SemanticName = k.own(e[i].SemanticName, strlen(e[i].SemanticName) + 1);
    il.pInputElementDescs = e;
}

static void ownCode(Kept &k, D3D12_SHADER_BYTECODE &c) { c.pShaderBytecode = k.own((const BYTE *)c.pShaderBytecode, c.BytecodeLength); }

static void keepDesc(Kept &k, const D3D12_GRAPHICS_PIPELINE_STATE_DESC &d) {
    k.d = d;
    k.root = d.pRootSignature;
    k.d.VS = {};
    ownCode(k, k.d.PS);
    ownCode(k, k.d.DS);
    ownCode(k, k.d.HS);
    ownCode(k, k.d.GS);
    ownInput(k, k.d.InputLayout);
    k.d.StreamOutput = {};
    k.d.CachedPSO = {};
}

static void lose(void **pp, const std::string &why) {   // also when an older pipeline had the same address: its shaders aren't in use there any more
    ComPtr<ID3D12PipelineState> s;
    if (!pp || !*pp || FAILED(((IUnknown *)*pp)->QueryInterface(IID_PPV_ARGS(&s))))
        return;
    warnOnce("lost" + why, "a pipeline that can't be followed: %s", why.c_str());
    Wr w(g_pl);
    g_pipes.erase(s.Get());
    g_lost[s.Get()] = why;
}

static void noteStream(void **pp, const D3D12_PIPELINE_STATE_STREAM_DESC *d) {
    if (!d || !d->pPipelineStateSubobjectStream || t_own)
        return;
    UINT odd = ~0u;
    auto ps = parts(d->pPipelineStateSubobjectStream, d->SizeInBytes, &odd);
    bool compute = false, mesh = false;
    auto *b = (const BYTE *)d->pPipelineStateSubobjectStream;
    D3D12_SHADER_BYTECODE v{}, p{};
    D3D12_INPUT_LAYOUT_DESC il{};
    for (auto &x : ps) {
        if (x.type == 12)
            il = *(const D3D12_INPUT_LAYOUT_DESC *)(b + x.at);
        if (x.type == 1)
            v = *(const D3D12_SHADER_BYTECODE *)(b + x.at);
        if (x.type == 2)
            p = *(const D3D12_SHADER_BYTECODE *)(b + x.at);
        compute |= x.type == 6;
        mesh |= x.type == 25;
    }
    if (odd != ~0u)
        sayOnce("odd" + std::to_string(odd), "a pipeline has a part of kind %u, which isn't known; read up to there: %zu parts, %s vertex shader", odd, ps.size(),
                v.pShaderBytecode ? "with its" : "no");
    if (!v.pShaderBytecode) {
        if (!compute)
            lose(pp, mesh ? "drawn with a mesh shader" : odd != ~0u ? "it has a part of kind " + std::to_string(odd) : ps.empty() ? "it couldn't be read" : "no vertex shader in it");
        return;
    }
    notePipe(pp, v, p, il, [&](Kept &k) {
        k.stream.assign(b, b + d->SizeInBytes);
        for (auto &x : ps) {
            BYTE *q = k.stream.data() + x.at;
            if (x.type == 0)
                k.root = *(ID3D12RootSignature **)q;
            if ((x.type >= 2 && x.type <= 5))
                ownCode(k, *(D3D12_SHADER_BYTECODE *)q);
            if (x.type == 1 || x.type == 19)
                memset(q, 0, 16);
            if (x.type == 7)
                memset(q, 0, sizeof(D3D12_STREAM_OUTPUT_DESC));
            if (x.type == 12)
                ownInput(k, *(D3D12_INPUT_LAYOUT_DESC *)q);
            if (x.type == 22)
                memset(q, 0, PART[22].size);
        }
    }, odd == ~0u);
}

static void makeFixed(Pipe *p) {   // the game's pipeline with the mod's vertex shader
    Kept &k = *p->kept;
    D3D12_SHADER_BYTECODE vs = { p->fix->code.data(), p->fix->code.size() };
    HRESULT hr;
    if (k.stream.empty()) {
        k.d.VS = vs;
        hr = g_dev->CreateGraphicsPipelineState(&k.d, IID_PPV_ARGS(&p->made));
    } else {
        for (auto &x : parts(k.stream.data(), k.stream.size()))
            if (x.type == 1)
                *(D3D12_SHADER_BYTECODE *)(k.stream.data() + x.at) = vs;
        ComPtr<ID3D12Device2> d2;
        hr = g_dev->QueryInterface(IID_PPV_ARGS(&d2));
        D3D12_PIPELINE_STATE_STREAM_DESC sd = { k.stream.size(), k.stream.data() };
        if (SUCCEEDED(hr))
            hr = d2->CreatePipelineState(&sd, IID_PPV_ARGS(&p->made));
    }
    if (FAILED(hr))
        warn("replacement shader for vs %016llx not accepted (%s)", p->vs, errorText(hr).c_str());
    p->kept.reset();
    p->state = SUCCEEDED(hr) ? 2 : 3;
}

static Pipe *pipeOf(ID3D12PipelineState *s) {
    Rd r(g_pl);
    auto i = g_pipes.find(s);
    return i == g_pipes.end() ? nullptr : i->second;
}

// ---- what each command list has set ----
struct Job {
    std::shared_ptr<GpuShader> g;
    Gpu table;
    UINT x, y, z;
    std::vector<std::shared_ptr<GpuRes>> uav;
};

struct St {
    ID3D12PipelineState *pso = nullptr;
    Pipe *pipe = nullptr;
    ID3D12RootSignature *rs = nullptr;
    Root *root = nullptr;
    Big *big = nullptr;
    u64 arg[64] = {};
    D3D12_INDEX_BUFFER_VIEW ib{};
    bool hasIb = false;
    D3D12_VERTEX_BUFFER_VIEW vb[16] = {};
    UINT id = 0;
    bool idKnown = false;
    std::vector<Job> jobs;

    struct ArgCopy {
        ComPtr<ID3D12Resource> res;
        u64 at;
        UINT ib;
    };

    std::vector<ArgCopy> argCopies;
    UINT n[T_COUNT] = {};
    void *fn[L_COUNT] = {}, *kept[L_COUNT] = {};   // the list's own functions: in use now, and as last seen

    void clear() {
        void *a[L_COUNT], *b[L_COUNT];
        for (int i = 0; i < T_COUNT; i++)
            if (n[i])
                g_tally[i] += n[i];
        memcpy(a, fn, sizeof a);
        memcpy(b, kept, sizeof b);
        *this = St();
        memcpy(fn, a, sizeof a);
        memcpy(kept, b, sizeof b);
    }
};

struct Shard {
    Lock l;
    std::unordered_map<List *, std::unique_ptr<St>> m;
};

static Shard g_st[32];

static St &stOf(List *l) {
    static thread_local List *last[4];
    static thread_local St *ls[4];
    static thread_local UINT at;
    for (int i = 0; i < 4; i++)
        if (last[i] == l)
            return *ls[i];
    Shard &s = g_st[((size_t)l >> 5) * 0x9E3779B97F4A7C15ull >> 59];
    St *r;
    {
        Rd k(s.l);
        auto i = s.m.find(l);
        r = i == s.m.end() ? nullptr : i->second.get();
    }
    if (!r) {
        Wr k(s.l);
        auto &p = s.m[l];
        if (!p)
            p = std::make_unique<St>();
        r = p.get();
    }
    last[at & 3] = l;
    ls[at++ & 3] = r;
    return *r;
}

static void *&ownFn(List *l, int slot) { return stOf(l).fn[slot]; }

// ---- mods ----
static Lock g_ml;
static std::shared_ptr<Mods> g_mods;
static std::vector<std::pair<u64, std::shared_ptr<Mods>>> g_old;
static std::atomic<bool> g_reload{ true };
static Ring g_mine;
static ComPtr<ID3D12DescriptorHeap> g_mineHeap;
static ComPtr<ID3D12Resource> g_iniTex;
static Cpu g_iniSrv;

void reloadMods() { g_reload = true; }

static bool ready(Section *s) {   // the game's own mesh is drawn until every file of the mod is there
    int r = s->ready;
    if (r == 2)
        return true;
    if (r == 3)
        return false;
    if (!r) {
        for (auto *x : s->uses)
            wantResource(x, g_mods);
        for (auto *x : s->shaders)
            wantShader(x, g_mods);
        s->ready = 1;
    }
    for (auto *x : s->uses)
        if (x->state < 2)
            return false;
    for (auto *x : s->shaders)
        if (x->state < 2)
            return false;
    bool bad = false;
    std::function<void(Section *, int)> look = [&](Section *q, int depth) {
        for (auto &c : q->cmds) {
            if ((c.k == Cmd::BindIb || c.k == Cmd::BindVb) && c.res && c.res->state != 2)
                bad = true;
            if (c.k == Cmd::RunList && depth < 16)
                look(c.list, depth + 1);
        }
    };
    look(s, 0);
    if (bad)
        warn("%s stays off: part of its mesh didn't load", s->name.c_str());
    else
        say("%s is ready", s->name.c_str());
    s->ready = bad ? 3 : 2;
    return !bad;
}

struct Caller {
    enum { Indexed, Plain, Indirect } k;

    UINT count, inst, first;
    INT base;
    UINT inst0;
    ID3D12CommandSignature *sig;
    UINT max;
    ID3D12Resource *args, *counts;
    UINT64 argOff, countOff;
};

struct Bind {
    BYTE stage;
    BYTE reg;
    std::shared_ptr<GpuRes> g;
    Cpu srv;
};

struct ShaderBinds {
    std::vector<std::pair<UINT, Cpu>> d;
    std::vector<std::shared_ptr<GpuRes>> uav, srv;

    struct Cb {
        int to, from, stage;
    };

    std::vector<Cb> cb;
};

struct Overlay {
    Shader *s;
    std::shared_ptr<GpuShader> g;
    Gpu table;
    UINT count, first;
};

struct Run {
    List *l = nullptr;
    St *s = nullptr;
    const Caller *c = nullptr;
    bool skip = false, bindsChanged = false, psoSet = false;
    int tint = 0;   // a colour, counted from 1: what's drawn is drawn once more in that colour
    std::vector<Bind> binds;
    std::shared_ptr<GpuRes> ib, vb[8];
    UINT vbSet = 0;
    bool ibSet = false, iaChanged = false;
    u64 patched = 0;
    int drawn = 0, dropped = 0;
    std::vector<Overlay> *over = nullptr;
    std::vector<Job> *jobs = nullptr;

    bool table(const ShaderBinds &b, Gpu *g) {
        Cpu c0;
        if (!g_mine.take(T_ALL, &c0, g)) {
            warnOnce("mine", "too many custom shaders in flight");
            return false;
        }
        auto at = [&](UINT i) {
            return Cpu{ c0.ptr + (SIZE_T)i * g_inc };
        };
        const auto T = D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV;
        g_dev->CopyDescriptorsSimple(T_ALL, c0, g_nullBlock, T);
        for (auto &x : b.d)
            g_dev->CopyDescriptorsSimple(1, at(x.first), x.second, T);
        for (auto &x : b.cb) {
            if (!s || !s->root)
                return false;
            Place p = s->root->cbv[x.stage][x.from];
            if (p.kind == 2) {
                u64 va = s->arg[p.param];
                Rd r(g_bl);
                Buf *f = bufAt(va);
                if (!f) {
                    warnOnce("cbv", "a shader's constants are in a buffer that wasn't seen being made");
                    return false;
                }
                D3D12_CONSTANT_BUFFER_VIEW_DESC d = { va, (UINT)(std::min<u64>(65536, f->va + f->width - va) & ~255ull) };
                if (!d.SizeInBytes)
                    return false;
                g_dev->CreateConstantBufferView(&d, at(T_CBV + x.to));
            } else if (p.kind == 1 && s->big) {
                u64 h = s->arg[p.param];
                if (h < s->big->gpu || h >= s->big->gend)
                    return false;
                g_dev->CopyDescriptorsSimple(1, at(T_CBV + x.to), { s->big->tw.ptr + (SIZE_T)(h - s->big->gpu) + (SIZE_T)p.off * g_inc }, T);
            } else {
                sayOnce("cbv0", "a mod wants constants (b%d) the game's shader doesn't have", x.from);
                return false;
            }
        }
        return true;
    }

    void shader(Shader *sh) {
        auto g = sh->gpu;
        if (!g || sh->state != 2)
            return;
        ShaderBinds b;
        ShaderBinds *was = cur;
        cur = &b;
        Shader *ws = curShader;
        curShader = sh;
        exec(sh->list->cmds, 1);
        exec(sh->list->post, 1);
        cur = was;
        curShader = ws;
    }

    ShaderBinds *cur = nullptr;
    Shader *curShader = nullptr;

    void bindShader(const Cmd &c) {
        UINT slot = c.k == Cmd::BindSrv ? T_SRV + c.idx : T_UAV + c.idx;
        cur->d.erase(std::remove_if(cur->d.begin(), cur->d.end(), [&](auto &x) { return x.first == slot; }), cur->d.end());
        if (c.iniparams) {
            cur->d.push_back({ slot, g_iniSrv });
            return;
        }
        if (!c.res || c.res->state != 2)
            return;
        auto g = c.res->gpu;
        Cpu h = c.k == Cmd::BindSrv ? g->srv : g->uav;
        if (!h.ptr)
            return;
        cur->d.push_back({ slot, h });
        if (c.k == Cmd::BindUav)
            cur->uav.push_back(g);
    }

    void exec(std::vector<Cmd> &v, int depth) {
        if (depth > 16)
            return;
        for (size_t i = 0; i < v.size();) {
            Cmd &c = v[i++];
            auto num = [&](int k) {
                return c.e[k] ? c.e[k]->eval() : 0.f;
            };
            switch (c.k) {
            case Cmd::If:
            case Cmd::ElseIf:
                if (!num(0))
                    i = c.jump;
                break;
            case Cmd::EndIf: i = c.jump; break;
            case Cmd::SetVar: c.var->v = num(0); break;
            case Cmd::SetIni: g_ini[c.idx][c.comp] = num(0); break;
            case Cmd::Skip: skip = true; break;
            case Cmd::RunList:
                if (c.half != 2)
                    exec(c.list->cmds, depth + 1);
                if (c.half != 1)
                    exec(c.list->post, depth + 1);
                break;
            case Cmd::RunShader: shader(c.shader); break;
            case Cmd::BindSrv:
                if (cur) {
                    bindShader(c);
                    break;
                }
                {
                    BYTE st = c.stage == 'v' ? 0 : c.stage == 'p' ? 1 : 2;
                    if (st == 2)
                        break;
                    binds.erase(std::remove_if(binds.begin(), binds.end(), [&](Bind &b) { return b.stage == st && b.reg == c.idx; }), binds.end());
                    if (c.iniparams)
                        binds.push_back({ st, (BYTE)c.idx, nullptr, g_iniSrv });
                    else if (c.res && c.res->state == 2)
                        binds.push_back({ st, (BYTE)c.idx, c.res->gpu, c.res->gpu->srv });
                    bindsChanged = true;
                }
                break;
            case Cmd::BindUav:
                if (cur)
                    bindShader(c);
                break;
            case Cmd::BindCb:
                if (cur) {
                    if (c.comp == 'v' || c.comp == 'p')
                        cur->cb.push_back({ c.idx, c.jump, c.comp == 'v' ? 0 : 1 });
                }
                break;
            case Cmd::BindVb:
                if (c.idx < 8) {
                    vb[c.idx] = c.res && c.res->state == 2 ? c.res->gpu : nullptr;
                    vbSet |= 1u << c.idx;
                    iaChanged = true;
                }
                break;
            case Cmd::BindIb:
                ib = c.res && c.res->state == 2 ? c.res->gpu : nullptr;
                ibSet = iaChanged = true;
                break;
            case Cmd::Dispatch:
                if (cur && jobs && curShader->gpu->compute) {
                    Job j;
                    j.g = curShader->gpu;
                    j.x = (UINT)num(0);
                    j.y = (UINT)num(1);
                    j.z = (UINT)num(2);
                    j.uav = cur->uav;
                    if (table(*cur, &j.table))
                        jobs->push_back(std::move(j));
                }
                break;
            case Cmd::DrawCaller:
                if (c_ok())
                    go(*this->c);
                break;
            case Cmd::Draw:
                if (cur) {
                    if (over) {
                        Overlay o = { curShader, curShader->gpu, {}, (UINT)num(0), (UINT)num(2) };
                        if (table(*cur, &o.table))
                            over->push_back(o);
                    } else
                        sayOnce("ovl" + curShader->name, "[%s] draws inside a game draw, which isn't supported yet", curShader->name.c_str());
                } else if (c_ok()) {
                    Caller k = {};
                    k.k = Caller::Plain;
                    k.count = (UINT)num(0);
                    k.first = (UINT)num(2);
                    k.inst = c.e[3] ? (UINT)num(1) : insts();
                    k.inst0 = c.e[3] ? (UINT)num(3) : this->c->inst0;
                    go(k);
                }
                break;
            case Cmd::DrawIndexed:
                if (c_ok()) {
                    Caller k = {};
                    k.k = Caller::Indexed;
                    k.count = (UINT)num(0);
                    k.first = (UINT)num(2);
                    k.base = (INT)num(3);
                    k.inst = c.e[1] ? (UINT)num(1) : insts();
                    k.inst0 = c.e[4] ? (UINT)num(4) : this->c->inst0;
                    go(k);
                }
                break;
            case Cmd::DrawAuto:
                if (c_ok()) {
                    Caller k = {};
                    k.k = Caller::Indexed;
                    k.inst = insts();
                    k.inst0 = this->c->inst0;
                    k.count =
                        ib ? (UINT)(ib->size / (ib->fmt == DXGI_FORMAT_R16_UINT ? 2 : 4)) : s->ib.SizeInBytes / (s->ib.Format == DXGI_FORMAT_R16_UINT ? 2 : 4);
                    go(k);
                }
                break;
            }
        }
    }

    bool c_ok() { return c && !cur; }

    UINT insts() { return c->k == Caller::Indirect ? 1 : std::max(1u, c->inst); }

    void go(const Caller &k) {
        if (iaChanged) {
            iaChanged = false;
            if (ibSet) {
                D3D12_INDEX_BUFFER_VIEW v = s->ib;
                if (ib)
                    v = { ib->va, (UINT)ib->size, ib->fmt == DXGI_FORMAT_R16_UINT ? DXGI_FORMAT_R16_UINT : DXGI_FORMAT_R32_UINT };
                o_SetIb(l, &v);
            }
            for (UINT i = 0; i < 8; i++)
                if (vbSet >> i & 1) {
                    D3D12_VERTEX_BUFFER_VIEW v = s->vb[i];
                    if (vb[i])
                        v = { vb[i]->va, (UINT)vb[i]->size, vb[i]->stride ? vb[i]->stride : v.StrideInBytes };
                    o_SetVb(l, i, 1, &v);
                }
        }
        if (bindsChanged && !tables()) {
            dropped++;
            return;
        }
        Pipe *p = s->pipe;
        if (p && p->fix && p->state == 2) {
            bool all = true;
            for (UINT t : p->needs) {
                bool f = false;
                for (auto &b : binds)
                    if (b.stage == 0 && b.reg == t)
                        f = true;
                if (!f)
                    all = false;
            }
            if (all != psoSet) {
                o_SetPso(l, all ? p->made.Get() : s->pso);
                psoSet = all;
            }
        }
        same(k);
        drawn++;
        if (tint && p && p->ps && tintState(p, psoSet, tint - 1) == 2) {
            o_SetPso(l, p->tint[psoSet][tint - 1].pso.Get());
            same(k);
            o_SetPso(l, psoSet ? p->made.Get() : s->pso);
        }
    }

    void same(const Caller &k) {
        if (k.k == Caller::Indexed)
            o_DrawIx(l, k.count, k.inst, k.first, k.base, k.inst0);
        else if (k.k == Caller::Plain)
            o_Draw(l, k.count, k.inst, k.first, k.inst0);
        else
            o_Indirect(l, k.sig, k.max, k.args, k.argOff, k.counts, k.countOff);
    }

    bool tables() {
        bindsChanged = false;
        Root *r = s->root;
        if (!r) {
            warnOnce("noroot", "a mesh is drawn with a root signature that wasn't seen being made");
            return binds.empty();
        }
        u64 want = 0;
        for (auto &b : binds) {
            Place p = r->srv[b.stage][b.reg];
            if (p.kind == 1 && r->size[p.param])
                want |= 1ull << p.param;
            else if (p.kind == 2 && b.g && b.g->buffer) {
                o_SetRootSrv(l, p.param, b.g->va);
                patched |= 1ull << p.param;
            } else {
                char k[40];
                sprintf_s(k, "nt%d%d", b.stage, b.reg);
                sayOnce(k, "%cs-t%d isn't used by the game's shader here, so it's left out", b.stage ? 'p' : 'v', b.reg);
            }
        }
        for (UINT p = 0; p < 64; p++) {
            bool now = want >> p & 1, had = patched >> p & 1;
            if (!now) {
                if (had && r->size[p]) {
                    o_SetTable(l, p, Gpu{ s->arg[p] });
                    patched &= ~(1ull << p);
                }
                continue;
            }
            Big *g = s->big;
            u64 h = s->arg[p];
            UINT n = r->size[p];
            if (!g || h < g->gpu || h >= g->gend) {
                warnOnce("nobig", "a mesh is drawn from a texture table that wasn't seen being made");
                return false;
            }
            n = (UINT)std::min<u64>(n, (g->gend - h) / g->inc);
            Cpu to;
            Gpu tg;
            if (!g->ring.take(n, &to, &tg)) {
                warnOnce("full", "no room for more changed texture tables: this wants %u places of %u", n, g->ring.count);
                return false;
            }
            const auto T = D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV;
            o_CopySimple(g_dev, n, to, { g->tw.ptr + (SIZE_T)(h - g->gpu) }, T);
            for (auto &b : binds) {
                Place q = r->srv[b.stage][b.reg];
                if (q.kind == 1 && q.param == p && q.off < n && b.srv.ptr)
                    o_CopySimple(g_dev, 1, { to.ptr + (SIZE_T)q.off * g->inc }, b.srv, T);
            }
            o_SetTable(l, p, tg);
            patched |= 1ull << p;
        }
        return true;
    }

    void back() {   // the game's own state, as if nothing happened
        if (psoSet)
            o_SetPso(l, s->pso);
        if (ibSet)
            o_SetIb(l, s->hasIb ? &s->ib : nullptr);
        for (UINT i = 0; i < 8; i++)
            if (vbSet >> i & 1)
                o_SetVb(l, i, 1, &s->vb[i]);
        Root *r = s->root;
        for (UINT p = 0; r && p < 64; p++)
            if (patched >> p & 1) {
                if (r->size[p])
                    o_SetTable(l, p, Gpu{ s->arg[p] });
                else
                    o_SetRootSrv(l, p, s->arg[p]);
            }
    }
};

static void barrier(List *l, ID3D12Resource *r, D3D12_RESOURCE_STATES a, D3D12_RESOURCE_STATES b) {
    D3D12_RESOURCE_BARRIER x = {};
    x.Transition = { r, D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES, a, b };
    l->ResourceBarrier(1, &x);
}

#include "hunt.inl"

static bool drawMods(List *l, St &s, const Caller &c, int tint) {
    Rd k(g_ml);
    Mods *m = g_mods.get();
    if (!m)
        return false;
    const std::vector<Section *> *by[3] = {};
    if (!m->byShader.empty()) {
        auto i = m->byShader.find(s.pipe->vs);
        if (i != m->byShader.end())
            by[0] = &i->second;
        if (s.pipe->ps) {
            i = m->byShader.find(s.pipe->ps);
            if (i != m->byShader.end())
                by[1] = &i->second;
        }
    }
    if (!m->byMesh.empty() && c.k != Caller::Plain && s.hasIb) {
        know(s);
        if (s.id) {
            auto i = m->byMesh.find(s.id);
            if (i != m->byMesh.end())
                by[2] = &i->second;
        } else
            s.n[T_NOID]++;
    }
    if (g_debug) {
        char q[24];
        sprintf_s(q, "id%08x", s.id);
        sayOnce(q, "seen: mesh %08x, %u bytes, vs %016llx ps %016llx, %s, mod %s", s.id, s.ib.SizeInBytes, s.pipe->vs, s.pipe->ps,
                c.k == Caller::Indirect ? "indirect" : "direct", by[2] ? "yes" : "no");
    }
    if (!by[0] && !by[1] && !by[2])
        return false;
    // the game records its lists on several threads, and a mod's variables are there only once: one modded draw at a time
    static std::mutex one;
    std::lock_guard<std::mutex> turn(one);
    Own own;
    Doing now("drawing with a mod", "mesh", s.id);
    Run r;
    std::vector<Section *> ran;
    r.l = l;
    r.s = &s;
    r.c = &c;
    r.jobs = &s.jobs;
    r.tint = tint;
    bool any = false;
    for (auto *v : by)
        if (v)
            for (Section *x : *v) {
                if (x->firstIndex >= 0 || x->indexCount >= 0) {
                    if (c.k == Caller::Indirect) {
                        sayOnce("part" + x->name, "%s: this mesh is drawn in a way that doesn't tell its parts apart, so the section is left out",
                                x->name.c_str());
                        continue;
                    }
                    if ((x->firstIndex >= 0 && (UINT)x->firstIndex != c.first) || (x->indexCount >= 0 && (UINT)x->indexCount != c.count))
                        continue;
                }
                if (!ready(x))
                    continue;
                if (s.pipe->fix && s.pipe->state != 2 && v == by[2]) {
                    int z = 0;
                    if (s.pipe->state.compare_exchange_strong(z, 1)) {
                        Pipe *p = s.pipe;
                        inBackground([p] { makeFixed(p); }, [p] { p->state = 3; }, "a replacement vertex shader");
                    }
                    if (s.pipe->state < 2)
                        continue;
                }
                Doing part("section", x->name.c_str());
                r.exec(x->cmds, 0);
                if (!x->post.empty())
                    ran.push_back(x);
                any = true;
            }
    if (!any)
        return false;
    const bool skip = r.skip;
    if (!skip)
        r.go(c);
    for (Section *x : ran)
        r.exec(x->post, 0);
    r.back();
    s.n[T_MOD] += r.drawn;
    s.n[T_DROPPED] += r.dropped;
    if (s.id && by[2]) {
        char q[24];
        sprintf_s(q, "dr%08x%d", s.id, r.drawn > 0);
        sayOnce(q, "mesh %08x (vs %016llx ps %016llx): %d mod draws, %d left out, game's own %s", s.id, s.pipe->vs, s.pipe->ps, r.drawn, r.dropped,
                skip ? "hidden" : "changed");
    }
    if (skip && !r.drawn && r.dropped)
        return false;   // better the game's mesh than none
    return true;
}

static bool draw(List *l, const Caller &c) {   // true = the game's draw is taken care of
    St &s = stOf(l);
    s.n[T_DRAWS]++;
    if (!s.pipe) {
        s.n[T_NOPIPE]++;
        if (askingWho())
            noteBlind(s, c.k == Caller::Indirect ? "indirect" : c.k == Caller::Indexed ? "indexed" : "plain", c.k == Caller::Indirect ? 0 : c.count);
        return false;
    }
    int tint = 0;
    if (hunting() && hunt(s, c, tint))   // first, so that Windseal still lists what's hidden
        return true;
    if (isHidden(s, c))
        return true;
    if (!tint)
        return drawMods(l, s, c, 0);
    if (drawMods(l, s, c, tint))
        return true;
    Own own;   // no mod has a part in it: the game's own draw, and the colour
    Run r;
    r.l = l;
    r.s = &s;
    r.c = &c;
    r.tint = tint;
    r.go(c);
    return true;
}

static void undo(List *l) {   // after a fault halfway: everything a mod can have changed goes back to what the game had set
    Own own;
    St &s = stOf(l);
    if (s.pso)
        o_SetPso(l, s.pso);
    o_SetIb(l, s.hasIb ? &s.ib : nullptr);
    o_SetVb(l, 0u, 8u, s.vb);
    Root *r = s.root;
    if (!r)
        return;
    for (UINT p = 0; p < 64; p++)
        if (r->size[p] && s.arg[p])
            o_SetTable(l, p, Gpu{ s.arg[p] });
    for (auto &stage : r->srv)
        for (auto &q : stage)
            if (q.kind == 2 && s.arg[q.param])
                o_SetRootSrv(l, q.param, s.arg[q.param]);
}

static void undoSafe(List *l) {
    __try {
        undo(l);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        warn("the game's own state couldn't be put back after that (%08lx): this picture may look wrong", GetExceptionCode());
    }
}

static bool drawSafe(List *l, const Caller &c) {
    __try {
        return draw(l, c);
    } __except (fault(GetExceptionInformation())) {
        undoSafe(l);
        return false;
    }
}

static void runJobs(List *l, std::vector<Job> &jobs) {
    ID3D12DescriptorHeap *h = g_mineHeap.Get();
    o_SetHeaps(l, 1, &h);
    l->SetComputeRootSignature(g_shaderRoot.Get());
    std::set<ID3D12Resource *> u;
    for (auto &j : jobs)
        for (auto &g : j.uav)
            u.insert(g->res.Get());
    for (auto *r : u)
        barrier(l, r, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE, D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
    for (auto &j : jobs) {
        o_SetPso(l, j.g->compute.Get());
        l->SetComputeRootDescriptorTable(0, j.table);
        l->Dispatch(j.x, j.y, j.z);
        D3D12_RESOURCE_BARRIER b = { D3D12_RESOURCE_BARRIER_TYPE_UAV };
        l->ResourceBarrier(1, &b);
    }
    for (auto *r : u)
        barrier(l, r, D3D12_RESOURCE_STATE_UNORDERED_ACCESS, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
    jobs.clear();
}

// ==== hooks ====
#define PASS (t_own || g_off)

static HRESULT STDMETHODCALLTYPE h_CreateGPS(Dev *d, const D3D12_GRAPHICS_PIPELINE_STATE_DESC *p, REFIID i, void **o) {
    HRESULT h = o_CreateGPS(d, p, i, o);
    if (SUCCEEDED(h) && p && !PASS) {
        g_made[0]++;
        notePipe(o, p->VS, p->PS, p->InputLayout, [&](Kept &k) { keepDesc(k, *p); }, true, p);
    }
    return h;
}

static HRESULT STDMETHODCALLTYPE h_CreatePS(Dev *d, const D3D12_PIPELINE_STATE_STREAM_DESC *p, REFIID i, void **o) {
    HRESULT h = o_CreatePS(d, p, i, o);
    if (SUCCEEDED(h) && !PASS) {
        g_made[1]++;
        noteStream(o, p);
    }
    return h;
}

static HRESULT STDMETHODCALLTYPE h_LibLoadG(void *l, LPCWSTR n, const D3D12_GRAPHICS_PIPELINE_STATE_DESC *p, REFIID i, void **o) {
    HRESULT h = o_LibLoadG(l, n, p, i, o);
    if (SUCCEEDED(h) && p && !PASS) {
        g_made[2]++;
        notePipe(o, p->VS, p->PS, p->InputLayout, [&](Kept &k) { keepDesc(k, *p); }, true, p);
    }
    return h;
}

static HRESULT STDMETHODCALLTYPE h_LibLoadS(void *l, LPCWSTR n, const D3D12_PIPELINE_STATE_STREAM_DESC *p, REFIID i, void **o) {
    HRESULT h = o_LibLoadS(l, n, p, i, o);
    if (SUCCEEDED(h) && !PASS) {
        g_made[3]++;
        noteStream(o, p);
    }
    return h;
}

static HRESULT STDMETHODCALLTYPE h_CreateLib(Dev *d, const void *b, SIZE_T n, REFIID i, void **o) {
    HRESULT h = o_CreateLib(d, b, n, i, o);
    static std::once_flag f;
    if (SUCCEEDED(h) && o && *o && !PASS)
        std::call_once(f, [&] {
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
        });
    return h;
}

static HRESULT STDMETHODCALLTYPE h_CreateHeap(Dev *d, const D3D12_DESCRIPTOR_HEAP_DESC *p, REFIID i, void **o) {
    if (PASS || !p || !o || p->Type != D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV)
        return o_CreateHeap(d, p, i, o);
    UINT inc = d->GetDescriptorHandleIncrementSize(p->Type);
    auto plain = [&] {
        HRESULT h = o_CreateHeap(d, p, i, o);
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
    HRESULT h = o_CreateHeap(d, &e, i, o);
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

static HRESULT STDMETHODCALLTYPE h_CreateRoot(Dev *d, UINT n, const void *b, SIZE_T z, REFIID i, void **o) {
    HRESULT h = o_CreateRoot(d, n, b, z, i, o);
    if (SUCCEEDED(h) && o && *o && !PASS) {
        ComPtr<ID3D12RootSignature> r;
        if (SUCCEEDED(((IUnknown *)*o)->QueryInterface(IID_PPV_ARGS(&r))))
            noteRoot(r.Get(), b, z);
    }
    return h;
}

static HRESULT STDMETHODCALLTYPE h_CreateSig(Dev *d, const D3D12_COMMAND_SIGNATURE_DESC *p, ID3D12RootSignature *r, REFIID i, void **o) {
    HRESULT h = o_CreateSig(d, p, r, i, o);
    if (SUCCEEDED(h) && o && *o && p && !PASS)
        noteSig((ID3D12CommandSignature *)*o, *p);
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
    noteView(c.ptr, r, p);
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
            noteRes(o);                                                                                                                                        \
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
            runJobs(l, s.jobs);
        }
        if (!s.argCopies.empty()) {
            Own own;
            copyArgs(l, s);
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
        copied(d, a, s, b, n);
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
            copied(d, 0, s, 0, n);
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
        noteBlind(stOf(l), "a bundle", 0);
    o_Bundle(l, b);
}

static void STDMETHODCALLTYPE h_Mesh(List *l, UINT x, UINT y, UINT z) {
    if (!PASS && askingWho())
        noteBlind(stOf(l), "DispatchMesh", x * y * z);
    o_Mesh(l, x, y, z);
}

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
static Lock g_cl;
static std::map<IDXGISwapChain *, ComPtr<ID3D12CommandQueue>> g_chains;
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
    huntStart();
    g_beat.up = true;
    say("ready");
    return true;
}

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
    static UINT size[3];
    if (size[0] != sd.BufferDesc.Width || size[1] != sd.BufferDesc.Height || size[2] != (UINT)sd.BufferDesc.Format) {
        size[0] = sd.BufferDesc.Width;
        size[1] = sd.BufferDesc.Height;
        size[2] = sd.BufferDesc.Format;
        say("picture of %u x %u, format %u, %u buffers, %s", size[0], size[1], size[2], sd.BufferCount, sd.Windowed ? "in a window" : "full screen");
    }
    if (!g_t0)
        g_t0 = GetTickCount64();
    g_frame = { (GetTickCount64() - g_t0) / 1000.f, (float)sd.BufferDesc.Width, (float)sd.BufferDesc.Height };
    if (g_debug && GetFileAttributesW((g_gameDir + L"\\reload.now").c_str()) != INVALID_FILE_ATTRIBUTES) {
        DeleteFileW((g_gameDir + L"\\reload.now").c_str());
        g_reload = true;
    }   // for tests
    static u64 saveAt;
    if (g_reload.exchange(false)) {
        Stage now(g_beat.stage, "reading the mods");
        Doing doing("reading the mods");
        u64 t = GetTickCount64();
        if (saveAt) {   // a key was pressed just now: that has to be in the file before it's read again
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
    }
    overlayKeys();
    static std::shared_ptr<Mods> seen;
    std::vector<Overlay> over;
    std::vector<Job> jobs;
    {
        Stage now(g_beat.stage, "running the keys and [Present] of mods");
        Doing doing("running the keys and [Present] of mods");
        Wr w(g_ml);
        Mods &m = *g_mods;
        std::vector<float> was;
        if (g_mods != seen) {
            seen = g_mods;
            saveAt = 0;
        }
        for (auto &v : m.vars)
            if (v.second->persist)
                was.push_back(v.second->v);
        Run r;
        r.over = &over;
        r.jobs = &jobs;
        HWND fw = GetForegroundWindow();
        DWORD fp = 0;
        if (fw)
            GetWindowThreadProcessId(fw, &fp);
        pollKeys(m, fp == GetCurrentProcessId(), [&](Section *s, bool post) { r.exec(post ? s->post : s->cmds, 0); });
        for (auto *s : m.present) {
            for (auto *x : s->uses)
                if (!x->state)
                    wantResource(x, g_mods);
            for (auto *x : s->shaders)
                if (!x->state)
                    wantShader(x, g_mods);
            r.exec(s->cmds, 0);
            r.exec(s->post, 0);
        }
        size_t i = 0;
        bool ch = false;
        for (auto &v : m.vars)
            if (v.second->persist && was[i++] != v.second->v)
                ch = true;
        if (ch)
            saveAt = GetTickCount64() + 1000;
        if (saveAt && GetTickCount64() > saveAt) {
            saveAt = saveUser(m) ? 0 : GetTickCount64() + 1000;
        }
        while (!g_old.empty() && doneFrame() > g_old.front().first) {
            auto k = g_old.front().second;
            g_old.erase(g_old.begin());
            inBackground([k] {});
        }
    }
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
                l->IASetPrimitiveTopology(o.s->topology == "triangle_strip" ? D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP : D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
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

static void frameSafe(IDXGISwapChain *sc, ID3D12CommandQueue *q) {
    __try {
        frame(sc, q);
    } __except (fault(GetExceptionInformation())) {
    }
}

// ---- the hooks themselves ----
struct Hooked {
    std::string name;
    BYTE *at, is[5];   // how the start of the function looks with our jump in it
};

static std::mutex g_hm;
static std::vector<Hooked> g_hooked;
static std::vector<std::pair<std::string, void *>> g_wanted;   // asked for with hookAt, not on yet. Both under g_hm

#include "health.inl"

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
        noteChain(d, *o);
    return h;
}

static HRESULT STDMETHODCALLTYPE h_ChainHwnd(IDXGIFactory2 *f, IUnknown *d, HWND w, const DXGI_SWAP_CHAIN_DESC1 *p, const DXGI_SWAP_CHAIN_FULLSCREEN_DESC *q,
                                             IDXGIOutput *u, IDXGISwapChain1 **o) {
    HRESULT h = o_ChainHwnd(f, d, w, p, q, u, o);
    if (SUCCEEDED(h) && o && !PASS)
        noteChain(d, *o);
    return h;
}

static HRESULT STDMETHODCALLTYPE h_ChainComp(IDXGIFactory2 *f, IUnknown *d, const DXGI_SWAP_CHAIN_DESC1 *p, IDXGIOutput *u, IDXGISwapChain1 **o) {
    HRESULT h = o_ChainComp(f, d, p, u, o);
    if (SUCCEEDED(h) && o && !PASS)
        noteChain(d, *o);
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
