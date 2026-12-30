// Windseal loader: mod files on the graphics card. Loading happens on a thread of its own, so the game never waits. GPL-3.0-or-later.
#include "gpu.h"
#include <condition_variable>
#include <d3dcompiler.h>
#include <deque>
#include <DirectXPackedVector.h>
#include <math.h>
#include <thread>

ID3D12Device *g_dev;
ComPtr<ID3D12RootSignature> g_shaderRoot;
UINT g_inc;
Cpu g_nullBlock;
thread_local int t_own;
static ComPtr<ID3D12DescriptorHeap> s_cpu;
static std::vector<UINT> s_free;
static UINT s_next;
static std::mutex s_cm;
static const UINT CPU_SLOTS = 65536;
static ComPtr<ID3D12CommandQueue> s_q;
static ComPtr<ID3D12CommandAllocator> s_al;
static ComPtr<ID3D12GraphicsCommandList> s_list;
static ComPtr<ID3D12Fence> s_f;
static u64 s_fv;
static HANDLE s_ev;

Cpu cpuSlot() {
    std::lock_guard<std::mutex> l(s_cm);
    UINT i;
    if (!s_free.empty()) {
        i = s_free.back();
        s_free.pop_back();
    } else if (s_next < CPU_SLOTS)
        i = s_next++;
    else
        return {};
    return { s_cpu->GetCPUDescriptorHandleForHeapStart().ptr + (SIZE_T)i * g_inc };
}

void cpuFree(Cpu c) {
    if (!c.ptr)
        return;
    std::lock_guard<std::mutex> l(s_cm);
    s_free.push_back((UINT)((c.ptr - s_cpu->GetCPUDescriptorHandleForHeapStart().ptr) / g_inc));
}

GpuRes::~GpuRes() {
    cpuFree(srv);
    cpuFree(uav);
}

static std::mutex s_wm;
static std::condition_variable s_wc;

struct Work {
    std::function<void()> f, failed;
    std::string name;
};

static std::deque<Work> s_work;
static std::string s_busy;
static u64 s_since;   // all three under s_wm

std::string busyWith(size_t *queued, u64 *since) {
    std::lock_guard<std::mutex> l(s_wm);
    *queued = s_work.size();
    *since = s_since;
    return s_busy;
}

static void work(const Work &w) {
    Doing now("loading in the background", w.name.c_str());
    try {
        w.f();
    } catch (const std::exception &e) {   // no memory, mostly: that one thing is left out
        warn("%s couldn't be loaded: %s", w.name.c_str(), e.what());
        if (w.failed)
            w.failed();
    }
}

static void workSafe(const Work &w) {
    __try {
        work(w);
    } __except (fault(GetExceptionInformation())) {
        recover(GetExceptionCode());
    }
}

static void workLoop() {
    Own own;
    SetThreadPriority(GetCurrentThread(), THREAD_PRIORITY_BELOW_NORMAL);
    for (;;) {
        Work w;
        {
            std::unique_lock<std::mutex> l(s_wm);
            s_wc.wait(l, [] { return !s_work.empty(); });
            w = std::move(s_work.front());
            s_work.pop_front();
            s_busy = w.name;
            s_since = GetTickCount64();
        }
        workSafe(w);
        std::lock_guard<std::mutex> l(s_wm);
        if (GetTickCount64() - s_since > 3000)
            say("%s took %llu ms", s_busy.c_str(), GetTickCount64() - s_since);
        s_since = 0;
    }
}

void inBackground(std::function<void()> f, std::function<void()> failed, const std::string &name) {
    static std::once_flag o;
    std::call_once(o, [] { std::thread(workLoop).detach(); });
    {
        std::lock_guard<std::mutex> l(s_wm);
        s_work.push_back({ std::move(f), std::move(failed), name });
    }
    s_wc.notify_one();
}

