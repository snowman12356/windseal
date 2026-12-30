// What each of the game's command lists has set. GPL-3.0-or-later.
#pragma once
#include "pipes.h"

// ---- what each command list has set ----
struct Job {
    std::shared_ptr<GpuShader> g;
    Gpu table;
    UINT x, y, z;
    std::vector<std::shared_ptr<GpuRes>> uav;
};

struct St {
    ID3D12PipelineState *pso = nullptr;
    Pipe *pipe = nullptr;
    ID3D12RootSignature *rs = nullptr;
    Root *root = nullptr;
    Big *big = nullptr;
    u64 arg[64] = {};
    D3D12_INDEX_BUFFER_VIEW ib{};
    bool hasIb = false;
    D3D12_VERTEX_BUFFER_VIEW vb[16] = {};
    UINT id = 0;
    bool idKnown = false;
    std::vector<Job> jobs;

    struct ArgCopy {
        ComPtr<ID3D12Resource> res;
        u64 at;
        UINT ib;
    };

    std::vector<ArgCopy> argCopies;
    UINT n[T_COUNT] = {};
    void *fn[L_COUNT] = {}, *kept[L_COUNT] = {};   // the list's own functions: in use now, and as last seen

    void clear() {
        void *a[L_COUNT], *b[L_COUNT];
        for (int i = 0; i < T_COUNT; i++)
            if (n[i])
                g_tally[i] += n[i];
        memcpy(a, fn, sizeof a);
        memcpy(b, kept, sizeof b);
        *this = St();
        memcpy(fn, a, sizeof a);
        memcpy(kept, b, sizeof b);
    }
};

struct Shard {
    Lock l;
    std::unordered_map<List *, std::unique_ptr<St>> m;
};

inline Shard g_st[32];

inline St &stOf(List *l) {
    static thread_local List *last[4];
    static thread_local St *ls[4];
    static thread_local UINT at;
    for (int i = 0; i < 4; i++)
        if (last[i] == l)
            return *ls[i];
    Shard &s = g_st[((size_t)l >> 5) * 0x9E3779B97F4A7C15ull >> 59];
    St *r;
    {
        Rd k(s.l);
        auto i = s.m.find(l);
        r = i == s.m.end() ? nullptr : i->second.get();
    }
    if (!r)
        try {
            Wr k(s.l);
            auto &p = s.m[l];
            if (!p)
                p = std::make_unique<St>();
            r = p.get();
        } catch (const std::bad_alloc &) {   // this is asked for in nearly every hook, and the game can't catch it
            noMemory();
            static thread_local St spare;
            spare = St();
            return spare;
        }
    last[at & 3] = l;
    ls[at++ & 3] = r;
    return *r;
}

inline void *&ownFn(List *l, int slot) { return stOf(l).fn[slot]; }
