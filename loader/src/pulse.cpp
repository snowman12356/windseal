// How the loader is doing, for the log. GPL-3.0-or-later.
// A thread of its own looks once a second, so that the log also says something when the game hangs or the graphics card is lost.
// It changes nothing. README.md, "The log", says how to read it.
#include "engine.h"
#include "pulse.h"
#include "hunt.h"
#include <psapi.h>

u64 micros() {
    static u64 f = [] {
        LARGE_INTEGER q;
        QueryPerformanceFrequency(&q);
        return (u64)q.QuadPart;
    }();
    LARGE_INTEGER t;
    QueryPerformanceCounter(&t);
    return (u64)t.QuadPart / f * 1000000 + (u64)t.QuadPart % f * 1000000 / f;
}

void most(std::atomic<u64> &a, u64 v) {
    u64 was = a;
    while (v > was && !a.compare_exchange_weak(was, v)) {
    }
}

void shown(HRESULT h) {   // after every picture
    u64 now = micros(), was = g_beat.last.exchange(now);
    if (was)
        most(g_beat.gap, now - was);
    else
        g_beat.since = now;
    g_beat.pictures++;
    if (FAILED(h))
        warnOnce("present" + std::to_string(h), "showing a picture failed: %s", errorText(h).c_str());
}

static size_t sizeOf(Lock &l, const std::function<size_t()> &f) {
    Rd r(l);
    return f();
}

static ComPtr<IDXGIAdapter3> g_card;

static void sayCard() {   // the graphics card and its driver
    auto mk = (HRESULT(WINAPI *)(UINT, REFIID, void **))GetProcAddress(systemDll(L"dxgi.dll"), "CreateDXGIFactory2");
    ComPtr<IDXGIFactory4> f;
    ComPtr<IDXGIAdapter1> a;
    DXGI_ADAPTER_DESC1 d;
    if (!mk || !works("asking for the graphics card", mk(0, IID_PPV_ARGS(&f))) ||
        !works("finding the game's graphics card", f->EnumAdapterByLuid(g_dev->GetAdapterLuid(), IID_PPV_ARGS(&a))) || FAILED(a->GetDesc1(&d)))
        return;
    a.As(&g_card);
    LARGE_INTEGER v = {};
    a->CheckInterfaceSupport(__uuidof(IDXGIDevice), &v);
    say("graphics card: %s, %llu MB, driver %u.%u.%u.%u", narrow(d.Description).c_str(), (u64)d.DedicatedVideoMemory >> 20, HIWORD(v.HighPart),
        LOWORD(v.HighPart), HIWORD(v.LowPart), LOWORD(v.LowPart));
}

static void sayOthers() {   // what else is in the game: overlays and the like follow the same functions as the loader does
    static std::set<std::string> known;
    wchar_t w[MAX_PATH];
    HMODULE m[1024];
    DWORD n = 0;
    GetWindowsDirectoryW(w, MAX_PATH);
    std::string win = lower(narrow(w)) + "\\", game = lower(narrow(g_gameDir)), all;
    size_t cut = game.rfind("\\engine\\binaries\\");
    game = (cut == std::string::npos ? game : game.substr(0, cut)) + "\\";
    if (!K32EnumProcessModules(GetCurrentProcess(), m, sizeof m, &n))
        return;
    for (DWORD i = 0; i < std::min<DWORD>(n / sizeof m[0], _countof(m)); i++) {
        if (!K32GetModuleFileNameExW(GetCurrentProcess(), m[i], w, MAX_PATH))
            continue;
        std::string p = lower(narrow(w));
        if (p.compare(0, win.size(), win) && p.compare(0, game.size(), game) && known.insert(p).second && all.size() < 900)
            all += (all.empty() ? "" : ", ") + p.substr(p.find_last_of('\\') + 1);
    }
    if (!all.empty())
        say("from other programs in the game: %s", all.c_str());
}