bool gpuStart(ID3D12Device *d) {
    Own own;
    g_inc = d->GetDescriptorHandleIncrementSize(D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV);
    D3D12_DESCRIPTOR_HEAP_DESC h = { D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV, CPU_SLOTS };
    if (!works("start: the table for mod files", d->CreateDescriptorHeap(&h, IID_PPV_ARGS(&s_cpu))))
        return false;
    D3D12_COMMAND_QUEUE_DESC q = {};
    if (!works("start: a queue for mod files", d->CreateCommandQueue(&q, IID_PPV_ARGS(&s_q))) ||
        !works("start: an allocator for mod files", d->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&s_al))) ||
        !works("start: a list for mod files", d->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, s_al.Get(), 0, IID_PPV_ARGS(&s_list))) ||
        !works("start: closing the list for mod files", s_list->Close()) ||
        !works("start: a fence for mod files", d->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&s_f))))
        return false;
    s_ev = CreateEventW(0, 0, 0, 0);
    // empty descriptors for everything a custom shader doesn't get
    g_nullBlock = s_cpu->GetCPUDescriptorHandleForHeapStart();
    s_next = T_ALL;
    auto at = [&](UINT i) {
        return Cpu{ g_nullBlock.ptr + (SIZE_T)i * g_inc };
    };
    D3D12_SHADER_RESOURCE_VIEW_DESC sv = { DXGI_FORMAT_R8G8B8A8_UNORM, D3D12_SRV_DIMENSION_TEXTURE2D, D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING };
    sv.Texture2D.MipLevels = 1;
    for (UINT i = 0; i < T_CBV; i++)
        d->CreateShaderResourceView(0, &sv, at(i));
    D3D12_CONSTANT_BUFFER_VIEW_DESC cv = {};
    for (UINT i = T_CBV; i < T_UAV; i++)
        d->CreateConstantBufferView(&cv, at(i));
    D3D12_UNORDERED_ACCESS_VIEW_DESC uv = { DXGI_FORMAT_R32_UINT, D3D12_UAV_DIMENSION_BUFFER };
    uv.Buffer.NumElements = 1;
    for (UINT i = T_UAV; i < T_ALL; i++)
        d->CreateUnorderedAccessView(0, 0, &uv, at(i));
    D3D12_DESCRIPTOR_RANGE r[3] = { { D3D12_DESCRIPTOR_RANGE_TYPE_SRV, 128, 0, 0, T_SRV },
                                    { D3D12_DESCRIPTOR_RANGE_TYPE_CBV, 14, 0, 0, T_CBV },
                                    { D3D12_DESCRIPTOR_RANGE_TYPE_UAV, 8, 0, 0, T_UAV } };
    D3D12_ROOT_PARAMETER p = {};
    p.ParameterType = D3D12_ROOT_PARAMETER_TYPE_DESCRIPTOR_TABLE;
    p.DescriptorTable = { 3, r };
    D3D12_STATIC_SAMPLER_DESC s[4] = {};
    for (UINT i = 0; i < 4; i++) {
        s[i].Filter = i & 1 ? D3D12_FILTER_MIN_MAG_MIP_POINT : D3D12_FILTER_MIN_MAG_MIP_LINEAR;
        s[i].AddressU = s[i].AddressV = s[i].AddressW = i & 2 ? D3D12_TEXTURE_ADDRESS_MODE_WRAP : D3D12_TEXTURE_ADDRESS_MODE_CLAMP;
        s[i].MaxLOD = D3D12_FLOAT32_MAX;
        s[i].ShaderRegister = i;
    }
    D3D12_ROOT_SIGNATURE_DESC rd = { 1, &p, 4, s };
    ComPtr<ID3DBlob> b, e;
    auto ser = (PFN_D3D12_SERIALIZE_ROOT_SIGNATURE)GetProcAddress(GetModuleHandleW(L"d3d12.dll"), "D3D12SerializeRootSignature");
    if (!ser || !works("start: writing a root signature", ser(&rd, D3D_ROOT_SIGNATURE_VERSION_1, &b, &e)) ||
        !works("start: a root signature", d->CreateRootSignature(0, b->GetBufferPointer(), b->GetBufferSize(), IID_PPV_ARGS(&g_shaderRoot))))
        return false;
    d->AddRef();
    g_dev = d;
    return true;
}

static ComPtr<ID3D12Resource> make(const D3D12_RESOURCE_DESC &d, D3D12_HEAP_TYPE t) {
    D3D12_HEAP_PROPERTIES h = { t };
    ComPtr<ID3D12Resource> r;
    HRESULT q = g_dev->CreateCommittedResource(
        &h, D3D12_HEAP_FLAG_NONE, &d, t == D3D12_HEAP_TYPE_UPLOAD ? D3D12_RESOURCE_STATE_GENERIC_READ : D3D12_RESOURCE_STATE_COMMON, 0, IID_PPV_ARGS(&r));
    if (FAILED(q))
        warn("no graphics memory for %llu x %u, format %d, %u levels, %u layers (%s)", d.Width, d.Height, d.Format, d.MipLevels, d.DepthOrArraySize,
             errorText(q).c_str());
    return r;
}

static D3D12_RESOURCE_DESC bufDesc(u64 n, bool uav = false) {
    return { D3D12_RESOURCE_DIMENSION_BUFFER,
             0,
             n,
             1,
             1,
             1,
             DXGI_FORMAT_UNKNOWN,
             { 1, 0 },
             D3D12_TEXTURE_LAYOUT_ROW_MAJOR,
             uav ? D3D12_RESOURCE_FLAG_ALLOW_UNORDERED_ACCESS : D3D12_RESOURCE_FLAG_NONE };
}

bool reached(ID3D12Fence *f, u64 v) {
    const u64 at = f->GetCompletedValue();
    return at >= v && at != ~0ull;   // that's what DirectX says once the graphics card is lost
}

static std::vector<ComPtr<ID3D12Resource>> s_late;   // what the graphics card may still be using, after it took too long

static bool submit(std::initializer_list<ID3D12Resource *> used) {
    if (!works("closing an upload", s_list->Close()))
        return false;
    ID3D12CommandList *l = s_list.Get();
    s_q->ExecuteCommandLists(1, &l);
    s_q->Signal(s_f.Get(), ++s_fv);
    s_f->SetEventOnCompletion(s_fv, s_ev);
    // looked at again after every wait: the event may still be from an upload that came too late
    for (u64 t = GetTickCount64(), gone = 0; gone < 20000 && s_f->GetCompletedValue() < s_fv; gone = GetTickCount64() - t)
        WaitForSingleObject(s_ev, (DWORD)(20000 - gone));
    if (reached(s_f.Get(), s_fv))
        return true;
    s_late.assign(used.begin(), used.end());
    warn("the graphics card didn't finish an upload (%llu of %llu, device %s)", s_f->GetCompletedValue(), s_fv,
         errorText(g_dev->GetDeviceRemovedReason()).c_str());
    return false;
}

