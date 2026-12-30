// How a pipeline that is described as a stream is read. No game, no graphics card and no loader needed
// cl /EHsc /std:c++17 stream.cpp, then: stream.exe
#include "../src/stream.h"
#include <stdio.h>
#include <string.h>
static int bad;

static void check(const char *what, bool ok) {
    printf("%s %s\n", ok ? "ok   " : "BREAK", what);
    bad += !ok;
}

template <int T, class V> struct alignas(void *) Sub {   // laid out as Microsoft's helpers do it
    UINT type = T;
    V v{};
};

int main() {
    const char code[] = "shader";
    struct {
        Sub<0, void *> root;
        Sub<1, D3D12_SHADER_BYTECODE> vs;
        Sub<12, D3D12_INPUT_LAYOUT_DESC> in;
        Sub<9, UINT> mask;
        Sub<27, D3D12_RASTERIZER_DESC1> ras;
        Sub<28, D3D12_RASTERIZER_DESC2> ras2;
        Sub<26, D3D12_DEPTH_STENCIL_DESC2> depth;
        Sub<21, D3D12_DEPTH_STENCIL_DESC1> depth1;
        Sub<15, D3D12_RT_FORMAT_ARRAY> rt;
        Sub<2, D3D12_SHADER_BYTECODE> ps;
    } a;
    a.vs.v = { code, 6 };
    a.ps.v = { code + 1, 5 };
    auto r = parts(&a, sizeof a);
    check("every known part is found", r.size() == 10 && r[1].type == 1 && r.back().type == 2);
    check("the shaders are where they should be", r.size() == 10 && !memcmp((char *)&a + r[1].at, &a.vs.v, 16) && !memcmp((char *)&a + r.back().at, &a.ps.v, 16));
    struct {
        Sub<1, D3D12_SHADER_BYTECODE> vs;
        Sub<2, D3D12_SHADER_BYTECODE> ps;
        Sub<40, UINT64> odd;
        Sub<12, D3D12_INPUT_LAYOUT_DESC> in;
    } b;
    UINT odd = ~0u;
    r = parts(&b, sizeof b, &odd);
    check("an unknown part: what comes before it is kept, and it's named", r.size() == 2 && odd == 40);
    check("without asking for that it's all or nothing", parts(&b, sizeof b).empty());
    odd = ~0u;
    check("cut short: nothing, and no kind is blamed", parts(&a, 60, &odd).empty() && odd == ~0u);
    printf(bad ? "== %d BROKEN\n" : "== all fine\n", bad);
    return bad;
}
