// What the game made, see track.h. GPL-3.0-or-later.
#include "track.h"
#include <new>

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

// false: DirectX won't tell, so f was called right now. Keeping something that may be gone without a word is worse than not knowing it
static bool whenGone(ID3D12Object *o, void (*f)(void *), void *p) {
    Gone *g = new (std::nothrow) Gone(f, p);
    if (!g) {
        f(p);
        return false;
    }
    const bool ok = SUCCEEDED(o->SetPrivateDataInterface(GONE, g));
    g->Release();
    return ok;
}

struct Going {   // for holdTest
    ID3D12Resource *r;
    ULONG n;
};

bool holdTest(ID3D12Device *d) {
    D3D12_HEAP_PROPERTIES hp = { D3D12_HEAP_TYPE_DEFAULT };
    D3D12_RESOURCE_DESC rd = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, 256, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    ID3D12Resource *r = nullptr;
    if (FAILED(d->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_RESOURCE_STATE_COMMON, 0, IID_PPV_ARGS(&r))))
        return g_canHold = false;
    static Going t;
    t = { r, 0 };
    const bool now = alive(r->AddRef());
    r->Release();
    const bool told = whenGone(r, [](void *) { t.n = t.r->AddRef(); }, nullptr);
    r->Release();
    return g_canHold = now && told && t.n && !alive(t.n);
}

static UINT g_gen;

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

Views *noteHeap(ID3D12DescriptorHeap *h, UINT n, UINT inc, Big *big) {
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
    return whenGone(h, heapGone, x) ? x : nullptr;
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

void noteView(SIZE_T c, ID3D12Resource *r, const D3D12_SHADER_RESOURCE_VIEW_DESC *d) {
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

void copyViews(SIZE_T to, SIZE_T from, UINT n) {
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

void noteRes(void **pp) {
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

void copied(ID3D12Resource *dst, u64 at, ID3D12Resource *src, u64 from, u64 n) {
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
UINT meshId(u64 va, UINT size, DXGI_FORMAT f) {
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

void noteRoot(ID3D12RootSignature *rs, const void *blob, SIZE_T n) {
    ComPtr<ID3D12VersionedRootSignatureDeserializer> ds;
    const D3D12_VERSIONED_ROOT_SIGNATURE_DESC *v = 0;
    if (!g_deser || FAILED(g_deser(blob, n, IID_PPV_ARGS(&ds))) || FAILED(ds->GetRootSignatureDescAtVersion(D3D_ROOT_SIGNATURE_VERSION_1_1, &v)) || !v) {
        Wr w(g_rl);
        g_roots.erase(rs);   // an older one may have had the same address, and that one's places would be wrong
        return;
    }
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