static bool begin() {
    if (!s_late.empty()) {
        if (s_f->GetCompletedValue() < s_fv)
            return false;
        s_late.clear();
    }
    if (SUCCEEDED(s_al->Reset()) && SUCCEEDED(s_list->Reset(s_al.Get(), 0)))
        return true;
    s_list->Close();   // still open after something that was broken off
    return SUCCEEDED(s_al->Reset()) && SUCCEEDED(s_list->Reset(s_al.Get(), 0));
}

// ---- pictures (.dds) ----
struct Dds {
    DXGI_FORMAT fmt;
    UINT w, h, d, mips, layers;
    bool cube, volume;
    size_t data;
};

static UINT bits(DXGI_FORMAT f, bool *block) {
    *block = (f >= 70 && f <= 84) || (f >= 94 && f <= 99);
    if (*block)
        return (f >= 70 && f <= 72) || (f >= 79 && f <= 81) ? 64 : 128;
    if (f >= 1 && f <= 4)
        return 128;
    if (f >= 5 && f <= 8)
        return 96;
    if (f >= 9 && f <= 22)
        return 64;
    if ((f >= 23 && f <= 47) || (f >= 67 && f <= 69) || (f >= 87 && f <= 93))
        return 32;
    if ((f >= 48 && f <= 59) || f == 85 || f == 86)
        return 16;
    if (f >= 60 && f <= 65)
        return 8;
    return 0;
}

static bool readDds(const std::vector<BYTE> &b, Dds &o) {
    if (b.size() < 128 || memcmp(b.data(), "DDS ", 4))
        return false;
    auto u = [&](size_t i) {
        return *(const UINT *)(b.data() + i);
    };
    o = {};
    o.h = u(12);
    o.w = u(16);
    o.d = 1;
    o.mips = std::max(1u, u(28));
    o.layers = 1;
    o.data = 128;
    UINT pf = u(80), cc = u(84), bc = u(88), rm = u(92), am = u(104), caps2 = u(112);
    if ((pf & 4) && cc == '01XD') {
        if (b.size() < 148)
            return false;
        o.fmt = (DXGI_FORMAT)u(128);
        o.volume = u(132) == 4;
        o.cube = (u(136) & 4) != 0;
        if (u(140) > 2048)   // before it's multiplied: a huge one times 6 can come out small
            return false;
        o.layers = std::max(1u, u(140)) * (o.cube ? 6 : 1);
        o.data = 148;
        if (o.volume)
            o.d = std::max(1u, u(24));
    } else {
        if (caps2 & 0x200) {
            o.cube = true;
            o.layers = 6;
        }
        if (caps2 & 0x200000) {
            o.volume = true;
            o.d = std::max(1u, u(24));
        }
        if (pf & 4)
            switch (cc) {
            case '1TXD': o.fmt = DXGI_FORMAT_BC1_UNORM; break;
            case '2TXD':
            case '3TXD': o.fmt = DXGI_FORMAT_BC2_UNORM; break;
            case '4TXD':
            case '5TXD': o.fmt = DXGI_FORMAT_BC3_UNORM; break;
            case '1ITA':
            case 'U4CB': o.fmt = DXGI_FORMAT_BC4_UNORM; break;
            case '2ITA':
            case 'U5CB': o.fmt = DXGI_FORMAT_BC5_UNORM; break;
            case 111: o.fmt = DXGI_FORMAT_R16_FLOAT; break;
            case 113: o.fmt = DXGI_FORMAT_R16G16B16A16_FLOAT; break;
            case 116: o.fmt = DXGI_FORMAT_R32G32B32A32_FLOAT; break;
            default: return false;
            }
        else if (bc == 32)
            o.fmt = rm == 0xff ? DXGI_FORMAT_R8G8B8A8_UNORM : am ? DXGI_FORMAT_B8G8R8A8_UNORM : DXGI_FORMAT_B8G8R8X8_UNORM;
        else if (bc == 8)
            o.fmt = DXGI_FORMAT_R8_UNORM;
        else
            return false;
    }
    if (o.volume && (o.layers > 1 || o.d > 2048))   // there's no such thing, and what DirectX says about its size can't be used
        return false;
    bool bl;
    return o.w && o.h && o.w <= 16384 && o.h <= 16384 && o.mips <= 15 && o.layers <= 2048 && bits(o.fmt, &bl);
}

