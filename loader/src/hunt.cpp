// Finding for Windseal, see hunt.h: its list of meshes, what's marked or hidden, the overlay's keys, and the connection itself. GPL-3.0-or-later.
#include "engine.h"
#include "hunt.h"
#include <sddl.h>
#pragma comment(lib, "advapi32")

static const UINT STALE = 600;   // pictures. What wasn't drawn for that long gives its line to something else, once there's no free one

static void fill(HuntRow &r, UINT ib, UINT count, u64 vs, u64 ps) {
    r.ib = ib;
    r.known = 1;
    r.count = count;
    r.vs = vs;
    r.ps = ps;
    r.draws = r.last = 0;
    r.frame = (UINT)g_now;   // or it would look like an old one
    r.flag = 0;
    InterlockedExchange(&r.used, 2);
}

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
                fill(r, ib, count, vs, ps);
                InterlockedIncrement(&g_h->rows);
                return &r;
            }
            YieldProcessor();
        }
    }
    // no free line. A long walk through a town fills the list, and what's drawn now matters more than what's long gone
    HuntRow *old = nullptr;
    UINT most = STALE, now = (UINT)g_now;
    i = (UINT)(k >> 40) % HN;
    for (UINT n = 0; n < 64; n++, i = (i + 1) % HN) {
        HuntRow &r = g_h->row[i];
        UINT age = now - r.frame;
        if (r.used == 2 && !r.flag && age > most && age < 0x80000000u) {
            most = age;
            old = &r;
        }
    }
    if (old && InterlockedCompareExchange(&old->used, 1, 2) == 2) {
        fill(*old, ib, count, vs, ps);
        return old;
    }
    if (!old)   // otherwise another thread was faster: this one gets its line the next time it's drawn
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
    HuntRow *r = rowOf(s.id, count, s.pipe->vs, s.pipe->ps);   // null: the list is full. What Windseal asks for by name is still read
    UINT f = (UINT)g_now;
    g_h->frame = f;
    if (r) {
        UINT was = r->frame;
        if (was != f && InterlockedCompareExchange((volatile LONG *)&r->frame, f, was) == (LONG)was)
            InterlockedExchange(&r->last, InterlockedExchange(&r->draws, 0));
        InterlockedIncrement(&r->draws);
    }
    if (g_until && GetTickCount64() < g_until) {
        UINT ask = g_h->expIb;
        if (ask == ASK_WHO) {
            if (s.pipe->ps)
                noteWorn(s);
        } else if (ask == ASK_MANY) {
            if (r && r->flag & 4)
                grabMany(s, c);
        } else if (s.id == ask) {
            if (s.pipe->ps)
                grabPictures(s);
            grabMesh(s, c, g_mesh);
        }
    }
    if (!r)
        return false;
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
        if (UINT q = g_h->reloadSeq; q != g_reloadAsked) {
            g_reloadAsked = q;   // before the reload itself: readMods answers with the number it finds when it begins
            reloadMods();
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
        recover(GetExceptionCode());
    }
    return 0;
}

// any program can write in the shared memory, and the game may see keys that Windows keeps from that program. So only keys nobody types text
// or numbers with are watched, and only for Windseal
static bool forOverlay(UINT k) {
    return (k >= VK_F1 && k <= VK_F24) || (k >= VK_PRIOR && k <= VK_DOWN) || k == VK_INSERT || k == VK_DELETE || k == VK_PAUSE || k == VK_CAPITAL || k == VK_SCROLL ||
           k == VK_NUMLOCK || k == VK_TAB || (k >= VK_SHIFT && k <= VK_MENU);
}

bool isWindseal(DWORD process) {
    static DWORD last;
    static bool yes;
    static u64 at;
    if (process == last && GetTickCount64() - at < 2000)
        return yes;
    last = process;
    at = GetTickCount64();
    yes = false;
    if (HANDLE h = process ? OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, process) : nullptr) {
        wchar_t f[1024];
        DWORD n = 1024;
        if (QueryFullProcessImageNameW(h, 0, f, &n))
            if (auto *b = wcsrchr(f, L'\\'))
                yes = !_wcsicmp(b + 1, L"Windseal.exe");
        CloseHandle(h);
    }
    return yes;
}

