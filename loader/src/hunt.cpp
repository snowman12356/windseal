// Finding for Windseal, see hunt.h: its list of meshes, what's marked or hidden, the overlay's keys, and the connection itself. GPL-3.0-or-later.
#include "engine.h"
#include "hunt.h"
#include <sddl.h>
#pragma comment(lib, "advapi32")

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

bool isHidden(St &s, const Caller &c) {   // hidden for now by the player
    LONG n = g_hidden ? g_hidden->n : 0;
    if (n <= 0 || c.k == Caller::Plain || !s.hasIb)
        return false;
    know(s);
    if (s.id)
        for (LONG i = 0; i < n && i < 256; i++)
            if (g_hidden->id[i] == s.id)
                return true;
    return false;
}

static bool shows(UINT id) {
    Rd r(g_hl);
    return g_shows.count(id) != 0;
}

// true = leave this draw out (the dark half of a blink). tint: in which colour, counted from 1
bool hunt(St &s, const Caller &c, int &tint) {
    bool plain = c.k == Caller::Plain || !s.hasIb;
    if (!plain)
        know(s);
    if (plain || !s.id) {
        if (g_until && GetTickCount64() < g_until && g_h->expIb == ASK_WHO)
            noteUnlisted(s, c);
        return false;
    }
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
    if (!(r->flag & 1))
        return false;
    int show = g_show;
    int colour = colourOf(r->flag);
    if (g_h->look) {
        int k = s.pipe->ps ? tintState(s.pipe, false, colour) : 3;
        bool known = shows(s.id);
        if (k == 2 && !known) {
            Wr w(g_hl);
            g_shows.insert(s.id);
        }
        if (k != 3)
            tint = show == 2 ? 0 : colour + 1;
        if (k != 3 || known)
            return false;
    }
    return show ? show == 2 : (GetTickCount64() / 300 & 1) != 0;
}

static void sayWindseal() {   // when it comes and goes, and when its list is full
    static bool was, full;
    bool on = hunting();
    if (on != was)
        say(on ? "Windseal is looking at the game" : "Windseal stopped looking (%s); %ld things in its list", g_h->on ? "it went silent" : "it said so", g_h->rows);
    was = on;
    if (g_h->full && !full)
        warn("Windseal's list is full: some of what's drawn isn't in it");
    full = g_h->full != 0;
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
        {
            Stage now(g_beat.finding, "reading back meshes for their IDs");
            Doing doing("reading back meshes for their IDs");
            readIds();
        }
        if (g_nprev) {
            Stage now(g_beat.finding, "saving small pictures");
            Doing doing("saving small pictures");
            previews();
        }
        sayWindseal();
        if (!hunting() || g_h->expSeq == g_seq)
            continue;
        g_seq = g_h->expSeq;
        Stage now(g_beat.finding, "exporting");
        Doing doing("exporting", "mesh", g_h->expIb);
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

void overlayKeys() {   // once for each picture
    if (!g_h || !g_h->app)
        return;
    static bool was[2];
    HWND w = g_inFront();
    DWORD p = 0;
    if (w)
        GetWindowThreadProcessId(w, &p);
    bool here = p == GetCurrentProcessId() || p == g_h->app;
    UINT down = 0;
    for (int i = 0; i < 2; i++) {
        UINT k = g_h->key[i];
        bool d = here && k && k < 256 && g_keyDown((int)k);
        if (d && !was[i])
            InterlockedIncrement(&g_h->pressed[i]);
        was[i] = d;
        down |= d ? 1u << i : 0;
    }
    g_h->down = down;
    HWND want = (HWND)(LONG_PTR)InterlockedExchange(&g_h->front, 0);
    if (!want || p != GetCurrentProcessId())
        return;
    DWORD of = 0;
    GetWindowThreadProcessId(want, &of);
    if (of == g_h->app && !g_toFront(want))   // never anyone else's window
        sayOnce("front", "Windows didn't let the overlay come to the front");
}

void huntStart() {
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
        warn("Windseal can't connect (Windows error %lu)", GetLastError());
        return;
    }
    wcscat_s(name, L"-hidden");
    HANDLE m2 = CreateFileMappingW(INVALID_HANDLE_VALUE, sa.lpSecurityDescriptor ? &sa : 0, PAGE_READWRITE, 0, sizeof(Hidden), name);
    g_hidden = m2 ? (Hidden *)MapViewOfFile(m2, FILE_MAP_ALL_ACCESS, 0, 0, sizeof(Hidden)) : nullptr;
    if (g_hidden)
        g_hidden->n = 0;   // Windseal may have kept it open since the last game
    else
        warn("hiding for now won't work (Windows error %lu)", GetLastError());
    g_seq = h->expSeq;
    h->reloadDone = h->reloadSeq;
    h->freeze = 0;
    h->look = 0;
    h->app = 0;
    h->pressed[0] = h->pressed[1] = h->front = 0;
    h->down = 0;
    h->version = g_hidden ? 10 : 6;   // 8: what's marked also blinks in a frozen picture. 9: or turns yellow or pink. 10: the overlay's keys
    h->magic = 0x544E5548;
    g_h = h;
    CloseHandle(CreateThread(0, 0, huntThread, 0, 0, 0));
    say("ready for finding and exporting");
}
