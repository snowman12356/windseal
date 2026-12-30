// What the game made: its big texture tables, buffers and the IDs of the meshes in them, root signatures. GPL-3.0-or-later.
#pragma once
#include "dx.h"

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

inline std::atomic<Big *> g_big[64];
static const UINT EXTRA = 0x20000, MOST = 1000000, LEAST = 0x2000;   // room for mods; what every graphics card takes; less is no use
inline Big g_noBig{};   // marks a place that is free again

inline Big *bigAt(SIZE_T c) {
    for (auto &b : g_big) {
        Big *x = b.load(std::memory_order_acquire);
        if (!x)
            break;
        if (c >= x->cpu && c < x->end && x->live)
            return x;
    }
    return nullptr;
}

inline Big *bigOf(ID3D12DescriptorHeap *h) {
    for (auto &b : g_big) {
        Big *x = b.load(std::memory_order_acquire);
        if (!x)
            break;
        if (x->heap == h && x->live)
            return x;
    }
    return nullptr;
}

inline Cpu twinOf(Big *b, SIZE_T c) { return { b->tw.ptr + (c - b->cpu) }; }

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

inline Lock g_vl;
inline std::map<SIZE_T, Views *> g_views;
inline std::atomic<u64> g_viewsEpoch{ 1 };
inline Lock g_tl;

// While a thing of the game's is being destroyed, it's still in our lists until texGone or bufGone gets the lock, and nobody may take hold of
// it then. DirectX counts who holds it, and the count gives it away: it starts again from 0, or from a number nobody reaches (3221225473 in 2026)
// DirectX promises nothing about that number, so holdTest looks once whether it's still so. If not, nothing is held: finding and exporting miss out, no more
inline bool alive(ULONG n) { return n >= 2 && n <= 1u << 30; }
inline std::atomic<bool> g_canHold{ true };
bool holdTest(ID3D12Device *d);
inline bool hold(ComPtr<ID3D12Resource> &to, ID3D12Resource *r) {   // under the lock of the list it's from
    if (!g_canHold || !alive(r->AddRef()))
        return false;
    to.Attach(r);
    return true;
}

inline std::unordered_map<ID3D12Resource *, UINT> g_live;

inline Views *viewsAt(SIZE_T c) {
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

inline Lock g_bl;
inline std::map<u64, Buf *> g_byVa;
inline std::unordered_map<ID3D12Resource *, Buf *> g_byRes;

inline Buf *bufAt(u64 va) {
    auto i = g_byVa.upper_bound(va);
    if (i == g_byVa.begin())
        return nullptr;
    --i;
    Buf *b = i->second;
    return va < b->va + b->width ? b : nullptr;
}   // under g_bl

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

inline Lock g_rl;
inline std::unordered_map<ID3D12RootSignature *, Root *> g_roots;
inline PFN_D3D12_CREATE_VERSIONED_ROOT_SIGNATURE_DESERIALIZER g_deser;

inline Root *rootOf(ID3D12RootSignature *rs) {
    Rd r(g_rl);
    auto i = g_roots.find(rs);
    return i == g_roots.end() ? nullptr : i->second;
}

Views *noteHeap(ID3D12DescriptorHeap *h, UINT n, UINT inc, Big *big);
void noteView(SIZE_T c, ID3D12Resource *r, const D3D12_SHADER_RESOURCE_VIEW_DESC *d);
void copyViews(SIZE_T to, SIZE_T from, UINT n);
void noteRes(void **pp);
void copied(ID3D12Resource *dst, u64 at, ID3D12Resource *src, u64 from, u64 n);
UINT meshId(u64 va, UINT size, DXGI_FORMAT f);
void noteRoot(ID3D12RootSignature *rs, const void *blob, SIZE_T n);
