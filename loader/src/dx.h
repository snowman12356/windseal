// Windseal loader: DirectX 12's own functions by number, locks, what the log counts, and which pictures the graphics card has finished. GPL-3.0-or-later.
#pragma once
#include "gpu.h"
#include <algorithm>
#include <string.h>

// ---- function numbers in DirectX's own tables ----
enum {
    D_CreateGraphicsPipelineState = 10,
    D_CreateDescriptorHeap = 14,
    D_CreateRootSignature = 16,
    D_CreateCBV = 17,
    D_CreateSRV = 18,
    D_CreateUAV = 19,
    D_CopyDescriptors = 23,
    D_CopyDescriptorsSimple = 24,
    D_CreateCommitted = 27,
    D_CreatePlaced = 29,
    D_CreatePipelineLibrary = 44,
    D_CreatePipelineState = 47,
    D_CreateCommitted1 = 53,
    D_CreateCommitted2 = 69,
    D_CreatePlaced1 = 70,
    D_CreateCommitted3 = 76,
    D_CreatePlaced2 = 77
};

enum {
    L_Close = 9,
    L_Reset = 10,
    L_ClearState = 11,
    L_DrawInstanced = 12,
    L_DrawIndexedInstanced = 13,
    L_CopyBufferRegion = 15,
    L_CopyResource = 17,
    L_SetPipelineState = 25,
    L_SetDescriptorHeaps = 28,
    L_SetGraphicsRootSignature = 30,
    L_SetGraphicsTable = 32,
    L_SetGraphicsCBV = 38,
    L_SetGraphicsSRV = 40,
    L_IASetIndexBuffer = 43,
    L_IASetVertexBuffers = 44,
    L_ExecuteIndirect = 59,
    L_ExecuteBundle = 27,
    L_DispatchMesh = 79,
    L_COUNT = 80
};

