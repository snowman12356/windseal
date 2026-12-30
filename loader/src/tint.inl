// What's picked in Windseal turns yellow, and what a mod changes pink; Windseal picks the colour, and there are more (part of engine.cpp). GPL-3.0-or-later.
// Right after the thing itself it's drawn once more in the same place, with one plain colour and only into the target that holds its colour. Everything
// else the game wrote for it, such as which way it faces, stays, so its light and shadows do too.
#include "tint_shaders.h"

// vertex shaders, each kept once: many pipelines share them
static Lock g_vsLock;
static std::unordered_map<u64, std::vector<BYTE>> g_vsCode;
static std::atomic<u64> g_vsBytes;

static void keepLook(Pipe *p, const D3D12_GRAPHICS_PIPELINE_STATE_DESC &d) {
    if (!d.VS.pShaderBytecode || !d.PS.pShaderBytecode || d.HS.pShaderBytecode || d.DS.pShaderBytecode || d.GS.pShaderBytecode || !d.NumRenderTargets ||
        d.InputLayout.NumElements > 16)
        return;
    auto k = std::make_unique<Look>();
    k->d = d;
    k->root = d.pRootSignature;
    k->d.VS = k->d.PS = {};
    k->d.InputLayout = {};
    k->d.StreamOutput = {};
    k->d.CachedPSO = {};
    p->look = std::move(k);
    {
        Rd r(g_vsLock);
        if (g_vsCode.count(p->vs))
            return;
    }
    auto *b = (const BYTE *)d.VS.pShaderBytecode;
    std::vector<BYTE> code(b, b + d.VS.BytecodeLength);
    Wr w(g_vsLock);
    if (g_vsCode.emplace(p->vs, std::move(code)).second)
        g_vsBytes += d.VS.BytecodeLength;
}

static bool isDxil(const void *p, size_t n) {   // the newer kind of shader: a pipeline takes only one kind
    auto *b = (const BYTE *)p;
    if (n < 32 || memcmp(b, "DXBC", 4))
        return false;
    UINT k = *(const UINT *)(b + 28);
    for (UINT i = 0; i < k && i < 64 && 36 + 4 * (size_t)i <= n; i++) {
        UINT o = *(const UINT *)(b + 32 + 4 * i);
        if ((size_t)o + 4 <= n && !memcmp(b + o, "DXIL", 4))
            return true;
    }
    return false;
}

static bool isSrgb(DXGI_FORMAT f) { return f == DXGI_FORMAT_R8G8B8A8_UNORM_SRGB || f == DXGI_FORMAT_B8G8R8A8_UNORM_SRGB || f == DXGI_FORMAT_B8G8R8X8_UNORM_SRGB; }
static bool isGlow(DXGI_FORMAT f) { return f == DXGI_FORMAT_R11G11B10_FLOAT || f == DXGI_FORMAT_R16G16B16A16_FLOAT || f == DXGI_FORMAT_R32G32B32A32_FLOAT; }
static bool isColour(DXGI_FORMAT f) {   // could hold one: three parts or more
    return isSrgb(f) || isGlow(f) || f == DXGI_FORMAT_R8G8B8A8_UNORM || f == DXGI_FORMAT_B8G8R8A8_UNORM || f == DXGI_FORMAT_R10G10B10A2_UNORM || f == DXGI_FORMAT_R16G16B16A16_UNORM;
}

// where a thing's own colour goes: the target that's stored as sRGB, which only colours are. The real game (build 27614371) draws people into seven:
// 10 10 28 28 29 41 34, so that's the fifth. Without one it's the first, if that can hold a colour. -1 = nowhere
static int colourTarget(const D3D12_GRAPHICS_PIPELINE_STATE_DESC &d) {
    for (UINT i = 0; i < d.NumRenderTargets && i < 8; i++)
        if (isSrgb(d.RTVFormats[i]))
            return (int)i;
    return isColour(d.RTVFormats[0]) ? 0 : -1;
}

