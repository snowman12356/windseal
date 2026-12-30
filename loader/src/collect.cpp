// Finding, while the game draws: which mesh it is, and what Windseal asked for of it. Runs on the game's threads, see hunt.h. GPL-3.0-or-later.
#include "hunt.h"

static void askId(const D3D12_INDEX_BUFFER_VIEW &v) {
    static std::atomic<u64> turn{ 0 };
    UINT step = v.Format == DXGI_FORMAT_R32_UINT ? 4 : 2;
    if (v.SizeInBytes < 24 || v.SizeInBytes > READMOST)
        return;
    auto known = [&](Buf *b) {
        auto k = b->read.find(v.BufferLocation - b->va);
        return k != b->read.end() && k->second.size == v.SizeInBytes && k->second.step == step;
    };
    {
        Rd r(g_bl);
        Buf *b = bufAt(v.BufferLocation);
        if (!b || b->heap != D3D12_HEAP_TYPE_DEFAULT || v.BufferLocation - b->va + v.SizeInBytes > b->width || known(b))
            return;
    }
    AskId a;
    {
        Wr w(g_bl);
        Buf *b = bufAt(v.BufferLocation);
        if (!b || known(b))
            return;
        if (b->read.size() > 20000)   // what's still drawn is asked for again
            b->read.clear();
        if (!hold(a.res, b->res))
            return;
        a.off = v.BufferLocation - b->va;
        a.turn = ++turn;
        a.frame = g_now;
        a.size = v.SizeInBytes;
        a.step = step;
        b->read[a.off] = { a.size, step, 0, a.turn };
    }
    Wr w(g_al);
    g_asks.push_back(std::move(a));
}

void know(St &s) {   // which mesh is this
    if (s.idKnown)
        return;
    s.id = meshId(s.ib.BufferLocation, s.ib.SizeInBytes, s.ib.Format);
    s.idKnown = true;
    if (!s.id && g_h && s.pipe && (s.pipe->bones || hunting()))   // people always, so that mods for them work without Windseal
        askId(s.ib);
}

// what's drawn but can't be listed, for the log
struct Unlisted {
    int k;
    UINT count, size;
    u64 va;
    std::string in;
};

static std::map<std::pair<u64, u64>, Unlisted> g_unlisted;   // under g_hl

// ---- pictures: what the pixel shader reads at each t number ----
bool readable(DXGI_FORMAT f) {
    return f == 10 || f == 11 || f == 13 || f == 24 || f == 26 || f == 28 || f == 29 || f == 31 || f == 34 || f == 35 || f == 37 || f == 49 || f == 51 ||
           f == 54 || f == 56 || f == 61 || f == 63 || f == 71 || f == 72 || f == 74 || f == 75 || f == 77 || f == 78 || f == 80 || f == 81 || f == 83 ||
           f == 84 || f == 87 || f == 88 || f == 91 || f == 93 || f == 95 || f == 96 || f == 98 || f == 99;
}

bool picAt(St &s, UINT t, Grab *g) {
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
        if (!hold(g->res, w.res))
            return false;
    }
    g->fmt = (DXGI_FORMAT)w.fmt;
    g->mip = w.mip;
    g->t = t;
    g->ps = s.pipe->ps;
    g->vs = s.pipe->vs;
    return true;
}