static void checkHooks() {   // still ours? Something that came later may have taken a function over
    std::lock_guard<std::mutex> l(g_hm);
    for (auto &x : g_hooked)
        if (memcmp(x.at, x.is, sizeof x.is)) {
            sayOnce("taken" + x.name, "another program follows %s too, since after the loader did. Fine as long as the mods show", x.name.c_str());
            memcpy(x.is, x.at, sizeof x.is);
        }
}

static void sayMods() {   // how far the files and sections of the mods are
    std::shared_ptr<Mods> m;
    {
        Rd r(g_ml);
        m = g_mods;
    }
    if (!m)
        return;
    int file[4] = {}, shader[4] = {}, sec[4] = {};
    std::string never, stuck;
    for (auto &x : m->res)
        file[x.second->state & 3]++;
    for (auto &x : m->shaders)
        shader[x.second->state & 3]++;
    for (auto &v : m->byMesh)
        for (auto *s : v.second) {
            int k = s->ready;
            sec[k & 3]++;
            std::string &to = k == 0 ? never : stuck;
            if (k < 2 && to.size() < 500)
                to += (to.empty() ? "" : ", ") + s->name;
        }
    size_t queued;
    u64 since;
    std::string what = busyWith(&queued, &since);
    say("mods: mesh sections %d ready, %d waiting for files, %d broken, %d not drawn yet; files %d ready, %d loading, %d failed, %d not needed yet; "
        "shaders %d ready, %d loading, %d failed; %zu jobs waiting",
        sec[2], sec[1], sec[3], sec[0], file[2], file[1], file[3], file[0], shader[2], shader[1], shader[3], queued);
    if (since && GetTickCount64() - since > 20000)
        warn("loading is stuck: %s, for %llu s", what.c_str(), (GetTickCount64() - since) / 1000);
    static std::string stuckWas;
    if (!stuck.empty() && stuck == stuckWas)
        warnOnce("stuck" + stuck, "still waiting for their files since the last look: %s", stuck.c_str());
    stuckWas = stuck;
    if (!never.empty() && micros() / 1000000 - g_beat.modsAt > 240)   // after a game update this is where a changed mesh ID shows
        sayOnce("never" + never, "not drawn by the game so far: %s. Fine when it isn't worn or near; else its mesh ID may have changed", never.c_str());
}

static void pulse(u64 seconds) {
    static u64 pics, at = g_beat.since, was[T_COUNT];
    u64 now = micros(), p = g_beat.pictures, n[T_COUNT], span = std::max<u64>(1, now - at);
    for (int i = 0; i < T_COUNT; i++) {
        u64 all = g_tally[i];
        n[i] = all - was[i];
        was[i] = all;
    }
    u64 own = g_beat.own.exchange(0), k = std::max<u64>(1, p - pics);
    say("running %llu s: %.0f pictures a second, longest wait %.0f ms; the loader took %.2f ms of each, at most %.1f ms, and skipped %llu; %llu draws, "
        "%llu with a pipeline that isn't known, %llu meshes without an ID, %llu drawn by mods, %llu left out",
        seconds, (p - pics) * 1e6 / span, g_beat.gap.exchange(0) / 1000., own / 1000. / k, g_beat.ownMost.exchange(0) / 1000., g_beat.skipped.exchange(0),
        n[T_DRAWS], n[T_NOPIPE], n[T_NOID], n[T_MOD], n[T_DROPPED]);
    pics = p;
    at = now;
    if (n[T_DRAWS] > 2000 && n[T_NOPIPE] * 50 > n[T_DRAWS])
        warnOnce("nopipe", "%llu%% of what's drawn uses pipelines the loader didn't see being made: mods, Grab NPC and the Library miss those",
                 n[T_NOPIPE] * 100 / n[T_DRAWS]);
    PROCESS_MEMORY_COUNTERS_EX pm = { sizeof pm };
    K32GetProcessMemoryInfo(GetCurrentProcess(), (PROCESS_MEMORY_COUNTERS *)&pm, sizeof pm);
    DXGI_QUERY_VIDEO_MEMORY_INFO vm = {};
    if (g_card)
        g_card->QueryVideoMemoryInfo(0, DXGI_MEMORY_SEGMENT_GROUP_LOCAL, &vm);
    size_t lists = 0, lost = 0;
    for (auto &s : g_st)
        lists += sizeOf(s.l, [&] { return s.m.size(); });
    size_t pipes = sizeOf(g_pl, [&] {
        lost = g_lost.size();
        return g_pipes.size();
    });
    say("follows %zu pipelines (%u from the game's cache) and %zu it can't, %zu buffers, %zu tables, %zu pictures, %zu lists, %zu IDs to read back; memory %zu MB, "
        "graphics memory %llu of %llu MB",
        pipes, g_made[2] + g_made[3], lost, sizeOf(g_bl, [] { return g_byRes.size(); }), sizeOf(g_vl, [] { return g_views.size(); }),
        sizeOf(g_tl, [] { return g_live.size(); }), lists, sizeOf(g_al, [] { return g_asks.size(); }), (size_t)pm.PrivateUsage >> 20, vm.CurrentUsage >> 20,
        vm.Budget >> 20);
    if (vm.Budget && vm.CurrentUsage > vm.Budget)
        warnOnce("budget", "more graphics memory is in use than Windows gives the game (%llu of %llu MB): expect stutter, or a crash", vm.CurrentUsage >> 20,
                 vm.Budget >> 20);
    if (g_off)
        return;
    sayMods();
    checkHooks();
}

