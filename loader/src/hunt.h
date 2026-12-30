// Finding and exporting for Windseal. GPL-3.0-or-later.
// Shared memory "Local\WwmHuntV1": the loader lists the meshes being drawn, Windseal marks some of them and they blink.
// They only blink while Windseal is running. The layout is the one Windseal already knows.
// Since version 9 they turn yellow instead, or pink for what a mod changes, if Windseal asks for that (look); see colour.cpp.
// A second piece, the same name with "-hidden", holds the meshes the player hid for now. They stay hidden, also without
// Windseal, until the player takes them off the list or the game starts again.
#pragma once
#include "draw.h"

#pragma pack(push, 4)

struct HuntRow {
    volatile LONG used;
    UINT ib, known, count;
    UINT64 vs, ps;
    volatile LONG draws, last;
    volatile UINT frame, flag;
};

struct Hunt {
    UINT magic, version;
    volatile UINT on, appTick, addTick, frame;
    volatile LONG rows, full;
    volatile UINT expSeq, expIb, expDone, expFiles;
    wchar_t expDir[260];    // since version 11 the loader says here where it saves; what others write here is never read
    volatile UINT reloadSeq, reloadDone;
    volatile UINT freeze;   // 1 = hold the picture still, as long as Windseal is there
    volatile UINT look;     // 0 = what's marked blinks, 1 = it gets a colour: flag >> 3 & 7 says which, 0 = yellow, 1 = pink, then green, orange, blue, purple
    // the overlay. Windows keeps key presses from Windseal while the game is in front, since the game has more rights; so the loader watches them
    volatile UINT app;          // Windseal's process
    volatile UINT key[2];       // which keys, 0 = none
    volatile LONG pressed[2];   // how often each was pressed, with the game or Windseal in front
    volatile UINT down;         // which are held now: 1, 2
    volatile LONG front;        // a window of Windseal's that wants to be in front. Only the program that is there can hand that over
    volatile UINT noHide;   // 1 = the list of hidden meshes couldn't be made, so hiding for now doesn't work
    UINT pad[4];
    HuntRow row[8192];
};

#pragma pack(pop)
static_assert(sizeof(HuntRow) == 48 && offsetof(Hunt, freeze) == 576 && offsetof(Hunt, look) == 580 && offsetof(Hunt, front) == 608 && offsetof(Hunt, noHide) == 612 && offsetof(Hunt, row) == 632, "Windseal reads this layout");

// made on one thread and used on others, so they only see it once it's whole
template <class T> struct Given {
    std::atomic<T *> p{ nullptr };
    T *operator->() const { return p.load(std::memory_order_acquire); }
    operator T *() const { return p.load(std::memory_order_acquire); }
    void operator=(T *x) { p.store(x, std::memory_order_release); }
};

inline Given<Hunt> g_h;

struct Hidden {
    volatile LONG n;
    UINT pad;
    volatile UINT id[256];
};

static_assert(sizeof(Hidden) == 1032, "Windseal writes this layout");

inline Given<Hidden> g_hidden;
static const UINT HN = 8192;
static const wchar_t EXPORTS[] = L"wwm_dx12\\export";   // in the game folder. The only place exports go, whoever asks
inline std::atomic<ULONGLONG> g_until;
inline UINT g_seq;
inline std::atomic<UINT> g_reloadAsked;   // the newest reload Windseal asked for. It's told that it's done once the mods were read again

struct Grab {
    ComPtr<ID3D12Resource> res;
    DXGI_FORMAT fmt;
    UINT mip, t;
    u64 ps, vs;
};

struct MeshHead {
    char magic[8];
    UINT elems, slots, ibBytes, ibSize, ranges, hasB0, moving, pad;
};

struct MeshSlot {
    UINT slot, stride, bytes, pad;
};

struct Range {
    UINT count, first, base;
};

