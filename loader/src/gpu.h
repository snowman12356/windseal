// Windseal loader: mod files on the graphics card. GPL-3.0-or-later.
#pragma once
#include "mods.h"
#include <wrl/client.h>
using Microsoft::WRL::ComPtr;
typedef D3D12_CPU_DESCRIPTOR_HANDLE Cpu;
typedef D3D12_GPU_DESCRIPTOR_HANDLE Gpu;

bool reached(ID3D12Fence *f, u64 value);   // the graphics card has done it. False too when the card was lost

struct GpuRes {
    ComPtr<ID3D12Resource> res;
    u64 va = 0, size = 0;
    UINT stride = 0;
    DXGI_FORMAT fmt = DXGI_FORMAT_UNKNOWN;
    bool buffer = false;
    Cpu srv{}, uav{};
    ~GpuRes();
};

struct GpuShader {
    std::vector<BYTE> vs, ps;
    ComPtr<ID3D12PipelineState> compute;
    std::mutex m;
    std::map<int, ComPtr<ID3D12PipelineState>> draw;
};

// every custom shader sees the same table: t0-t127, then b0-b13, then u0-u7
enum { T_SRV = 0, T_CBV = 128, T_UAV = 142, T_ALL = 150 };

static const UINT MOSTSTRIDE = 2048;   // of a vertex or structured buffer, says DirectX
extern ID3D12Device *g_dev;
extern ComPtr<ID3D12RootSignature> g_shaderRoot;
extern UINT g_inc;
extern Cpu g_nullBlock;
bool gpuStart(ID3D12Device *dev);   // once, when the game's device is known
Cpu cpuSlot();
void cpuFree(Cpu c);   // room for one descriptor
void inBackground(std::function<void()> f, std::function<void()> failed = {}, const std::string &name = "letting go of old mods");   // failed: when f throws
std::string busyWith(size_t *queued, u64 *since);   // for the log: what's being loaded, since when (0 = nothing), and how much waits
void wantResource(Resource *r, std::shared_ptr<Mods> keep);
void wantShader(Shader *s, std::shared_ptr<Mods> keep);
D3D_PRIMITIVE_TOPOLOGY topologyOf(const Shader &s);   // what it draws: triangles, unless it says otherwise
ID3D12PipelineState *drawPipeline(Shader *s, GpuShader *g, DXGI_FORMAT target);
extern thread_local int t_own;   // above 0: the loader's own DirectX calls, which the hooks let through

struct Own {
    Own() { t_own++; }

    ~Own() { t_own--; }
};