static std::shared_ptr<GpuRes> picture(const std::vector<BYTE> &b, std::string &why) {
    Dds d;
    if (!readDds(b, d)) {
        why = "it isn't a .dds picture this loader can read";
        return nullptr;
    }
    bool bl;
    bits(d.fmt, &bl);
    if (bl && (d.w % 4 || d.h % 4)) {
        why = "its width and height have to be multiples of 4";
        return nullptr;
    }
    D3D12_RESOURCE_DESC rd = { d.volume ? D3D12_RESOURCE_DIMENSION_TEXTURE3D : D3D12_RESOURCE_DIMENSION_TEXTURE2D,
                               0,
                               d.w,
                               d.h,
                               (UINT16)(d.volume ? d.d : d.layers),
                               (UINT16)d.mips,
                               d.fmt,
                               { 1, 0 } };
    auto g = std::make_shared<GpuRes>();
    g->res = make(rd, D3D12_HEAP_TYPE_DEFAULT);
    if (!g->res) {
        why = "the graphics card didn't accept it";
        return nullptr;
    }
    UINT n = d.mips * d.layers;
    std::vector<D3D12_PLACED_SUBRESOURCE_FOOTPRINT> fp(n);
    std::vector<UINT> rows(n);
    std::vector<UINT64> rb(n);
    UINT64 total = 0;
    g_dev->GetCopyableFootprints(&rd, 0, n, 0, fp.data(), rows.data(), rb.data(), &total);
    if (!total || total > 4ull << 30) {   // all ones when DirectX can't say
        why = "its size makes no sense";
        return nullptr;
    }
    auto up = make(bufDesc(total), D3D12_HEAP_TYPE_UPLOAD);
    BYTE *z = 0;
    if (!up || FAILED(up->Map(0, 0, (void **)&z)) || !begin()) {
        why = "no memory";
        return nullptr;
    }
    size_t at = d.data;
    bool ok = true;
    for (UINT i = 0; i < n && ok; i++) {
        size_t row = (size_t)rb[i];
        for (UINT k = 0; k < fp[i].Footprint.Depth && ok; k++)
            for (UINT y = 0; y < rows[i]; y++) {
                if (at > b.size() || row > b.size() - at) {
                    ok = false;
                    break;
                }
                memcpy(z + fp[i].Offset + (size_t)fp[i].Footprint.RowPitch * ((size_t)k * rows[i] + y), b.data() + at, row);
                at += row;
            }
        D3D12_TEXTURE_COPY_LOCATION to = { g->res.Get(), D3D12_TEXTURE_COPY_TYPE_SUBRESOURCE_INDEX },
                                    from = { up.Get(), D3D12_TEXTURE_COPY_TYPE_PLACED_FOOTPRINT };
        to.SubresourceIndex = i;
        from.PlacedFootprint = fp[i];
        if (ok)
            s_list->CopyTextureRegion(&to, 0, 0, 0, &from, 0);
    }
    if (!ok) {
        s_list->Close();
        why = "the file is cut short";
        return nullptr;
    }
    D3D12_RESOURCE_BARRIER ba = {};
    ba.Transition = { g->res.Get(), D3D12_RESOURCE_BARRIER_ALL_SUBRESOURCES, D3D12_RESOURCE_STATE_COPY_DEST, D3D12_RESOURCE_STATE_COMMON };
    s_list->ResourceBarrier(1, &ba);
    if (!submit({ g->res.Get(), up.Get() })) {
        why = "the upload failed";
        return nullptr;
    }
    D3D12_SHADER_RESOURCE_VIEW_DESC v = { d.fmt };
    v.Shader4ComponentMapping = D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
    if (d.volume) {
        v.ViewDimension = D3D12_SRV_DIMENSION_TEXTURE3D;
        v.Texture3D.MipLevels = d.mips;
    } else if (d.cube && d.layers == 6) {
        v.ViewDimension = D3D12_SRV_DIMENSION_TEXTURECUBE;
        v.TextureCube.MipLevels = d.mips;
    } else if (d.layers > 1) {
        v.ViewDimension = D3D12_SRV_DIMENSION_TEXTURE2DARRAY;
        v.Texture2DArray.MipLevels = d.mips;
        v.Texture2DArray.ArraySize = d.layers;
    } else {
        v.ViewDimension = D3D12_SRV_DIMENSION_TEXTURE2D;
        v.Texture2D.MipLevels = d.mips;
    }
    g->srv = cpuSlot();
    g->fmt = d.fmt;
    if (!g->srv.ptr) {
        why = "too many pictures";
        return nullptr;
    }
    g_dev->CreateShaderResourceView(g->res.Get(), &v, g->srv);
    return g;
}

// ---- buffers: meshes, bones and the like ----
static DXGI_FORMAT formatOf(std::string f) {
    if (f.compare(0, 12, "dxgi_format_") == 0)
        f = f.substr(12);
    static const std::map<std::string, DXGI_FORMAT> M = { { "r32_uint", DXGI_FORMAT_R32_UINT },
                                                          { "r16_uint", DXGI_FORMAT_R16_UINT },
                                                          { "r32g32b32a32_float", DXGI_FORMAT_R32G32B32A32_FLOAT },
                                                          { "r32g32b32a32_uint", DXGI_FORMAT_R32G32B32A32_UINT },
                                                          { "r32g32b32a32_sint", DXGI_FORMAT_R32G32B32A32_SINT },
                                                          { "r32g32b32_float", DXGI_FORMAT_R32G32B32_FLOAT },
                                                          { "r32g32b32_uint", DXGI_FORMAT_R32G32B32_UINT },
                                                          { "r32g32_float", DXGI_FORMAT_R32G32_FLOAT },
                                                          { "r32g32_uint", DXGI_FORMAT_R32G32_UINT },
                                                          { "r32_float", DXGI_FORMAT_R32_FLOAT },
                                                          { "r32_sint", DXGI_FORMAT_R32_SINT },
                                                          { "r16g16b16a16_float", DXGI_FORMAT_R16G16B16A16_FLOAT },
                                                          { "r16g16b16a16_unorm", DXGI_FORMAT_R16G16B16A16_UNORM },
                                                          { "r16g16b16a16_snorm", DXGI_FORMAT_R16G16B16A16_SNORM },
                                                          { "r16g16b16a16_uint", DXGI_FORMAT_R16G16B16A16_UINT },
                                                          { "r16g16_float", DXGI_FORMAT_R16G16_FLOAT },
                                                          { "r16g16_unorm", DXGI_FORMAT_R16G16_UNORM },
                                                          { "r16g16_uint", DXGI_FORMAT_R16G16_UINT },
                                                          { "r16_float", DXGI_FORMAT_R16_FLOAT },
                                                          { "r16_unorm", DXGI_FORMAT_R16_UNORM },
                                                          { "r8g8b8a8_unorm", DXGI_FORMAT_R8G8B8A8_UNORM },
                                                          { "r8g8b8a8_uint", DXGI_FORMAT_R8G8B8A8_UINT },
                                                          { "r8g8b8a8_snorm", DXGI_FORMAT_R8G8B8A8_SNORM },
                                                          { "r8_unorm", DXGI_FORMAT_R8_UNORM },
                                                          { "r8_uint", DXGI_FORMAT_R8_UINT } };
    auto i = M.find(f);
    return i == M.end() ? DXGI_FORMAT_UNKNOWN : i->second;
}