typedef ID3D12Device Dev;
typedef ID3D12GraphicsCommandList List;
#define H(ret, name, ...)                                                                                                                                      \
    typedef ret(STDMETHODCALLTYPE *F_##name)(__VA_ARGS__);                                                                                                     \
    inline F_##name o_##name;
H(HRESULT, CreateGPS, Dev *, const D3D12_GRAPHICS_PIPELINE_STATE_DESC *, REFIID, void **)
H(HRESULT, CreatePS, Dev *, const D3D12_PIPELINE_STATE_STREAM_DESC *, REFIID, void **)
H(HRESULT, CreateLib, Dev *, const void *, SIZE_T, REFIID, void **)
H(HRESULT, LibLoadG, void *, LPCWSTR, const D3D12_GRAPHICS_PIPELINE_STATE_DESC *, REFIID, void **)
H(HRESULT, LibLoadS, void *, LPCWSTR, const D3D12_PIPELINE_STATE_STREAM_DESC *, REFIID, void **)
H(HRESULT, CreateHeap, Dev *, const D3D12_DESCRIPTOR_HEAP_DESC *, REFIID, void **)
H(HRESULT, CreateSig, Dev *, const D3D12_COMMAND_SIGNATURE_DESC *, ID3D12RootSignature *, REFIID, void **)
H(HRESULT, CreateRoot, Dev *, UINT, const void *, SIZE_T, REFIID, void **)
H(void, CBV, Dev *, const D3D12_CONSTANT_BUFFER_VIEW_DESC *, Cpu)
H(void, SRV, Dev *, ID3D12Resource *, const D3D12_SHADER_RESOURCE_VIEW_DESC *, Cpu)
H(void, UAV, Dev *, ID3D12Resource *, ID3D12Resource *, const D3D12_UNORDERED_ACCESS_VIEW_DESC *, Cpu)
H(void, Copy, Dev *, UINT, const Cpu *, const UINT *, UINT, const Cpu *, const UINT *, D3D12_DESCRIPTOR_HEAP_TYPE)
H(void, CopySimple, Dev *, UINT, Cpu, Cpu, D3D12_DESCRIPTOR_HEAP_TYPE)
H(HRESULT, Com0, Dev *, const D3D12_HEAP_PROPERTIES *, D3D12_HEAP_FLAGS, const D3D12_RESOURCE_DESC *, D3D12_RESOURCE_STATES, const D3D12_CLEAR_VALUE *, REFIID,
  void **)
H(HRESULT, Pla0, Dev *, ID3D12Heap *, UINT64, const D3D12_RESOURCE_DESC *, D3D12_RESOURCE_STATES, const D3D12_CLEAR_VALUE *, REFIID, void **)
H(HRESULT, Com1, Dev *, const D3D12_HEAP_PROPERTIES *, D3D12_HEAP_FLAGS, const D3D12_RESOURCE_DESC *, D3D12_RESOURCE_STATES, const D3D12_CLEAR_VALUE *, void *,
  REFIID, void **)
H(HRESULT, Com2, Dev *, const D3D12_HEAP_PROPERTIES *, D3D12_HEAP_FLAGS, const void *, D3D12_RESOURCE_STATES, const D3D12_CLEAR_VALUE *, void *, REFIID,
  void **)
H(HRESULT, Pla1, Dev *, ID3D12Heap *, UINT64, const void *, D3D12_RESOURCE_STATES, const D3D12_CLEAR_VALUE *, REFIID, void **)
H(HRESULT, Com3, Dev *, const D3D12_HEAP_PROPERTIES *, D3D12_HEAP_FLAGS, const void *, int, const D3D12_CLEAR_VALUE *, void *, UINT32, const DXGI_FORMAT *,
  REFIID, void **)
H(HRESULT, Pla2, Dev *, ID3D12Heap *, UINT64, const void *, int, const D3D12_CLEAR_VALUE *, UINT32, const DXGI_FORMAT *, REFIID, void **)
// A list's functions. Newer DirectX versions (the game brings one) give each list a table of its own when it is reset, which
// leads straight into the graphics driver, so what to call in the end depends on the list.
inline void *&ownFn(List *l, int slot);
#define HL(ret, name, slot, ...)                                                                                                                               \
    typedef ret(STDMETHODCALLTYPE *F_##name)(__VA_ARGS__);                                                                                                     \
    struct T_##name {                                                                                                                                          \
        F_##name t;                                                                                                                                            \
        template <class... A> ret operator()(List *l, A... a) const {                                                                                          \
            void *f = ownFn(l, slot);                                                                                                                          \
            return (f ? (F_##name)f : t)(l, a...);                                                                                                             \
        }                                                                                                                                                      \
    };                                                                                                                                                         \
    inline T_##name o_##name;
HL(HRESULT, Close, L_Close, List *)
HL(HRESULT, Reset, L_Reset, List *, ID3D12CommandAllocator *, ID3D12PipelineState *)
HL(void, ClearState, L_ClearState, List *, ID3D12PipelineState *)
HL(void, Draw, L_DrawInstanced, List *, UINT, UINT, UINT, UINT)
HL(void, DrawIx, L_DrawIndexedInstanced, List *, UINT, UINT, UINT, INT, UINT)
HL(void, CopyBuf, L_CopyBufferRegion, List *, ID3D12Resource *, UINT64, ID3D12Resource *, UINT64, UINT64)
HL(void, CopyRes, L_CopyResource, List *, ID3D12Resource *, ID3D12Resource *)
HL(void, SetPso, L_SetPipelineState, List *, ID3D12PipelineState *)
HL(void, SetHeaps, L_SetDescriptorHeaps, List *, UINT, ID3D12DescriptorHeap *const *)
HL(void, SetRoot, L_SetGraphicsRootSignature, List *, ID3D12RootSignature *)
HL(void, SetTable, L_SetGraphicsTable, List *, UINT, Gpu)
HL(void, SetRootCbv, L_SetGraphicsCBV, List *, UINT, D3D12_GPU_VIRTUAL_ADDRESS)
HL(void, SetRootSrv, L_SetGraphicsSRV, List *, UINT, D3D12_GPU_VIRTUAL_ADDRESS)
HL(void, SetIb, L_IASetIndexBuffer, List *, const D3D12_INDEX_BUFFER_VIEW *)
HL(void, SetVb, L_IASetVertexBuffers, List *, UINT, UINT, const D3D12_VERTEX_BUFFER_VIEW *)
HL(void, Bundle, L_ExecuteBundle, List *, List *)
HL(void, Mesh, L_DispatchMesh, List *, UINT, UINT, UINT)
HL(void, Indirect, L_ExecuteIndirect, List *, ID3D12CommandSignature *, UINT, ID3D12Resource *, UINT64, ID3D12Resource *, UINT64)
H(HRESULT, Present, IDXGISwapChain *, UINT, UINT)
H(HRESULT, Present1, IDXGISwapChain *, UINT, UINT, const DXGI_PRESENT_PARAMETERS *)
H(HRESULT, Chain, IDXGIFactory *, IUnknown *, DXGI_SWAP_CHAIN_DESC *, IDXGISwapChain **)
H(HRESULT, ChainHwnd, IDXGIFactory2 *, IUnknown *, HWND, const DXGI_SWAP_CHAIN_DESC1 *, const DXGI_SWAP_CHAIN_FULLSCREEN_DESC *, IDXGIOutput *,
  IDXGISwapChain1 **)
H(HRESULT, ChainComp, IDXGIFactory2 *, IUnknown *, const DXGI_SWAP_CHAIN_DESC1 *, IDXGIOutput *, IDXGISwapChain1 **)

struct Lock {
    SRWLOCK l = SRWLOCK_INIT;
};

struct Rd {
    Lock &k;

    Rd(Lock &x) : k(x) { AcquireSRWLockShared(&k.l); }

    ~Rd() { ReleaseSRWLockShared(&k.l); }
};

struct Wr {
    Lock &k;

    Wr(Lock &x) : k(x) { AcquireSRWLockExclusive(&k.l); }

    ~Wr() { ReleaseSRWLockExclusive(&k.l); }
};

// ---- for the log ----
inline const char IDLE[] = "idle";

inline u64 micros();

struct Beat {   // see pulse.cpp
    std::atomic<u64> pictures, skipped, since, last, gap, own, ownMost, modsAt;
    std::atomic<bool> device, chain, up;
    std::atomic<const char *> stage{ IDLE }, finding{ IDLE };   // what the loader is doing for the picture, and for Windseal
};

inline Beat g_beat;

struct Stage {
    std::atomic<const char *> &a;
    const char *was;

    Stage(std::atomic<const char *> &x, const char *now) : a(x), was(x.exchange(now)) {}

    ~Stage() { a = was; }
};

enum { T_DRAWS, T_NOPIPE, T_NOID, T_MOD, T_DROPPED, T_COUNT };

inline std::atomic<u64> g_tally[T_COUNT];   // each list counts for itself and adds it here when it's closed, so threads don't wait for each other

// ---- frames: what the graphics card has finished ----
inline std::atomic<u64> g_now{ 1 };

inline ComPtr<ID3D12Fence> g_done;
inline u64 doneFrame() { return g_done ? g_done->GetCompletedValue() : 0; }

struct Ring {   // descriptors handed out in blocks and used again once the frames that saw them are over
    static const UINT CHUNK = 256;
    Cpu cpu{};
    Gpu gpu{};
    UINT inc = 0, count = 0, cur = 0;
    std::vector<u64> stamp;
    Lock l;

    void init(Cpu c, Gpu g, UINT i, UINT n) {
        cpu = c;
        gpu = g;
        inc = i;
        count = n / CHUNK * CHUNK;
        stamp.assign(count / CHUNK, 0);
        cur = 0;
    }

    bool take(UINT n, Cpu *c, Gpu *g) {
        if (!n || n > count)
            return false;
        Wr w(l);
        UINT at = cur + n > count ? 0 : cur, a = at / CHUNK, b = (at + n - 1) / CHUNK;
        u64 done = doneFrame(), now = g_now;
        bool shared = at && at % CHUNK;
        for (UINT k = a; k <= b; k++)
            if (!(k == a && shared) && stamp[k] && done < stamp[k])
                return false;
        for (UINT k = a; k <= b; k++)
            stamp[k] = now + 3;
        cur = at + n;
        c->ptr = cpu.ptr + (SIZE_T)at * inc;
        g->ptr = gpu.ptr + (u64)at * inc;
        return true;
    }
};