struct MeshGrab {
    bool have = false;
    std::vector<Elem> in;
    std::vector<MeshSlot> s;
    std::vector<ComPtr<ID3D12Resource>> res;
    std::vector<u64> off;
    UINT ibBytes = 0, ibSize = 2, b0ok = 0, moving = 0;
    float b0[37][4] = {};
    std::vector<Range> r;
};

struct Prev {
    Grab g;
    UINT ib;
};

// besides one mesh (its ID), Windseal can ask who wears what, or for all the meshes it marked with flag 4, each with one small picture
enum : UINT { ASK_WHO = 1, ASK_MANY = 2 };

struct Worn {
    UINT ib, indices, frame, still;   // still: 1 = no bones, such as a wall or a pot. Whether at is a place then, Windseal has to judge
    float at[12];
};

struct Taken {
    MeshGrab mesh;
    Grab pic;
    bool havePic = false;
};

inline std::vector<Worn> g_worn;
inline std::map<UINT, std::vector<Worn>> g_stood;   // the same for what has no bones: a few places for each, without a moment
inline std::map<UINT, std::shared_ptr<Taken>> g_many;   // both under g_hl
inline Lock g_hl;
inline std::vector<Grab> g_grab;
inline MeshGrab g_mesh;
inline std::vector<Prev> g_prev;
inline std::atomic<int> g_nprev;
inline bool hunting() { return g_h && g_h->on && GetTickCount() - g_h->appTick < 2000; }

// ---- meshes the game didn't upload by themselves: their ID comes from reading them back ----
struct AskId {
    ComPtr<ID3D12Resource> res;
    u64 off, turn, frame;
    UINT size, step;
};

inline Lock g_al;
inline std::vector<AskId> g_asks;   // under g_al
static const UINT READMOST = 16u << 20;
inline ComPtr<ID3D12Resource> g_argBuf;
inline BYTE *g_argMap;
inline std::atomic<UINT> g_argN;
static const UINT ARGS = 4096;   // a whole outfit takes many for one picture
inline std::atomic<UINT> g_argOf[ARGS];
inline std::atomic<const char *> g_noMesh{ "" };   // why the last shape that was asked for couldn't be taken

// a mesh is drawn many times for one picture: its shadow, its depth, its parts. Once one of them can show a colour, the others are left alone
inline std::set<UINT> g_shows;   // under g_hl

inline int colourOf(UINT flag) { return std::min((int)(flag >> 3 & 7), COLOURS - 1); }
inline std::atomic<int> g_show;   // while Freeze frame takes its pictures: 1 = what's marked is shown, 2 = left out. 0 = it blinks
inline HWND (WINAPI *g_inFront)() = GetForegroundWindow;   // tests have none
inline BOOL (WINAPI *g_toFront)(HWND) = SetForegroundWindow;
bool isWindseal(DWORD process);
inline bool (*g_isWindseal)(DWORD) = isWindseal;

void know(St &s);
bool readable(DXGI_FORMAT f);
bool picAt(St &s, UINT t, Grab *g);
void grabPictures(St &s);
void grabPreview(St &s, HuntRow *r);
void noteSig(ID3D12CommandSignature *o, const D3D12_COMMAND_SIGNATURE_DESC &d);
void addRange(MeshGrab &m, UINT count, UINT first, UINT base);
bool askingWho();
void noteBlind(St &s, const char *how, UINT count);
void sayBlind();
void noteWorn(St &s);
void noteUnlisted(St &s, const Caller &c);
void sayUnlisted();
void grabMesh(St &s, const Caller &c, MeshGrab &to);
void grabMany(St &s, const Caller &c);
void copyArgs(List *l, St &s);
void readIds();
void previews();
void exportOne();
void freezeFrame(List *l, IDXGISwapChain *sc);
bool isHidden(St &s, const Caller &c);
bool hunt(St &s, const Caller &c, int &tint);
void overlayKeys();
void huntStart();