// "data = 1.0 2.0 3.0": numbers written in the .ini itself, or "letters", as the format says. false: they can't be read, and why
bool dataOf(const Resource &r, std::vector<BYTE> &b, std::string &why) {
    DXGI_FORMAT f = formatOf(r.format);
    bool bl;
    const UINT el = f ? bits(f, &bl) / 8 : 0;
    if (!el) {
        why = r.format.empty() ? "its data needs a format" : "its format isn't known here: " + r.format;
        return false;
    }
    const std::string n = lower(r.format);
    const char kind = n.find("float") != n.npos ? 'f' : n.find("unorm") != n.npos ? 'u' : n.find("snorm") != n.npos ? 's' : 'i';   // i: whole numbers
    const UINT one = n.find("32") != n.npos ? 4 : n.find("16") != n.npos ? 2 : 1;
    const std::string &t = r.data;
    if (t[0] == '"') {
        size_t e = t.rfind('"');
        if (!e || el != 1) {
            why = !e ? "its data has no closing \"" : "letters as data need a format of one byte, such as R8_UINT";
            return false;
        }
        b.assign(t.begin() + 1, t.begin() + e);
    } else
        for (const char *p = t.c_str(); *p;) {
            if (isspace((unsigned char)*p) || *p == ',') {
                p++;
                continue;
            }
            char *e, *e2;
            const double x = strtod(p, &e);
            const long long w = strtoll(p, &e2, p[0] == '0' && (p[1] | 32) == 'x' ? 16 : 10);
            if (e == p || (*e && !isspace((unsigned char)*e) && *e != ',')) {
                why = "its data isn't all numbers: " + std::string(p).substr(0, 40);
                return false;
            }
            const double most = one == 4 ? 4294967295. : one == 2 ? 65535 : 255, half = one == 2 ? 32767 : 127;
            UINT v = 0;
            if (kind == 'f' && one == 4) {
                float y = (float)x;
                memcpy(&v, &y, 4);
            } else if (kind == 'f')
                v = DirectX::PackedVector::XMConvertFloatToHalf((float)x);
            else if (kind == 'u')
                v = (UINT)(std::min(1., std::max(0., x)) * most + .5);
            else if (kind == 's')
                v = (UINT)(int)floor(std::min(1., std::max(-1., x)) * half + .5);
            else if (e2 == e)
                v = (UINT)w;
            else {
                why = "its format takes whole numbers: " + std::string(p, (const char *)e);
                return false;
            }
            b.insert(b.end(), (BYTE *)&v, (BYTE *)&v + one);
            p = e;
        }
    // what's not given is 0, as many as the array has
    const u64 all = (u64)r.arraySize * (r.stride ? r.stride : el), step = r.stride ? r.stride : el;
    if (all > 1ull << 30) {
        why = "it's bigger than 1 GB";
        return false;
    }
    if (b.empty()) {
        why = "its data is empty";
        return false;
    }
    b.resize((size_t)std::max<u64>(all, (b.size() + step - 1) / step * step));
    return true;
}

