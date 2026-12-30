// The game's pipelines: which shaders are in them, the replaced ones of ShaderFixes_DX12, and copies in one plain colour. GPL-3.0-or-later.
#pragma once
#include "track.h"

// ---- pipelines, and the replaced vertex shaders of ShaderFixes_DX12 ----
struct Fix {
    std::vector<BYTE> code;
    std::vector<UINT> reads;
};

struct Kept {
    D3D12_GRAPHICS_PIPELINE_STATE_DESC d{};
    std::vector<BYTE> stream;
    std::vector<std::unique_ptr<BYTE[]>> mem;
    ComPtr<ID3D12RootSignature> root;

    template <class T> const T *own(const T *p, size_t n) {
        if (!p || !n)
            return nullptr;
        mem.emplace_back(new BYTE[n * sizeof(T)]);
        memcpy(mem.back().get(), p, n * sizeof(T));
        return (const T *)mem.back().get();
    }
};

struct Elem {
    char sem[32];
    UINT idx, fmt, slot, off, rate;
};

struct Look {   // all of a pipeline but its shaders and what comes in, to make one like it in a plain colour
    D3D12_GRAPHICS_PIPELINE_STATE_DESC d{};
    ComPtr<ID3D12RootSignature> root;
};

static const int COLOURS = 6;   // yellow, pink, green, orange, blue, purple: tint_shaders.h

struct Tint {
    std::atomic<int> state{ 0 };   // 1 being made, 2 there, 3 can't be
    ComPtr<ID3D12PipelineState> pso;
};

struct Pipe {
    std::unique_ptr<Look> look;
    Tint tint[2][COLOURS];   // [with the mod's vertex shader][which colour]
    std::vector<Elem> in;
    std::vector<UINT> psReads;
    u64 vs = 0, ps = 0;
    bool bones = false;
    const Fix *fix = nullptr;
    std::vector<UINT> needs;
    std::unique_ptr<Kept> kept;
    std::atomic<int> state{ 0 };
    ComPtr<ID3D12PipelineState> made;
};

inline Lock g_pl;
inline std::unordered_map<ID3D12PipelineState *, Pipe *> g_pipes;
inline std::atomic<UINT> g_made[4];   // how many pipelines were seen being made: described whole, as a stream, and both of those from the game's cache
inline std::unordered_map<ID3D12PipelineState *, std::string> g_lost;   // pipelines whose draws can't be followed, and why. Under g_pl

// vertex shaders, each kept once: many pipelines share them
inline Lock g_vsLock;

inline std::unordered_map<u64, std::vector<BYTE>> g_vsCode;
inline std::atomic<u64> g_vsBytes;

inline Pipe *pipeOf(ID3D12PipelineState *s) {
    Rd r(g_pl);
    auto i = g_pipes.find(s);
    return i == g_pipes.end() ? nullptr : i->second;
}

std::vector<UINT> reads(const void *p, size_t n);
void loadFixes();
void notePipe(void **pp, const D3D12_SHADER_BYTECODE &vs, const D3D12_SHADER_BYTECODE &ps, const D3D12_INPUT_LAYOUT_DESC &il,
                     const std::function<void(Kept &)> &keep, bool whole = true, const D3D12_GRAPHICS_PIPELINE_STATE_DESC *desc = nullptr);
void keepDesc(Kept &k, const D3D12_GRAPHICS_PIPELINE_STATE_DESC &d);
void noteStream(void **pp, const D3D12_PIPELINE_STATE_STREAM_DESC *d);
void makeFixed(Pipe *p);
void keepLook(Pipe *p, const D3D12_GRAPHICS_PIPELINE_STATE_DESC &d);
int tintState(Pipe *p, bool fixed, int colour);