void grabPictures(St &s) {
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

void grabPreview(St &s, HuntRow *r) {   // the colour picture of a mesh Windseal's list asks for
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

void noteSig(ID3D12CommandSignature *o, const D3D12_COMMAND_SIGNATURE_DESC &d) {   // where the draw is in each command of an indirect draw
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

void addRange(MeshGrab &m, UINT count, UINT first, UINT base) {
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

bool askingWho() { return g_until && GetTickCount64() < g_until && g_h && g_h->expIb == ASK_WHO; }

// what's drawn in a way that isn't followed: no mod can change it and Windseal can't show it. For the log
static std::map<std::string, UINT> g_blind;   // under g_hl

static void blind(const std::string &what) {
    Wr w(g_hl);
    if (g_blind.size() < 300 || g_blind.count(what))
        g_blind[what]++;
}

void noteBlind(St &s, const char *how, UINT count) {
    std::string why = "its pipeline wasn't seen being made";
    {
        Rd r(g_pl);
        auto i = g_lost.find(s.pso);
        if (i != g_lost.end())
            why = i->second;
        else if (s.pipe)
            why = "known pipeline";
        else if (!s.pso)
            why = "no pipeline was seen being set";
    }
    char q[300];
    sprintf_s(q, "%s; %s of %u, mesh %08x, index buffer of %u, vertices of %u %u %u bytes", why.c_str(), how, count,
              s.hasIb ? meshId(s.ib.BufferLocation, s.ib.SizeInBytes, s.ib.Format) : 0, s.hasIb ? s.ib.SizeInBytes : 0, s.vb[0].StrideInBytes, s.vb[1].StrideInBytes,
              s.vb[2].StrideInBytes);
    blind(q);
}

void sayBlind() {
    std::map<std::string, UINT> l;
    {
        Wr w(g_hl);
        l.swap(g_blind);
    }
    size_t kept;
    {
        Rd r(g_vsLock);
        kept = g_vsCode.size();
    }
    say("vertex shaders kept for colouring: %zu, %llu MB", kept, g_vsBytes >> 20);
    int n = 0;
    for (auto &x : l)
        if (n++ < 60)
            say("not followed: %s (%u times)", x.first.c_str(), x.second);
    say("not followed: %zu kinds of draws", l.size());
    size_t known, lost;
    {
        Rd r(g_pl);
        known = g_pipes.size();
        lost = g_lost.size();
    }
    say("pipelines seen being made: %u, %u as streams, %u and %u from the game's cache; %zu known, %zu can't be followed", g_made[0].load(), g_made[1].load(),
        g_made[2].load(), g_made[3].load(), known, lost);
}

void noteWorn(St &s) {   // meshes that move with bones, and where they stand
    if (!s.pipe->bones) {
        Worn y = { s.id, s.ib.SizeInBytes / (s.ib.Format == DXGI_FORMAT_R32_UINT ? 4 : 2), 0, 1 };
        if (!constants(s, y.at, sizeof y.at))
            return;
        Wr w(g_hl);
        auto i = g_stood.find(y.ib);
        if (i == g_stood.end()) {
            if (g_stood.size() >= 4096)
                return;
            i = g_stood.emplace(y.ib, std::vector<Worn>()).first;
        }
        for (auto &z : i->second)
            if (!memcmp(z.at, y.at, sizeof y.at))
                return;
        if (i->second.size() < 16)
            i->second.push_back(y);
        return;
    }
    Worn x = { s.id, s.ib.SizeInBytes / (s.ib.Format == DXGI_FORMAT_R32_UINT ? 4 : 2), (UINT)g_now, 0 };
    if (!constants(s, x.at, sizeof x.at)) {
        char q[120];
        sprintf_s(q, "mesh %08x has bones, but where it stands can't be read; %u indices, vs %016llx", s.id, x.indices, s.pipe->vs);
        blind(q);
        return;
    }
    Wr w(g_hl);
    for (size_t i = g_worn.size(); i-- > 0 && g_worn[i].frame == x.frame;)
        if (g_worn[i].ib == x.ib && !memcmp(g_worn[i].at, x.at, sizeof x.at))
            return;
    if (g_worn.size() < 4096)
        g_worn.push_back(x);
}

void noteUnlisted(St &s, const Caller &c) {
    if (!s.pipe->ps || (c.k != Caller::Indirect && c.count < 300))
        return;
    Wr w(g_hl);
    auto key = std::make_pair(s.pipe->vs, s.pipe->ps);
    if (g_unlisted.size() >= 200 || g_unlisted.count(key))
        return;
    Unlisted u = { c.k, c.count, s.hasIb ? s.ib.SizeInBytes : 0, s.hasIb ? s.ib.BufferLocation : 0, "" };
    for (auto &e : s.pipe->in)
        u.in += (u.in.empty() ? "" : " ") + std::string(e.sem);
    g_unlisted[key] = u;
}

void sayUnlisted() {
    std::map<std::pair<u64, u64>, Unlisted> l;
    {
        Wr w(g_hl);
        l.swap(g_unlisted);
    }
    int n = 0;
    for (auto &x : l) {
        auto &u = x.second;
        if (n++ >= 40)
            break;
        char why[200] = "no index buffer";
        if (u.va) {
            Rd r(g_bl);
            Buf *b = bufAt(u.va);
            if (!b)
                strcpy_s(why, "a buffer that wasn't seen being made");
            else {
                u64 off = u.va - b->va;
                auto i = b->segs.upper_bound(off);
                u64 at = 0, len = 0;
                if (i != b->segs.begin()) {
                    --i;
                    at = i->first;
                    len = i->second.len;
                }
                auto k = b->read.find(off);
                sprintf_s(why, "index buffer of %u at %llu in %llu bytes, heap %d, %zu uploads seen, the last one before it %llu at %llu, %s", u.size, off, b->width,
                          b->heap, b->segs.size(), len, at, k == b->read.end() ? "not read back" : k->second.id ? "read back just now" : "being read back");
            }
        }
        say("not listed: vs %016llx ps %016llx, %s of %u, takes %s; %s", x.first.first, x.first.second,
            u.k == Caller::Indirect  ? "indirect"
            : u.k == Caller::Indexed ? "indexed"
                                     : "plain",
            u.count, u.in.empty() ? "nothing" : u.in.c_str(), why);
    }
    say("not listed: %zu kinds of draws", l.size());
}

void grabMesh(St &s, const Caller &c, MeshGrab &to) {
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
    if (g.in.empty()) {
        g_noMesh = "its vertices aren't described";
        return;
    }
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
        ComPtr<ID3D12Resource> r_;
        if (!hold(r_, b->res))
            return false;
        g.res.push_back(std::move(r_));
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
            if (g.s.size() >= 4 || !v.SizeInBytes || !v.StrideInBytes || !find(v.BufferLocation, v.SizeInBytes, &n)) {
                g_noMesh = g.s.size() >= 4 ? "its vertices are in more than 4 buffers" : !v.SizeInBytes || !v.StrideInBytes ? "one of its vertex buffers is empty"
                                                                                                                             : "a vertex buffer of it wasn't seen being made";
                return;
            }
            g.s.push_back({ k, v.StrideInBytes, n, 0 });
        }
    UINT was = g.moving, n;
    if (g.s.empty() || !find(s.ib.BufferLocation, s.ib.SizeInBytes, &n) || total > (256u << 20)) {
        g_noMesh = g.s.empty() ? "it has no vertex buffers" : total > (256u << 20) ? "it's over 256 MB" : "its index buffer wasn't seen being made";
        return;
    }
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

void grabMany(St &s, const Caller &c) {
    std::shared_ptr<Taken> t;
    {
        Wr w(g_hl);
        if (g_many.size() >= 64 && !g_many.count(s.id))
            return;
        auto &at = g_many[s.id];
        if (!at)
            at = std::make_shared<Taken>();
        t = at;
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

void copyArgs(List *l, St &s) {   // at the end of the list: take a copy of what the graphics card was told to draw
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