static std::shared_ptr<GpuRes> buffer(const Resource &r, const std::vector<BYTE> &b, std::string &why) {
    auto g = std::make_shared<GpuRes>();
    g->buffer = true;
    g->fmt = formatOf(r.format);
    g->stride = r.stride;
    bool bl;
    UINT el = g->fmt ? bits(g->fmt, &bl) / 8 : 0;
    if (!r.format.empty() && !g->fmt) {
        why = "its format isn't known here: " + r.format;
        return nullptr;
    }
    if (r.stride > MOSTSTRIDE) {
        why = "its stride is " + std::to_string(r.stride) + ", and DirectX takes 2048 at most";
        return nullptr;
    }
    u64 n = b.size();
    if (!n)
        n = (u64)r.arraySize * (r.stride ? r.stride : el);
    if (n > 1ull << 30) {
        why = "it's bigger than 1 GB";
        return nullptr;
    }
    if (!n) {
        why = "it's empty";
        return nullptr;
    }
    g->size = n;
    g->res = make(bufDesc((n + 255) & ~255ull, r.rw), D3D12_HEAP_TYPE_DEFAULT);
    auto up = make(bufDesc(n), D3D12_HEAP_TYPE_UPLOAD);
    BYTE *z = 0;
    if (!g->res || !up || FAILED(up->Map(0, 0, (void **)&z)) || !begin()) {
        why = "no memory";
        return nullptr;
    }
    if (b.empty())
        memset(z, 0, (size_t)n);
    else
        memcpy(z, b.data(), (size_t)n);
    s_list->CopyBufferRegion(g->res.Get(), 0, up.Get(), 0, n);
    if (!submit({ g->res.Get(), up.Get() })) {
        why = "the upload failed";
        return nullptr;
    }
    g->va = g->res->GetGPUVirtualAddress();
    bool st = r.type.find("structured") != std::string::npos, raw = r.type.find("byteaddress") != std::string::npos;
    UINT step = raw ? 4 : st || !el ? (r.stride ? r.stride : 4) : el;
    if (step % 4 && (st || !el))
        return g;   // a vertex buffer no shader reads directly
    D3D12_SHADER_RESOURCE_VIEW_DESC v = {};
    v.ViewDimension = D3D12_SRV_DIMENSION_BUFFER;
    v.Shader4ComponentMapping = D3D12_DEFAULT_SHADER_4_COMPONENT_MAPPING;
    v.Buffer.NumElements = (UINT)(n / step);
    if (raw) {
        v.Format = DXGI_FORMAT_R32_TYPELESS;
        v.Buffer.Flags = D3D12_BUFFER_SRV_FLAG_RAW;
    } else if (st || !el)
        v.Buffer.StructureByteStride = step;
    else
        v.Format = g->fmt;
    if (v.Buffer.NumElements && step <= 2048) {
        g->srv = cpuSlot();
        if (!g->srv.ptr) {
            why = "too many files at once";
            return nullptr;
        }
        g_dev->CreateShaderResourceView(g->res.Get(), &v, g->srv);
    }
    if (r.rw) {
        D3D12_UNORDERED_ACCESS_VIEW_DESC u = {};
        u.ViewDimension = D3D12_UAV_DIMENSION_BUFFER;
        u.Buffer.NumElements = (UINT)(n / step);
        u.Format = v.Format;
        u.Buffer.StructureByteStride = v.Buffer.StructureByteStride;
        if (raw)
            u.Buffer.Flags = D3D12_BUFFER_UAV_FLAG_RAW;
        g->uav = cpuSlot();
        if (!g->uav.ptr) {
            why = "too many files at once";
            return nullptr;
        }
        g_dev->CreateUnorderedAccessView(g->res.Get(), 0, &u, g->uav);
    }
    return g;
}

static std::map<std::string, std::weak_ptr<GpuRes>> s_known;   // files that didn't change are kept over a reload (this thread only)

void wantResource(Resource *r, std::shared_ptr<Mods> keep) {
    int z = 0;
    if (!r->state.compare_exchange_strong(z, 1))
        return;
    inBackground([r, keep] {
        std::string why, id = narrow(r->file) + "|" + r->type + "|" + r->format + "|" + std::to_string(r->stride) + "|" + std::to_string(fileTime(r->file));
        if (!r->file.empty() && !r->rw) {
            auto i = s_known.find(id);
            if (i != s_known.end())
                if (auto g = i->second.lock()) {
                    r->gpu = g;
                    r->state = 2;
                    return;
                }
        }
        std::vector<BYTE> b;
        std::shared_ptr<GpuRes> g;
        bool pic = r->type.empty() || r->type.find("texture") != std::string::npos;
        if (r->file.empty() && pic)
            why = "it has no file";
        else if (!r->file.empty() && !readFile(r->file, b))
            why = "its file can't be read (Windows error " + std::to_string(GetLastError()) + "): " + narrow(r->file);
        else if (r->file.empty() && !r->data.empty() && !dataOf(*r, b, why))
            ;   // why says it
        else
            g = pic && r->format.empty() && !r->stride ? picture(b, why) : buffer(*r, b, why);
        if (!g) {
            warn("[%s] not loaded: %s", r->name.c_str(), why.c_str());
            r->state = 3;
            return;
        }
        if (!r->file.empty() && !r->rw)
            s_known[id] = g;
        r->gpu = g;
        r->state = 2;
        if (g_debug)
            say("[%s] loaded", r->name.c_str());
    }, [r] { r->state = 3; }, "[" + r->name + "]");
}

// ---- custom shaders (.hlsl) ----
// its own size is in it, so one that was cut off, such as on a full drive, shows
bool wholeShader(const std::vector<BYTE> &b) { return b.size() > 32 && !memcmp(b.data(), "DXBC", 4) && *(const UINT *)&b[24] == b.size(); }

// #include, only of files in the mods folder. DirectX's own way takes any path, also one on another computer, and asking there gives away who asks
struct Includes : ID3DInclude {
    const std::wstring home;
    std::map<const void *, std::pair<std::wstring, std::vector<BYTE>>> open;   // text -> the folder it's from
    int n = 0;

    Includes(const std::wstring &dir) : home(dir) {}

