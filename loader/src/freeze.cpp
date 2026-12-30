// The still picture, see hunt.h. GPL-3.0-or-later.
#include "hunt.h"

// Freeze frame: a copy of the picture goes over every new one. Only what's shown stands still, the game goes on underneath.
// What's marked has to blink in it too: then two copies are taken shortly after each other, with and without it, and shown in turn.
struct Still {
    enum Step { Done, One, With, Without };   // what is still to be taken

    ComPtr<ID3D12Resource> pic[2];   // [1] is the one without what's marked
    IDXGISwapChain *of = nullptr;
    u64 used = 0;
    std::set<UINT> hidden;
    std::set<u64> marked;   // and how
    Step step = Done;
    int wait = 0;
    bool started = false, two = false, tinted = false;   // tinted: what was picked is in colour in pic[0]
};

static const int SETTLE = 6;   // pictures between marking and copying: the game works ahead, and smooths over a few pictures

static bool copyStill(List *l, ID3D12Resource *bb, ComPtr<ID3D12Resource> &to) {
    if (!to) {
        D3D12_HEAP_PROPERTIES hp = { D3D12_HEAP_TYPE_DEFAULT };
        D3D12_RESOURCE_DESC d = bb->GetDesc();
        d.Flags = D3D12_RESOURCE_FLAG_NONE;
        d.Alignment = 0;
        if (FAILED(g_dev->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &d, D3D12_RESOURCE_STATE_COPY_DEST, 0, IID_PPV_ARGS(&to))))
            return false;
    } else
        barrier(l, to.Get(), D3D12_RESOURCE_STATE_COPY_SOURCE, D3D12_RESOURCE_STATE_COPY_DEST);
    barrier(l, bb, D3D12_RESOURCE_STATE_PRESENT, D3D12_RESOURCE_STATE_COPY_SOURCE);
    l->CopyResource(to.Get(), bb);
    barrier(l, bb, D3D12_RESOURCE_STATE_COPY_SOURCE, D3D12_RESOURCE_STATE_PRESENT);
    barrier(l, to.Get(), D3D12_RESOURCE_STATE_COPY_DEST, D3D12_RESOURCE_STATE_COPY_SOURCE);
    return true;
}

static void whatsNew(Still &t) {   // did the player mark or hide something else? Then new pictures are needed
    std::set<UINT> hidden;
    std::set<u64> marked;
    bool here = false;
    for (auto &r : g_h->row)
        if (r.used == 2 && (r.flag & 1)) {
            marked.insert(r.ib | (g_h->look ? (1ull + colourOf(r.flag)) << 32 : 0));
            here |= (UINT)g_now - r.frame < 30;
        }
    LONG n = g_hidden ? g_hidden->n : 0;
    for (LONG i = 0; i < n && i < 256; i++)
        hidden.insert((UINT)g_hidden->id[i]);
    if (t.started && marked == t.marked && hidden == t.hidden)
        return;
    bool take = !t.pic[0] || hidden != t.hidden || t.tinted;
    t.started = true;
    t.marked.swap(marked);
    t.hidden.swap(hidden);
    t.two = false;
    t.wait = t.pic[0] || here ? SETTLE : 0;
    // what isn't on the screen any more can't be shown: the picture stays as it is
    t.step = here ? Still::With : take ? Still::One : Still::Done;
    g_show = here ? 1 : 0;
}

void freezeFrame(List *l, IDXGISwapChain *sc) {
    static Still t;
    bool on = hunting() && g_h->freeze;
    if (!on) {
        g_show = 0;
        t.started = false;
        if (t.pic[0] && doneFrame() >= t.used)
            t = Still();
        return;
    }
    ComPtr<IDXGISwapChain3> s3;
    ComPtr<ID3D12Resource> bb;
    if (FAILED(sc->QueryInterface(IID_PPV_ARGS(&s3))) || FAILED(sc->GetBuffer(s3->GetCurrentBackBufferIndex(), IID_PPV_ARGS(&bb))))
        return;
    if (t.pic[0]) {
        if (t.of != sc)
            return;   // another window of the game
        auto was = t.pic[0]->GetDesc(), d = bb->GetDesc();
        // frozen again before the old pictures were let go, or the window got another size: start over
        if (!t.started || was.Width != d.Width || was.Height != d.Height || was.Format != d.Format) {
            if (doneFrame() < t.used)
                return;
            t = Still();
        }
    }
    whatsNew(t);
    if (t.step != Still::Done && t.wait-- <= 0) {
        if (!copyStill(l, bb.Get(), t.pic[t.step == Still::Without])) {
            g_h->freeze = 0;
            g_show = 0;
            warn("the picture couldn't be frozen");
            return;
        }
        t.of = sc;
        t.used = g_now;
        t.two = t.step == Still::Without;
        t.tinted = t.step == Still::With && g_h->look;
        t.step = t.step == Still::With && !g_h->look ? Still::Without : Still::Done;   // a colour stays, so one picture is enough
        t.wait = SETTLE;
        g_show = t.step == Still::Without ? 2 : 0;
        return;   // this picture is the still one
    }
    if (!t.pic[0])
        return;
    bool out = t.two && (GetTickCount64() / 300 & 1);
    barrier(l, bb.Get(), D3D12_RESOURCE_STATE_PRESENT, D3D12_RESOURCE_STATE_COPY_DEST);
    l->CopyResource(bb.Get(), t.pic[out].Get());
    barrier(l, bb.Get(), D3D12_RESOURCE_STATE_COPY_DEST, D3D12_RESOURCE_STATE_PRESENT);
    t.used = g_now;
}