void overlayKeys() {   // once for each picture
    DWORD app = g_h ? g_h->app : 0;
    if (!app || !g_isWindseal(app))
        return;
    static bool was[2];
    HWND w = g_inFront();
    DWORD p = 0;
    if (w)
        GetWindowThreadProcessId(w, &p);
    bool here = p == GetCurrentProcessId() || p == app;
    UINT down = 0;
    for (int i = 0; i < 2; i++) {
        UINT k = g_h->key[i];
        bool d = here && forOverlay(k) && g_keyDown((int)k);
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
    if (of == app && !g_toFront(want))   // never anyone else's window
        sayOnce("front", "Windows didn't let the overlay come to the front");
}

// who may use the shared memory: whoever the game runs as, and whoever is signed in. Those are two when someone else's password let the game start
static std::wstring sidOf(HANDLE process) {
    std::wstring r;
    HANDLE t;
    if (!process || !OpenProcessToken(process, TOKEN_QUERY, &t))
        return r;
    alignas(8) BYTE b[256];
    DWORD n;
    wchar_t *s = nullptr;
    if (GetTokenInformation(t, TokenUser, b, sizeof b, &n) && ConvertSidToStringSidW(((TOKEN_USER *)b)->User.Sid, &s)) {
        r = s;
        LocalFree(s);
    }
    CloseHandle(t);
    return r;
}

static std::wstring whoMay() {
    std::wstring me = sidOf(GetCurrentProcess()), desk;
    DWORD p = 0;
    if (HWND w = GetShellWindow())
        GetWindowThreadProcessId(w, &p);
    if (HANDLE h = p ? OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, p) : nullptr) {
        desk = sidOf(h);
        CloseHandle(h);
    }
    std::wstring r = L"D:(A;;GA;;;BA)(A;;GA;;;SY)";
    for (auto &x : { me, desk })
        if (!x.empty())
            r += L"(A;;GA;;;" + x + L")";
    return r + L"S:(ML;;NW;;;ME)";
}

void huntStart() {
    D3D12_HEAP_PROPERTIES hp = { D3D12_HEAP_TYPE_READBACK };
    D3D12_RESOURCE_DESC rd = { D3D12_RESOURCE_DIMENSION_BUFFER, 0, ARGS * 32, 1, 1, 1, DXGI_FORMAT_UNKNOWN, { 1, 0 }, D3D12_TEXTURE_LAYOUT_ROW_MAJOR };
    if (SUCCEEDED(g_dev->CreateCommittedResource(&hp, D3D12_HEAP_FLAG_NONE, &rd, D3D12_RESOURCE_STATE_COPY_DEST, 0, IID_PPV_ARGS(&g_argBuf))))
        g_argBuf->Map(0, 0, (void **)&g_argMap);
    wchar_t name[128] = L"Local\\WwmHuntV1", other[100];   // tests give every game one of its own; it has to be one of ours, and fit
    DWORD len = GetEnvironmentVariableW(L"WWMTOOL_TEST_MEMORY", other, 100);
    if (len && len < 100 && !wcsncmp(other, L"Local\\Wwm", 9))
        wcscpy_s(name, other);
    SECURITY_ATTRIBUTES sa = { sizeof sa };
    ConvertStringSecurityDescriptorToSecurityDescriptorW(whoMay().c_str(), SDDL_REVISION_1, &sa.lpSecurityDescriptor, 0);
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
    g_reloadAsked = h->reloadDone = h->reloadSeq;
    h->freeze = 0;
    h->look = 0;
    h->app = 0;
    h->pressed[0] = h->pressed[1] = h->front = 0;
    h->down = 0;
    wcsncpy_s(h->expDir, (g_gameDir + L"\\" + EXPORTS).c_str(), _TRUNCATE);
    h->noHide = g_hidden ? 0 : 1;
    h->version = 11;   // 8: what's marked also blinks in a frozen picture. 9: or turns yellow or pink. 10: the overlay's keys. 11: saves in a folder of its own
    h->magic = 0x544E5548;
    g_h = h;
    CloseHandle(CreateThread(0, 0, huntThread, 0, 0, 0));
    say("ready for finding and exporting");
}