    HRESULT STDMETHODCALLTYPE Open(D3D_INCLUDE_TYPE, LPCSTR name, LPCVOID in, LPCVOID *text, UINT *size) override {
        try {
            auto from = open.find(in);
            std::vector<BYTE> b;
            if (++n > 1000)   // a file that includes itself
                return E_FAIL;
            for (auto &dir : { from == open.end() ? home : from->second.first, home }) {
                std::wstring f = modFile(dir, widen(name));
                if (f.empty()) {
                    warnOnce(std::string("include") + name, "#include \"%.200s\" was left out: a mod can only use files in the mods folder", name);
                    return E_ACCESSDENIED;
                }
                if (!readFile(f, b, TEXTMOST))
                    continue;
                *size = (UINT)b.size();
                b.push_back(0);
                *text = b.data();
                open[*text] = { f.substr(0, f.find_last_of(L'\\')), std::move(b) };
                return S_OK;
            }
        } catch (const std::exception &) {}   // no memory. It may not go through the compiler
        return E_FAIL;
    }

    HRESULT STDMETHODCALLTYPE Close(LPCVOID text) override {
        open.erase(text);
        return S_OK;
    }
};

static bool compile(const std::wstring &file, const char *model, const char *macro, std::vector<BYTE> &out) {
    if (!fileTime(file)) {
        warn("shader file missing: %s", narrow(file).c_str());
        return false;
    }
    static HMODULE dll = systemDll(L"d3dcompiler_47.dll");
    static auto fn = dll ? (pD3DCompile)GetProcAddress(dll, "D3DCompile") : nullptr;
    static auto flatten = dll ? (pD3DPreprocess)GetProcAddress(dll, "D3DPreprocess") : nullptr;
    std::vector<BYTE> src;
    if (!fn || !flatten || !readFile(file, src, TEXTMOST)) {
        warn(fn && flatten ? "%s can't be read (Windows error %lu)" : "%s can't be turned into a shader: d3dcompiler_47.dll is missing", narrow(file).c_str(), GetLastError());
        return false;
    }
    D3D_SHADER_MACRO m[2] = { { macro, "" }, {} };
    ComPtr<ID3DBlob> all, b, e;
    std::string name = narrow(file);
    Includes inc(file.substr(0, file.find_last_of(L'\\')));
    HRESULT hr = flatten(src.data(), src.size(), name.c_str(), m, &inc, &all, &e);
    std::wstring bin;
    if (SUCCEEDED(hr)) {
        // made once and kept under what's in it, all its #includes too. What a mod brings ready-made isn't used: nobody can see what that does
        char id[40];
        sprintf_s(id, "%016llx%08x.", shaderHash(all->GetBufferPointer(), all->GetBufferSize()), crc32c(0, all->GetBufferPointer(), all->GetBufferSize()));
        bin = L"wwm_dx12\\shaders\\" + widen(id) + widen(model);
        if (readFile(g_gameDir + L"\\" + bin, out, TEXTMOST) && wholeShader(out))
            return true;
        e.Reset();
        hr = fn(all->GetBufferPointer(), all->GetBufferSize(), name.c_str(), nullptr, nullptr, "main", model, D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &b, &e);
    }
    if (FAILED(hr)) {
        warn("shader error in %s: %.900s", name.c_str(), e ? (char *)e->GetBufferPointer() : "?");
        return false;
    }
    out.assign((BYTE *)b->GetBufferPointer(), (BYTE *)b->GetBufferPointer() + b->GetBufferSize());
    CreateDirectoryW((g_gameDir + L"\\wwm_dx12").c_str(), 0);
    CreateDirectoryW((g_gameDir + L"\\wwm_dx12\\shaders").c_str(), 0);
    HANDLE h = makeOwn(g_gameDir, bin);
    if (h != INVALID_HANDLE_VALUE) {   // cut off halfway it doesn't count, see wholeShader: then it's made again
        DWORD w = 0;
        WriteFile(h, out.data(), (DWORD)out.size(), &w, 0);
        CloseHandle(h);
    }
    return true;
}

void wantShader(Shader *s, std::shared_ptr<Mods> keep) {
    int z = 0;
    if (!s->state.compare_exchange_strong(z, 1))
        return;
    inBackground([s, keep] {
        auto g = std::make_shared<GpuShader>();
        bool ok = true;
        std::vector<BYTE> cs;
        if (!s->cs.empty()) {
            ok = compile(s->cs, "cs_5_0", "COMPUTE_SHADER", cs);
            if (ok) {
                D3D12_COMPUTE_PIPELINE_STATE_DESC d = {};
                d.pRootSignature = g_shaderRoot.Get();
                d.CS = { cs.data(), cs.size() };
                ok = works("a custom compute shader", g_dev->CreateComputePipelineState(&d, IID_PPV_ARGS(&g->compute)));
            }
        }
        if (ok && !s->vs.empty())
            ok = compile(s->vs, "vs_5_0", "VERTEX_SHADER", g->vs);
        if (ok && !s->ps.empty())
            ok = compile(s->ps, "ps_5_0", "PIXEL_SHADER", g->ps);
        if (!ok) {
            warn("[%s] can't be used", s->name.c_str());
            s->state = 3;
            return;
        }
        s->gpu = g;
        s->state = 2;
    }, [s] { s->state = 3; }, "[" + s->name + "]");
}