static void makeTint(Pipe *p, bool fixed, int colour) {
    Tint &t = p->tint[fixed][colour];
    auto d = p->look->d;
    const int target = colourTarget(d);
    // each target can blend by itself: a part that glows blends in the first one, and is as solid as any other in the rest
    const auto &blend = d.BlendState.RenderTarget[target > 0 && d.BlendState.IndependentBlendEnable ? target : 0];
    const auto &depth = d.DepthStencilState;
    const bool writes = depth.DepthEnable && depth.DepthWriteMask == D3D12_DEPTH_WRITE_MASK_ALL, solid = writes || !blend.BlendEnable;
    const bool light = target >= 0 && isGlow(d.RTVFormats[target]);   // finished light, not a colour
    std::string f;
    for (UINT i = 0; i < d.NumRenderTargets && i < 8; i++) {
        auto &b = d.BlendState.RenderTarget[d.BlendState.IndependentBlendEnable ? i : 0];
        f += (i ? " " : "") + std::to_string((int)d.RTVFormats[i]) + (b.BlendEnable ? "+" : "") + (b.RenderTargetWriteMask ? "" : "x");
    }
    f += ", depth " + std::to_string((int)d.DSVFormat) + (depth.DepthEnable ? " test " + std::to_string((int)depth.DepthFunc) : " no test") + (writes ? " written" : "");
    sayOnce("tint" + f, "colouring what's picked: targets of format %s; %s %d%s%s", f.c_str(), target < 0 ? "no place for a colour" : "written: number", target + 1, light ? ", as light" : "",
            solid ? "" : ", see-through");   // + = blends, x = not written
    if (target < 0) {
        t.state = 3;
        return;
    }
    if (fixed)
        d.VS = { p->fix->code.data(), p->fix->code.size() };
    else {
        Rd r(g_vsLock);
        auto i = g_vsCode.find(p->vs);
        if (i == g_vsCode.end()) {
            t.state = 3;
            return;
        }
        d.VS = { i->second.data(), i->second.size() };   // nothing is ever taken out of there
    }
    bool dxil = isDxil(d.VS.pShaderBytecode, d.VS.BytecodeLength);
    const bool through = !solid && (light || d.NumRenderTargets == 1);
    for (auto &c : g_tints)
        if ((int)c.target == target && c.colour == colour && c.how == (through ? 2 : light ? 1 : 0) && c.dxil == dxil)
            d.PS = { c.p, c.n };
    D3D12_INPUT_ELEMENT_DESC il[16];
    for (size_t i = 0; i < p->in.size(); i++) {
        auto &q = p->in[i];
        il[i] = { q.sem, q.idx, (DXGI_FORMAT)q.fmt, q.slot, q.off, q.rate ? D3D12_INPUT_CLASSIFICATION_PER_INSTANCE_DATA : D3D12_INPUT_CLASSIFICATION_PER_VERTEX_DATA, q.rate };
    }
    d.InputLayout = { p->in.empty() ? nullptr : il, (UINT)p->in.size() };
    d.pRootSignature = p->look->root.Get();
    d.BlendState = {};
    d.BlendState.IndependentBlendEnable = TRUE;
    for (UINT i = 0; i < 8; i++) {
        auto &b = d.BlendState.RenderTarget[i];
        b.SrcBlend = b.SrcBlendAlpha = D3D12_BLEND_ONE;
        b.DestBlend = b.DestBlendAlpha = D3D12_BLEND_ZERO;
        b.BlendOp = b.BlendOpAlpha = D3D12_BLEND_OP_ADD;
        b.LogicOp = D3D12_LOGIC_OP_NOOP;
        b.RenderTargetWriteMask = (int)i == target ? 7 : 0;   // not the fourth part: the game keeps other things there
        if (light || through) {   // colour x (1 + what's there): how bright 1 is differs from game to game, so what's there has to count too
            b.BlendEnable = TRUE;
            b.DestBlend = D3D12_BLEND_SRC_COLOR;
            if (through)
                b.SrcBlend = D3D12_BLEND_ZERO;   // see-through things lie over each other, ten hairs deep: only tinted, or they'd add up to white
        }
    }
    // only where the thing itself was just drawn, so holes in hair and cloth stay holes
    auto &z = d.DepthStencilState;
    if (z.DepthEnable && solid)
        z.DepthFunc = D3D12_COMPARISON_FUNC_EQUAL;
    z.DepthWriteMask = D3D12_DEPTH_WRITE_MASK_ZERO;
    z.StencilEnable = FALSE;
    HRESULT h = d.PS.pShaderBytecode ? g_dev->CreateGraphicsPipelineState(&d, IID_PPV_ARGS(&t.pso)) : E_FAIL;
    if (FAILED(h))
        warnOnce("tint", "something that's picked can't be coloured, so it blinks (%s)", errorText(h).c_str());
    t.state = SUCCEEDED(h) ? 2 : 3;
}

// 2 = there it is, 3 = never, else it's on its way
static int tintState(Pipe *p, bool fixed, int colour) {
    if (!p->look)
        return 3;
    Tint &t = p->tint[fixed][colour];
    int z = 0;
    if (t.state.compare_exchange_strong(z, 1)) {
        Tint *q = &t;
        inBackground(
            [=] {
                Own own;
                makeTint(p, fixed, colour);
            },
            [q] { q->state = 3; }, "the colour for what's picked");
    }
    return t.state;
}
