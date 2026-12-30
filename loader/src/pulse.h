// What the log counts and times, see pulse.cpp. GPL-3.0-or-later.
#pragma once
#include "dx.h"

// ---- the hooks themselves ----
struct Hooked {
    std::string name;
    BYTE *at, is[5];   // how the start of the function looks with our jump in it
};

inline std::mutex g_hm;
inline std::vector<Hooked> g_hooked;

u64 micros();
void most(std::atomic<u64> &a, u64 v);
void shown(HRESULT h);
void frameSafe(IDXGISwapChain *sc, ID3D12CommandQueue *q);