static D3D12_BLEND_OP blendOpOf(const std::string &w, bool *known) {
    static const std::map<std::string, D3D12_BLEND_OP> M = { { "add", D3D12_BLEND_OP_ADD },
                                                             { "subtract", D3D12_BLEND_OP_SUBTRACT },
                                                             { "rev_subtract", D3D12_BLEND_OP_REV_SUBTRACT },
                                                             { "min", D3D12_BLEND_OP_MIN },
                                                             { "max", D3D12_BLEND_OP_MAX } };
    auto i = M.find(w);
    *known &= i != M.end();
    return i == M.end() ? D3D12_BLEND_OP_ADD : i->second;
}

D3D_PRIMITIVE_TOPOLOGY topologyOf(const Shader &s) {
    static const std::map<std::string, D3D_PRIMITIVE_TOPOLOGY> M = { { "", D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST },
                                                                     { "triangle_list", D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST },
                                                                     { "triangle_strip", D3D_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP },
                                                                     { "line_list", D3D_PRIMITIVE_TOPOLOGY_LINELIST },
                                                                     { "line_strip", D3D_PRIMITIVE_TOPOLOGY_LINESTRIP },
                                                                     { "point_list", D3D_PRIMITIVE_TOPOLOGY_POINTLIST } };
    auto i = M.find(s.topology);
    if (i != M.end())
        return i->second;
    warnOnce("topology" + s.name, "[%s] topology = %s isn't known here, so it draws triangles", s.name.c_str(), s.topology.c_str());
    return D3D_PRIMITIVE_TOPOLOGY_TRIANGLELIST;
}

static D3D12_BLEND blendOf(const std::string &w, bool *known) {
    static const std::map<std::string, D3D12_BLEND> M = { { "zero", D3D12_BLEND_ZERO },
                                                          { "one", D3D12_BLEND_ONE },
                                                          { "src_color", D3D12_BLEND_SRC_COLOR },
                                                          { "inv_src_color", D3D12_BLEND_INV_SRC_COLOR },
                                                          { "src_alpha", D3D12_BLEND_SRC_ALPHA },
                                                          { "inv_src_alpha", D3D12_BLEND_INV_SRC_ALPHA },
                                                          { "dest_alpha", D3D12_BLEND_DEST_ALPHA },
                                                          { "inv_dest_alpha", D3D12_BLEND_INV_DEST_ALPHA },
                                                          { "dest_color", D3D12_BLEND_DEST_COLOR },
                                                          { "inv_dest_color", D3D12_BLEND_INV_DEST_COLOR } };
    auto i = M.find(w);
    *known &= i != M.end();
    return i == M.end() ? D3D12_BLEND_ONE : i->second;
}

ID3D12PipelineState *drawPipeline(Shader *s, GpuShader *g, DXGI_FORMAT target) {
    std::lock_guard<std::mutex> l(g->m);
    auto &p = g->draw[target];
    if (p || g->vs.empty() || g->ps.empty())
        return p.Get();
    D3D12_GRAPHICS_PIPELINE_STATE_DESC d = {};
    d.pRootSignature = g_shaderRoot.Get();
    d.VS = { g->vs.data(), g->vs.size() };
    d.PS = { g->ps.data(), g->ps.size() };
    d.SampleMask = ~0u;
    d.RasterizerState.FillMode = D3D12_FILL_MODE_SOLID;
    d.RasterizerState.CullMode = s->cull == "back" ? D3D12_CULL_MODE_BACK : s->cull == "front" ? D3D12_CULL_MODE_FRONT : D3D12_CULL_MODE_NONE;
    auto &b = d.BlendState.RenderTarget[0];
    b.RenderTargetWriteMask = 15;
    char o[32] = {}, x[32] = {}, y[32] = {};
    bool known = true;
    if (sscanf_s(s->blend.c_str(), "%31s %31s %31s", o, 32, x, 32, y, 32) == 3) {
        b.BlendEnable = TRUE;
        b.SrcBlend = blendOf(x, &known);
        b.DestBlend = blendOf(y, &known);
        b.BlendOp = blendOpOf(o, &known);
        b.BlendOpAlpha = D3D12_BLEND_OP_ADD;
        b.SrcBlendAlpha = D3D12_BLEND_ONE;
        b.DestBlendAlpha = D3D12_BLEND_INV_SRC_ALPHA;
    }
    else
        known = s->blend.empty() || s->blend == "disable";
    if (!known)
        warnOnce("blend" + s->name, "[%s] blend = %s isn't known here, so it may look different", s->name.c_str(), s->blend.c_str());
    const auto t = topologyOf(*s);
    d.PrimitiveTopologyType = t == D3D_PRIMITIVE_TOPOLOGY_LINELIST || t == D3D_PRIMITIVE_TOPOLOGY_LINESTRIP ? D3D12_PRIMITIVE_TOPOLOGY_TYPE_LINE
                              : t == D3D_PRIMITIVE_TOPOLOGY_POINTLIST                                         ? D3D12_PRIMITIVE_TOPOLOGY_TYPE_POINT
                                                                                                             : D3D12_PRIMITIVE_TOPOLOGY_TYPE_TRIANGLE;
    d.NumRenderTargets = 1;
    d.RTVFormats[0] = target;
    d.SampleDesc.Count = 1;
    if (HRESULT h = g_dev->CreateGraphicsPipelineState(&d, IID_PPV_ARGS(&p)); FAILED(h))   // asked again for every picture
        warnOnce("shaders" + s->name, "[%s] the graphics card didn't accept its shaders (%s)", s->name.c_str(), errorText(h).c_str());
    return p.Get();
}
