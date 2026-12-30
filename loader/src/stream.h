// Windseal loader: the parts of a pipeline that is described as a stream. GPL-3.0-or-later.
#pragma once
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <d3d12.h>
#include <vector>

struct Part {
    UINT type;
    size_t at;
};

static const struct {
    UINT size, align;
} PART[] = { { 8, 8 },
             { 16, 8 },
             { 16, 8 },
             { 16, 8 },
             { 16, 8 },
             { 16, 8 },
             { 16, 8 },
             { sizeof(D3D12_STREAM_OUTPUT_DESC), 8 },
             { sizeof(D3D12_BLEND_DESC), 4 },
             { 4, 4 },
             { sizeof(D3D12_RASTERIZER_DESC), 4 },
             { sizeof(D3D12_DEPTH_STENCIL_DESC), 4 },
             { 16, 8 },
             { 4, 4 },
             { 4, 4 },
             { sizeof(D3D12_RT_FORMAT_ARRAY), 4 },
             { 4, 4 },
             { 8, 4 },
             { 4, 4 },
             { 16, 8 },
             { 4, 4 },
             { sizeof(D3D12_DEPTH_STENCIL_DESC1), 4 },
             { sizeof(D3D12_VIEW_INSTANCING_DESC), 8 },
             { 0, 0 },
             { 16, 8 },
             { 16, 8 },
             { sizeof(D3D12_DEPTH_STENCIL_DESC2), 4 },
             { sizeof(D3D12_RASTERIZER_DESC1), 4 },
             { sizeof(D3D12_RASTERIZER_DESC2), 4 } };

// bad: the first kind of part that isn't known. How long that one is can't be told either, so only what comes before it is returned.
// Without bad it's all or nothing
static std::vector<Part> parts(const void *p, size_t n, UINT *bad = nullptr) {
    std::vector<Part> r;
    auto *b = (const BYTE *)p;
    for (size_t at = 0; at + 4 <= n;) {
        UINT t = *(const UINT *)(b + at);
        if (t >= _countof(PART) || !PART[t].size) {
            if (!bad)
                return {};
            *bad = t;
            return r;
        }
        size_t q = (at + 4 + PART[t].align - 1) & ~(size_t)(PART[t].align - 1);
        if (q + PART[t].size > n)
            return {};
        r.push_back({ t, q });
        at = (q + PART[t].size + 7) & ~(size_t)7;
    }
    return r;
}
