// The game's pipelines, see pipes.h. GPL-3.0-or-later.
#include "pipes.h"
#include "stream.h"

static std::unordered_map<u64, Fix> g_fixes;

std::vector<UINT> reads(const void *p, size_t n) {   // which t numbers a DXIL shader reads, from its PSV0 part
    std::vector<UINT> r;
    auto *b = (const BYTE *)p;
    auto u = [&](size_t i) {
        return i + 4 <= n ? *(const UINT *)(b + i) : 0u;
    };
    if (n < 40 || memcmp(b, "DXBC", 4))
        return r;
    for (UINT i = 0, k = u(28); i < k && i < 64; i++) {
        size_t o = u(32 + 4 * i);
        if (o + 8 > n || memcmp(b + o, "PSV0", 4))
            continue;
        size_t q = o + 8;
        UINT ri = u(q), nr = u(q + 4 + ri);
        if (!nr || nr > 4096)
            break;
        UINT rs = u(q + 8 + ri);
        if (rs < 16)
            break;
        for (UINT z = 0; z < nr; z++) {
            size_t e = q + 12 + ri + (size_t)rs * z;
            UINT t = u(e), sp = u(e + 4), lo = u(e + 8), hi = u(e + 12);
            if (t >= 3 && t <= 5 && !sp)
                for (UINT x = lo; x <= hi && x < 128; x++)
                    r.push_back(x);
        }
        break;
    }
    return r;
}

static bool away(const std::wstring &at) {   // a link to another computer, which isn't asked anything
    if (!leadsAway(at))
        return false;
    warn("%s isn't used: it leads to another computer", narrow(at).c_str());
    return true;
}

static void fixesIn(const std::wstring &dir) {
    if (away(dir))
        return;
    WIN32_FIND_DATAW d;
    HANDLE h = FindFirstFileW((dir + L"\\*-vs.dxil").c_str(), &d);
    if (h == INVALID_HANDLE_VALUE)
        return;
    do {
        u64 id = wcstoull(d.cFileName, 0, 16);
        const std::wstring at = dir + L"\\" + d.cFileName;
        Fix f;
        if ((d.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) && away(at))
            continue;
        if (g_fixes.count(id))
            say("%s isn't used: there's another one for that shader", narrow(at).c_str());
        else if (!id)
            warn("%s isn't used: its name has to start with the 16 characters of the game's shader ID", narrow(at).c_str());
        else if (!readFile(at, f.code, TEXTMOST))
            warn("%s isn't used: it can't be read (Windows error %lu)", narrow(at).c_str(), GetLastError());
        else if (f.code.size() <= 32 || memcmp(f.code.data(), "DXBC", 4))
            warn("%s isn't used: it isn't a finished shader", narrow(at).c_str());
        else {
            f.reads = reads(f.code.data(), f.code.size());
            g_fixes[id] = std::move(f);
        }
    } while (FindNextFileW(h, &d));
    FindClose(h);
}

