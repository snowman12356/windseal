// Windseal's list of what's drawn, when it's full: old lines make room, what's on screen or marked keeps its line, and what's asked for by name is
// read all the same. No game needed
// Build like limits.cpp, then: full
#include "../src/engine.h"
#include "../src/hunt.h"
#include "check.h"
#pragma comment(lib, "user32")
#pragma comment(lib, "ole32")
#pragma comment(lib, "dxguid")

static Pipe pipe_;

static void drawn(UINT id) {
    St s;
    s.pipe = &pipe_;
    s.id = id;
    s.idKnown = s.hasIb = true;
    s.ib = { 0, 600, DXGI_FORMAT_R16_UINT };
    Caller c = {};
    c.k = Caller::Indexed;
    c.count = 300;
    int tint = 0;
    hunt(s, c, tint);
}

static HuntRow *line(UINT id) {
    for (auto &r : g_h->row)
        if (r.used == 2 && r.ib == id)
            return &r;
    return nullptr;
}

int main() {
    static Hunt h = {};
    g_h = &h;
    h.on = 1;
    pipe_.vs = 11;
    pipe_.ps = 22;
    g_now = 100;
    for (UINT i = 1; i <= 20000; i++)
        drawn(i);
    check("everything on screen at once: the list fills up and says so", h.full > 0 && h.rows > 7000, std::to_string(h.rows));
    std::vector<UINT> have;
    for (auto &r : h.row)
        if (r.used == 2)
            have.push_back(r.ib);
    bool stay = true;
    for (UINT i : have)
        stay &= i <= 20000;
    check("nothing that was on screen lost its line", stay && (LONG)have.size() == h.rows);
    UINT marked = have[10], here = have[20];
    line(marked)->flag = 1;
    h.full = 0;
    g_now = 1000;
    drawn(here);
    for (UINT i = 1; i <= 500; i++)
        drawn(1000000 + i);
    int got = 0;
    for (UINT i = 1; i <= 500; i++)
        got += line(1000000 + i) != nullptr;
    check("much later, what comes on screen is listed", got == 500 && !h.full, std::to_string(got) + ", full " + std::to_string(h.full));
    check("what's marked, and what's still on screen, stays", line(marked) && line(here));
    int twice = 0;
    drawn(1000001);
    for (auto &r : h.row)
        twice += r.used == 2 && r.ib == 1000001;
    check("drawn again: the same line", twice == 1);
    std::vector<std::thread> t;
    g_now = 3000;
    for (int k = 0; k < 8; k++)
        t.emplace_back([] {
            for (UINT i = 1; i <= 3000; i++)
                drawn(2000000 + i);
        });
    for (auto &x : t)
        x.join();
    for (UINT i = 1; i <= 3000; i++)
        drawn(2000000 + i);
    int whole = 0, half = 0;
    got = 0;
    for (auto &r : h.row)
        half += r.used == 1, whole += r.used == 2;
    for (UINT i = 1; i <= 3000; i++)
        got += line(2000000 + i) != nullptr;
    check("many threads at once: all listed, no line left half written", got == 3000 && !half && whole == h.rows, std::to_string(got) + " " + std::to_string(half));
    // no room at all, and Windseal asks for one by name
    for (auto &r : h.row)
        r.used = 2, r.frame = (UINT)g_now, r.ib = 5;
    h.expIb = 777;
    g_until = GetTickCount64() + 5000;
    g_noMesh = "";
    drawn(777);
    check("not in the list, but asked for: it's read", *g_noMesh.load() != 0, g_noMesh.load());
    finish();
}
