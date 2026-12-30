// Drawing a mod in place of what the game draws. GPL-3.0-or-later.
#pragma once
#include "lists.h"

// ---- mods ----
inline Lock g_ml;

inline std::shared_ptr<Mods> g_mods;
inline std::vector<std::pair<u64, std::shared_ptr<Mods>>> g_old;
inline std::atomic<bool> g_reload{ true };
inline Ring g_mine;
inline ComPtr<ID3D12DescriptorHeap> g_mineHeap;
inline ComPtr<ID3D12Resource> g_iniTex;
inline Cpu g_iniSrv;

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
    std::vector<std::shared_ptr<GpuRes>> uav;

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
    int drawn = 0, dropped = 0, steps = 0;
    bool endless() const { return steps > MOSTSTEPS; }   // broken off: see MOSTSTEPS
    std::vector<Overlay> *over = nullptr;
    std::vector<Job> *jobs = nullptr;

    bool table(const ShaderBinds &b, Gpu *g);
    void shader(Shader *sh, int depth);
    ShaderBinds *cur = nullptr;
    Shader *curShader = nullptr;

    void bindShader(const Cmd &c);
    void exec(std::vector<Cmd> &v, int depth);
    bool c_ok() { return c && !cur; }

    UINT insts() { return c->k == Caller::Indirect ? 1 : std::max(1u, c->inst); }

    void go(const Caller &k);
    UINT indices() const;
    UINT points = 0;
    int callers = 0;   // how often the game's own draw was asked for
    u64 repeated = 0;   // and how many points that came to, but for the first
    bool again();
    void sane(UINT &count, UINT &inst);   // no more than a graphics card can do in a moment
    void same(const Caller &k);
    bool tables();
    void back();   // the game's own state, as if nothing happened
};

inline void barrier(List *l, ID3D12Resource *r, D3D12_RESOURCE_STATES a, D3D12_RESOURCE_STATES b) {
    D3D12_RESOURCE_BARRIER x = {};
    x.Transition = { r, D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES, a, b };
    l->ResourceBarrier(1, &x);
}

bool drawSafe(List *l, const Caller &c);
void runJobs(List *l, std::vector<Job> &jobs);