// a mod can bring its own, in a folder of that name. Mods that are off count too: they may be switched on while the game runs, and a shader is only used by a
// mod that draws
static void fixesUnder(const std::wstring &at, int depth, Trail &trail) {
    WIN32_FIND_DATAW d;
    HANDLE h = FindFirstFileW((at + L"\\*").c_str(), &d);
    if (h == INVALID_HANDLE_VALUE)
        return;
    do {
        std::wstring n = d.cFileName;
        if (!(d.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) || n == L"." || n == L"..")
            continue;
        if (!_wcsicmp(n.c_str(), L"ShaderFixes_DX12"))
            fixesIn(at + L"\\" + n);
        else if (depth < 8) {
            const std::wstring to = at + L"\\" + n;
            const bool link = (d.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
            if ((!link || !away(to)) && trail.enter(to, link)) {
                fixesUnder(to, depth + 1, trail);
                trail.leave();
            }
        }
    } while (FindNextFileW(h, &d));
    FindClose(h);
}

void loadFixes() {
    fixesIn(g_modsDir + L"\\ShaderFixes_DX12");
    const std::wstring mods = g_modsDir + L"\\Mods";
    if (!away(mods)) {
        Trail trail(mods);
        fixesUnder(mods, 0, trail);
    }
    say("%zu replacement vertex shaders", g_fixes.size());
}

void notePipe(void **pp, const D3D12_SHADER_BYTECODE &vs, const D3D12_SHADER_BYTECODE &ps, const D3D12_INPUT_LAYOUT_DESC &il,
                     const std::function<void(Kept &)> &keep, bool whole, const D3D12_GRAPHICS_PIPELINE_STATE_DESC *desc) {
    if (!pp || !*pp || t_own)
        return;
    ComPtr<ID3D12PipelineState> s;
    if (FAILED(((IUnknown *)*pp)->QueryInterface(IID_PPV_ARGS(&s))))
        return;
    auto *p = new Pipe();
    if (vs.pShaderBytecode)
        p->vs = shaderHash(vs.pShaderBytecode, vs.BytecodeLength);
    if (ps.pShaderBytecode) {
        p->ps = shaderHash(ps.pShaderBytecode, ps.BytecodeLength);
        p->psReads = reads(ps.pShaderBytecode, ps.BytecodeLength);
    }
    for (UINT k = 0; il.pInputElementDescs && k < il.NumElements && k < 16; k++) {
        auto &q = il.pInputElementDescs[k];
        Elem x = {};
        strncpy_s(x.sem, q.SemanticName, 31);
        x.idx = q.SemanticIndex;
        x.fmt = q.Format;
        x.slot = q.InputSlot;
        x.off = q.AlignedByteOffset;
        x.rate = q.InstanceDataStepRate;
        p->in.push_back(x);
        p->bones |= !_stricmp(x.sem, "BLENDWEIGHT");
    }
    auto f = g_fixes.find(p->vs);
    if (whole && f != g_fixes.end()) {
        p->fix = &f->second;
        auto was = reads(vs.pShaderBytecode, vs.BytecodeLength);
        for (UINT t : f->second.reads)
            if (std::find(was.begin(), was.end(), t) == was.end())
                p->needs.push_back(t);
        p->kept = std::make_unique<Kept>();
        keep(*p->kept);
    }
    if (desc)
        keepLook(p, *desc);
    Wr w(g_pl);
    g_lost.erase(s.Get());
    g_pipes[s.Get()] = p;   // an old one stays: a list may still point at it, and they are small
}

static void ownInput(Kept &k, D3D12_INPUT_LAYOUT_DESC &il) {
    auto *e = (D3D12_INPUT_ELEMENT_DESC *)k.own(il.pInputElementDescs, il.NumElements);
    for (UINT i = 0; e && i < il.NumElements; i++)
        e[i].SemanticName = k.own(e[i].SemanticName, strlen(e[i].SemanticName) + 1);
    il.pInputElementDescs = e;
}

static void ownCode(Kept &k, D3D12_SHADER_BYTECODE &c) { c.pShaderBytecode = k.own((const BYTE *)c.pShaderBytecode, c.BytecodeLength); }

void keepDesc(Kept &k, const D3D12_GRAPHICS_PIPELINE_STATE_DESC &d) {
    k.d = d;
    k.root = d.pRootSignature;
    k.d.VS = {};
    ownCode(k, k.d.PS);
    ownCode(k, k.d.DS);
    ownCode(k, k.d.HS);
    ownCode(k, k.d.GS);
    ownInput(k, k.d.InputLayout);
    k.d.StreamOutput = {};
    k.d.CachedPSO = {};
}

static void lose(void **pp, const std::string &why) {   // also when an older pipeline had the same address: its shaders aren't in use there any more
    ComPtr<ID3D12PipelineState> s;
    if (!pp || !*pp || FAILED(((IUnknown *)*pp)->QueryInterface(IID_PPV_ARGS(&s))))
        return;
    warnOnce("lost" + why, "a pipeline that can't be followed: %s", why.c_str());
    Wr w(g_pl);
    g_pipes.erase(s.Get());
    g_lost[s.Get()] = why;
}

void noteStream(void **pp, const D3D12_PIPELINE_STATE_STREAM_DESC *d) {
    if (!d || !d->pPipelineStateSubobjectStream || t_own)
        return;
    UINT odd = ~0u;
    auto ps = parts(d->pPipelineStateSubobjectStream, d->SizeInBytes, &odd);
    bool compute = false, mesh = false;
    auto *b = (const BYTE *)d->pPipelineStateSubobjectStream;
    D3D12_SHADER_BYTECODE v{}, p{};
    D3D12_INPUT_LAYOUT_DESC il{};
    for (auto &x : ps) {
        if (x.type == 12)
            il = *(const D3D12_INPUT_LAYOUT_DESC *)(b + x.at);
        if (x.type == 1)
            v = *(const D3D12_SHADER_BYTECODE *)(b + x.at);
        if (x.type == 2)
            p = *(const D3D12_SHADER_BYTECODE *)(b + x.at);
        compute |= x.type == 6;
        mesh |= x.type == 25;
    }
    if (odd != ~0u)
        sayOnce("odd" + std::to_string(odd), "a pipeline has a part of kind %u, which isn't known; read up to there: %zu parts, %s vertex shader", odd, ps.size(),
                v.pShaderBytecode ? "with its" : "no");
    if (!v.pShaderBytecode) {
        if (!compute)
            lose(pp, mesh ? "drawn with a mesh shader" : odd != ~0u ? "it has a part of kind " + std::to_string(odd) : ps.empty() ? "it couldn't be read" : "no vertex shader in it");
        return;
    }
    notePipe(pp, v, p, il, [&](Kept &k) {
        k.stream.assign(b, b + d->SizeInBytes);
        for (auto &x : ps) {
            BYTE *q = k.stream.data() + x.at;
            if (x.type == 0)
                k.root = *(ID3D12RootSignature **)q;
            if ((x.type >= 2 && x.type <= 5))
                ownCode(k, *(D3D12_SHADER_BYTECODE *)q);
            if (x.type == 1 || x.type == 19)
                memset(q, 0, 16);
            if (x.type == 7)
                memset(q, 0, sizeof(D3D12_STREAM_OUTPUT_DESC));
            if (x.type == 12)
                ownInput(k, *(D3D12_INPUT_LAYOUT_DESC *)q);
            if (x.type == 22)
                memset(q, 0, PART[22].size);
        }
    }, odd == ~0u);
}

void makeFixed(Pipe *p) {   // the game's pipeline with the mod's vertex shader
    Kept &k = *p->kept;
    D3D12_SHADER_BYTECODE vs = { p->fix->code.data(), p->fix->code.size() };
    HRESULT hr;
    if (k.stream.empty()) {
        k.d.VS = vs;
        hr = g_dev->CreateGraphicsPipelineState(&k.d, IID_PPV_ARGS(&p->made));
    } else {
        for (auto &x : parts(k.stream.data(), k.stream.size()))
            if (x.type == 1)
                *(D3D12_SHADER_BYTECODE *)(k.stream.data() + x.at) = vs;
        ComPtr<ID3D12Device2> d2;
        hr = g_dev->QueryInterface(IID_PPV_ARGS(&d2));
        D3D12_PIPELINE_STATE_STREAM_DESC sd = { k.stream.size(), k.stream.data() };
        if (SUCCEEDED(hr))
            hr = d2->CreatePipelineState(&sd, IID_PPV_ARGS(&p->made));
    }
    if (FAILED(hr))
        warn("replacement shader for vs %016llx not accepted (%s)", p->vs, errorText(hr).c_str());
    p->kept.reset();
    p->state = SUCCEEDED(hr) ? 2 : 3;
}