static void checkCard() {   // a lost graphics card takes the game down with it: this may be the last thing that's written
    static bool told;
    HRESULT h = !told && g_beat.up ? g_dev->GetDeviceRemovedReason() : S_OK;
    if (SUCCEEDED(h))
        return;
    told = true;
    warn("the graphics card was lost: %s. After %llu pictures; %llu draws by mods so far; the loader was %s", errorText(h).c_str(), g_beat.pictures.load(),
         g_tally[T_MOD].load(), g_beat.stage.load());
}

static void checkHang() {
    static u64 hung;
    u64 last = g_beat.last, now = micros();
    if (!last)
        return;
    if (hung && last != hung) {
        say("pictures go on, after %.0f s", (last - hung) / 1e6);
        hung = 0;
    }
    if (hung || now < last || now - last < 10000000)
        return;
    hung = last;
    const char *in = g_beat.stage;
    size_t queued;
    u64 since;
    std::string what = busyWith(&queued, &since);
    if (strcmp(in, IDLE))
        warn("no new picture for 10 s, and it's the loader: %s", in);
    else
        say("no new picture for 10 s. The loader isn't in the way there: the game is minimised, loading or hanging");
    say("meanwhile: finding is at \"%s\"; loading: %s, %zu jobs waiting", g_beat.finding.load(), since ? what.c_str() : "nothing", queued);
}

static void watchLoop() {
    Own own;
    u64 t0 = micros(), was = t0, next = 10;
    bool card = false, told = false;
    for (;;) {
        Sleep(1000);
        u64 now = micros(), s = (now - t0) / 1000000;
        if (now - was > 15000000)
            say("everything stood still for %.0f s: the PC slept, or the game was held", (now - was) / 1e6);
        was = now;
        if (!told && s >= 60 && !g_beat.pictures) {
            told = true;
            warn("no picture of the game has come by in 60 s: %s, %s. Mods can't work like this", g_beat.device ? "its DirectX 12 device was seen" : "no DirectX 12 device was seen",
                 g_beat.chain ? "its window was seen" : "no window was seen");
        }
        if (g_beat.up && !card) {
            card = true;
            sayCard();
        }
        checkCard();
        checkHang();
        if (s >= next && g_beat.pictures) {
            pulse(s);
            sayOthers();
            next = s < 30 ? 30 : s / 60 * 60 + 60;
        }
    }
}

static DWORD WINAPI watchThread(void *) {
    __try {
        watchLoop();
    } __except (EXCEPTION_EXECUTE_HANDLER) {   // only the log is missing something then: mods stay on
        warn("the loader stopped looking after itself (%08lx); mods go on", GetExceptionCode());
    }
    return 0;
}

void watch() { CloseHandle(CreateThread(0, 0, watchThread, 0, 0, 0)); }
