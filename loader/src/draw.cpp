// Drawing a mod, see draw.h. GPL-3.0-or-later.
#include "draw.h"
#include "hunt.h"

void reloadMods() { g_reload = true; }

static bool ready(Section *s) {   // the game's own mesh is drawn until every file of the mod is there
    int r = s->ready;
    if (r == 2)
        return true;
    if (r == 3)
        return false;
    if (!r) {
        for (auto *x : s->uses)
            wantResource(x, g_mods);
        for (auto *x : s->shaders)
            wantShader(x, g_mods);
        s->ready = 1;
    }
    for (auto *x : s->uses)
        if (x->state < 2)
            return false;
    for (auto *x : s->shaders)
        if (x->state < 2)
            return false;
    bool bad = false;
    std::vector<Section *> lists{ s };
    for (size_t i = 0; i < lists.size(); i++)
        for (auto &c : lists[i]->cmds) {
            if ((c.k == Cmd::BindIb || c.k == Cmd::BindVb) && c.res && c.res->state != 2)
                bad = true;
            if (c.k == Cmd::RunList && lists.size() < 4096 && std::find(lists.begin(), lists.end(), c.list) == lists.end())
                lists.push_back(c.list);
        }
    if (bad)
        warn("%s stays off: part of its mesh didn't load", s->name.c_str());
    else
        say("%s is ready", s->name.c_str());
    s->ready = bad ? 3 : 2;
    return !bad;
}

bool Run::table(const ShaderBinds &b, Gpu *g) {
    Cpu c0;
    if (!g_mine.take(T_ALL, &c0, g)) {
        warnOnce("mine", "too many custom shaders in flight");
        return false;
    }
    auto at = [&](UINT i) {
        return Cpu{ c0.ptr + (SIZE_T)i * g_inc };
    };
    const auto T = D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV;
    g_dev->CopyDescriptorsSimple(T_ALL, c0, g_nullBlock, T);
    for (auto &x : b.d)
        g_dev->CopyDescriptorsSimple(1, at(x.first), x.second, T);
    for (auto &x : b.cb) {
        if (!s || !s->root)
            return false;
        Place p = s->root->cbv[x.stage][x.from];
        if (p.kind == 2) {
            u64 va = s->arg[p.param];
            Rd r(g_bl);
            Buf *f = bufAt(va);
            if (!f) {
                warnOnce("cbv", "a shader's constants are in a buffer that wasn't seen being made");
                return false;
            }
            D3D12_CONSTANT_BUFFER_VIEW_DESC d = { va, (UINT)(std::min<u64>(65536, f->va + f->width - va) & ~255ull) };
            if (!d.SizeInBytes)
                return false;
            g_dev->CreateConstantBufferView(&d, at(T_CBV + x.to));
        } else if (p.kind == 1 && s->big) {
            u64 h = s->arg[p.param];
            if (h < s->big->gpu || h >= s->big->gend)
                return false;
            g_dev->CopyDescriptorsSimple(1, at(T_CBV + x.to), { s->big->tw.ptr + (SIZE_T)(h - s->big->gpu) + (SIZE_T)p.off * g_inc }, T);
        } else {
            sayOnce("cbv0", "a mod wants constants (b%d) the game's shader doesn't have", x.from);
            return false;
        }
    }
    return true;
}

void Run::shader(Shader *sh, int depth) {
    auto g = sh->gpu;
    if (!g || sh->state != 2)
        return;
    ShaderBinds b;
    ShaderBinds *was = cur;
    cur = &b;
    Shader *ws = curShader;
    curShader = sh;
    exec(sh->list->cmds, depth + 1);
    exec(sh->list->post, depth + 1);
    cur = was;
    curShader = ws;
}

void Run::bindShader(const Cmd &c) {
    UINT slot = c.k == Cmd::BindSrv ? T_SRV + c.idx : T_UAV + c.idx;
    cur->d.erase(std::remove_if(cur->d.begin(), cur->d.end(), [&](auto &x) { return x.first == slot; }), cur->d.end());
    if (c.iniparams) {
        cur->d.push_back({ slot, g_iniSrv });
        return;
    }
    if (!c.res || c.res->state != 2)
        return;
    auto g = c.res->gpu;
    Cpu h = c.k == Cmd::BindSrv ? g->srv : g->uav;
    if (!h.ptr)
        return;
    cur->d.push_back({ slot, h });
    if (c.k == Cmd::BindUav)
        cur->uav.push_back(g);
}

// A mod works these out itself, so they can be anything: below 0, endless, or no number at all. Numbers the graphics card would choke on stop the whole game
static UINT whole(float f) { return f > 0 ? f < 4e9f ? (UINT)f : 4000000000u : 0; }
static INT place(float f) { return f > -2e9f ? f < 2e9f ? (INT)f : 2000000000 : f <= -2e9f ? -2000000000 : 0; }

// how many points a mod may draw in place of one mesh, all copies together. The biggest meshes have a million; with 268 million the card was busy for minutes
static const UINT MOSTPOINTS = 1u << 24;

void Run::sane(UINT &count, UINT &inst) {
    UINT left = MOSTPOINTS - points, c0 = count, i0 = inst;
    count = std::min(count, left);
    inst = count ? std::min(inst, left / count) : 0;
    points += count * inst;
    if ((u64)c0 * i0 > (u64)count * inst)
        warnOnce("points" + (curShader ? curShader->name : std::to_string(s ? s->id : 0)), "a mod wants to draw %u points %u times in place of mesh %08x: only a part of that is drawn", c0, i0, s ? s->id : 0);
}

// The game's own draw, once more. The first time is what the game asked for anyway, however big it is. After that there's an end to it, but a far one:
// body mods draw a mesh in dozens of small pieces this way, each with an index buffer of its own
static const u64 MOSTAGAIN = 1u << 26;

bool Run::again() {
    if (!callers++)
        return true;
    // no more than the index buffer in use has. For an indirect one that's all that's known: the rest only the card knows
    u64 n = (c->k == Caller::Plain ? c->count : c->k == Caller::Indexed ? std::min(c->count, indices()) : indices()) * (u64)insts();
    if (repeated + n <= MOSTAGAIN) {
        repeated += n;
        return true;
    }
    warnOnce("again" + std::to_string(s ? s->id : 0), "a mod wants to draw mesh %08x too many times: the rest is left out", s ? s->id : 0);
    return false;
}

void Run::exec(std::vector<Cmd> &v, int depth) {
    if (depth > 16)
        return;
    for (size_t i = 0; i < v.size();) {
        if (++steps > MOSTSTEPS)
            return;
        Cmd &c = v[i++];
        auto num = [&](int k) {
            return c.e[k] ? c.e[k]->eval() : 0.f;
        };
        switch (c.k) {
        case Cmd::If:
        case Cmd::ElseIf:
            if (!num(0))
                i = c.jump;
            break;
        case Cmd::EndIf: i = c.jump; break;
        case Cmd::SetVar: c.var->v = num(0); break;
        case Cmd::SetIni: g_ini[c.idx][c.comp] = num(0); break;
        case Cmd::Skip: skip = true; break;
        case Cmd::RunList:
            if (c.half != 2)
                exec(c.list->cmds, depth + 1);
            if (c.half != 1)
                exec(c.list->post, depth + 1);
            break;
        case Cmd::RunShader: shader(c.shader, depth); break;
        case Cmd::BindSrv:
            if (cur) {
                bindShader(c);
                break;
            }
            {
                BYTE st = c.stage == 'v' ? 0 : c.stage == 'p' ? 1 : 2;
                if (st == 2)
                    break;
                binds.erase(std::remove_if(binds.begin(), binds.end(), [&](Bind &b) { return b.stage == st && b.reg == c.idx; }), binds.end());
                if (c.iniparams)
                    binds.push_back({ st, (BYTE)c.idx, nullptr, g_iniSrv });
                else if (c.res && c.res->state == 2)
                    binds.push_back({ st, (BYTE)c.idx, c.res->gpu, c.res->gpu->srv });
                bindsChanged = true;
            }
            break;
        case Cmd::BindUav:
            if (cur)
                bindShader(c);
            break;
        case Cmd::BindCb:
            if (cur) {
                if (c.comp == 'v' || c.comp == 'p')
                    cur->cb.push_back({ c.idx, c.jump, c.comp == 'v' ? 0 : 1 });
            }
            break;
        case Cmd::BindVb:
            if (c.idx < 8) {
                vb[c.idx] = c.res && c.res->state == 2 ? c.res->gpu : nullptr;
                vbSet |= 1u << c.idx;
                iaChanged = true;
            }
            break;
        case Cmd::BindIb:
            ib = c.res && c.res->state == 2 ? c.res->gpu : nullptr;
            ibSet = iaChanged = true;
            break;
        case Cmd::Dispatch:
            if (cur && jobs && curShader->gpu->compute) {
                Job j;
                j.g = curShader->gpu;
                j.x = whole(num(0));
                j.y = whole(num(1));
                j.z = whole(num(2));
                if (std::max({ j.x, j.y, j.z }) > D3D12_CS_DISPATCH_MAX_THREAD_GROUPS_PER_DIMENSION) {
                    warnOnce("groups" + curShader->name, "[%s] wants %u x %u x %u groups, and DirectX takes 65535 at most each way, so it's left out", curShader->name.c_str(), j.x,
                             j.y, j.z);
                    break;
                }
                j.uav = cur->uav;
                if (table(*cur, &j.table))
                    jobs->push_back(std::move(j));
            }
            break;
        case Cmd::DrawCaller:
            if (c_ok() && again())
                go(*this->c);
            break;
        case Cmd::Draw:
            if (cur) {
                if (over) {
                    Overlay o = { curShader, curShader->gpu, {}, whole(num(0)), whole(num(2)) };
                    UINT one = 1;
                    sane(o.count, one);
                    if (table(*cur, &o.table))
                        over->push_back(o);
                } else
                    sayOnce("ovl" + curShader->name, "[%s] draws inside a game draw, which isn't supported yet", curShader->name.c_str());
            } else if (c_ok()) {
                Caller k = {};
                k.k = Caller::Plain;
                k.count = whole(num(0));
                k.first = whole(num(2));
                k.inst = c.e[3] ? whole(num(1)) : insts();
                k.inst0 = c.e[3] ? whole(num(3)) : this->c->inst0;
                sane(k.count, k.inst);
                go(k);
            }
            break;
        case Cmd::DrawIndexed:
            if (c_ok()) {
                Caller k = {};
                k.k = Caller::Indexed;
                k.count = whole(num(0));
                k.first = whole(num(2));
                k.base = place(num(3));
                k.inst = c.e[1] ? whole(num(1)) : insts();
                k.inst0 = c.e[4] ? whole(num(4)) : this->c->inst0;
                // no further than the index buffer goes: past its end there are only zeros, which draw nothing
                UINT has = indices();
                k.count = k.first < has ? std::min(k.count, has - k.first) : 0;
                sane(k.count, k.inst);
                go(k);
            }
            break;
        case Cmd::DrawAuto:
            if (c_ok()) {
                Caller k = {};
                k.k = Caller::Indexed;
                k.inst = insts();
                k.inst0 = this->c->inst0;
                k.count = indices();
                sane(k.count, k.inst);
                go(k);
            }
            break;
        }
    }
}

UINT Run::indices() const {   // how many the index buffer has that is in use now
    return ib ? (UINT)(ib->size / (ib->fmt == DXGI_FORMAT_R16_UINT ? 2 : 4)) : s->ib.SizeInBytes / (s->ib.Format == DXGI_FORMAT_R16_UINT ? 2 : 4);
}

void Run::go(const Caller &k) {
    if (iaChanged) {
        iaChanged = false;
        if (ibSet) {
            D3D12_INDEX_BUFFER_VIEW v = s->ib;
            if (ib)
                v = { ib->va, (UINT)ib->size, ib->fmt == DXGI_FORMAT_R16_UINT ? DXGI_FORMAT_R16_UINT : DXGI_FORMAT_R32_UINT };
            o_SetIb(l, &v);
        }
        for (UINT i = 0; i < 8; i++)
            if (vbSet >> i & 1) {
                D3D12_VERTEX_BUFFER_VIEW v = s->vb[i];
                if (vb[i])
                    v = { vb[i]->va, (UINT)vb[i]->size, vb[i]->stride ? vb[i]->stride : v.StrideInBytes };
                o_SetVb(l, i, 1, &v);
            }
    }
    if (bindsChanged && !tables()) {
        dropped++;
        return;
    }
    Pipe *p = s->pipe;
    if (p && p->fix && p->state == 2) {
        bool all = true;
        for (UINT t : p->needs) {
            bool f = false;
            for (auto &b : binds)
                if (b.stage == 0 && b.reg == t)
                    f = true;
            if (!f)
                all = false;
        }
        if (all != psoSet) {
            o_SetPso(l, all ? p->made.Get() : s->pso);
            psoSet = all;
        }
    }
    same(k);
    drawn++;
    if (tint && p && p->ps && tintState(p, psoSet, tint - 1) == 2) {
        o_SetPso(l, p->tint[psoSet][tint - 1].pso.Get());
        same(k);
        o_SetPso(l, psoSet ? p->made.Get() : s->pso);
    }
}

void Run::same(const Caller &k) {
    if (k.k == Caller::Indexed)
        o_DrawIx(l, k.count, k.inst, k.first, k.base, k.inst0);
    else if (k.k == Caller::Plain)
        o_Draw(l, k.count, k.inst, k.first, k.inst0);
    else
        o_Indirect(l, k.sig, k.max, k.args, k.argOff, k.counts, k.countOff);
}

bool Run::tables() {
    bindsChanged = false;
    Root *r = s->root;
    if (!r) {
        warnOnce("noroot", "a mesh is drawn with a root signature that wasn't seen being made");
        return binds.empty();
    }
    u64 want = 0;
    for (auto &b : binds) {
        Place p = r->srv[b.stage][b.reg];
        if (p.kind == 1 && r->size[p.param])
            want |= 1ull << p.param;
        else if (p.kind == 2 && b.g && b.g->buffer) {
            o_SetRootSrv(l, p.param, b.g->va);
            patched |= 1ull << p.param;
        } else {
            char k[40];
            sprintf_s(k, "nt%d%d", b.stage, b.reg);
            sayOnce(k, "%cs-t%d isn't used by the game's shader here, so it's left out", b.stage ? 'p' : 'v', b.reg);
        }
    }
    for (UINT p = 0; p < 64; p++) {
        bool now = want >> p & 1, had = patched >> p & 1;
        if (!now) {
            if (had && r->size[p]) {
                o_SetTable(l, p, Gpu{ s->arg[p] });
                patched &= ~(1ull << p);
            }
            continue;
        }
        Big *g = s->big;
        u64 h = s->arg[p];
        UINT n = r->size[p];
        if (!g || h < g->gpu || h >= g->gend) {
            warnOnce("nobig", "a mesh is drawn from a texture table that wasn't seen being made");
            return false;
        }
        n = (UINT)std::min<u64>(n, (g->gend - h) / g->inc);
        Cpu to;
        Gpu tg;
        if (!g->ring.take(n, &to, &tg)) {
            warnOnce("full", "no room for more changed texture tables: this wants %u places of %u", n, g->ring.count);
            return false;
        }
        const auto T = D3D12_DESCRIPTOR_HEAP_TYPE_CBV_SRV_UAV;
        o_CopySimple(g_dev, n, to, { g->tw.ptr + (SIZE_T)(h - g->gpu) }, T);
        for (auto &b : binds) {
            Place q = r->srv[b.stage][b.reg];
            if (q.kind == 1 && q.param == p && q.off < n && b.srv.ptr)
                o_CopySimple(g_dev, 1, { to.ptr + (SIZE_T)q.off * g->inc }, b.srv, T);
        }
        o_SetTable(l, p, tg);
        patched |= 1ull << p;
    }
    return true;
}

void Run::back() {
    if (psoSet)
        o_SetPso(l, s->pso);
    if (ibSet)
        o_SetIb(l, s->hasIb ? &s->ib : nullptr);
    for (UINT i = 0; i < 8; i++)
        if (vbSet >> i & 1)
            o_SetVb(l, i, 1, &s->vb[i]);
    Root *r = s->root;
    for (UINT p = 0; r && p < 64; p++)
        if (patched >> p & 1) {
            if (r->size[p])
                o_SetTable(l, p, Gpu{ s->arg[p] });
            else
                o_SetRootSrv(l, p, s->arg[p]);
        }
}

static bool drawMods(List *l, St &s, const Caller &c, int tint) {
    Rd k(g_ml);
    Mods *m = g_mods.get();
    if (!m)
        return false;
    const std::vector<Section *> *by[3] = {};
    if (!m->byShader.empty()) {
        auto i = m->byShader.find(s.pipe->vs);
        if (i != m->byShader.end())
            by[0] = &i->second;
        if (s.pipe->ps) {
            i = m->byShader.find(s.pipe->ps);
            if (i != m->byShader.end())
                by[1] = &i->second;
        }
    }
    if (!m->byMesh.empty() && c.k != Caller::Plain && s.hasIb) {
        know(s);
        if (s.id) {
            auto i = m->byMesh.find(s.id);
            if (i != m->byMesh.end())
                by[2] = &i->second;
        } else
            s.n[T_NOID]++;
    }
    if (g_debug) {
        char q[24];
        sprintf_s(q, "id%08x", s.id);
        sayOnce(q, "seen: mesh %08x, %u bytes, vs %016llx ps %016llx, %s, mod %s", s.id, s.ib.SizeInBytes, s.pipe->vs, s.pipe->ps,
                c.k == Caller::Indirect ? "indirect" : "direct", by[2] ? "yes" : "no");
    }
    if (!by[0] && !by[1] && !by[2])
        return false;
    // the game records its lists on several threads, and a mod's variables are there only once: one modded draw at a time
    static std::mutex one;
    std::lock_guard<std::mutex> turn(one);
    Own own;
    Doing now("drawing with a mod", "mesh", s.id);
    Run r;
    std::vector<Section *> ran;
    r.l = l;
    r.s = &s;
    r.c = &c;
    r.jobs = &s.jobs;
    r.tint = tint;
    bool any = false;
    for (auto *v : by)
        if (v)
            for (Section *x : *v) {
                if (x->firstIndex >= 0 || x->indexCount >= 0) {
                    if (c.k == Caller::Indirect) {
                        sayOnce("part" + x->name, "%s: this mesh is drawn in a way that doesn't tell its parts apart, so the section is left out",
                                x->name.c_str());
                        continue;
                    }
                    if ((x->firstIndex >= 0 && (UINT)x->firstIndex != c.first) || (x->indexCount >= 0 && (UINT)x->indexCount != c.count))
                        continue;
                }
                if (!ready(x))
                    continue;
                if (s.pipe->fix && s.pipe->state != 2 && v == by[2]) {
                    int z = 0;
                    if (s.pipe->state.compare_exchange_strong(z, 1)) {
                        Pipe *p = s.pipe;
                        inBackground([p] { makeFixed(p); }, [p] { p->state = 3; }, "a replacement vertex shader");
                    }
                    if (s.pipe->state < 2)
                        continue;
                }
                Doing part("section", x->name.c_str());
                r.exec(x->cmds, 0);
                if (r.endless()) {
                    warn("%s never ends: its lists run each other over and over. It stays off", x->name.c_str());
                    x->ready = 3;
                    r.steps = 0;   // the others go on
                }
                if (!x->post.empty())
                    ran.push_back(x);
                any = true;
            }
    if (!any)
        return false;
    const bool skip = r.skip;
    if (!skip)
        r.go(c);
    for (Section *x : ran) {
        r.steps = 0;
        r.exec(x->post, 0);
        if (r.endless() && x->ready.exchange(3) != 3)
            warn("%s never ends after the draw: its lists run each other over and over. It stays off", x->name.c_str());
    }
    r.back();
    s.n[T_MOD] += r.drawn;
    s.n[T_DROPPED] += r.dropped;
    if (s.id && by[2]) {
        char q[24];
        sprintf_s(q, "dr%08x%d", s.id, r.drawn > 0);
        sayOnce(q, "mesh %08x (vs %016llx ps %016llx): %d mod draws, %d left out, game's own %s", s.id, s.pipe->vs, s.pipe->ps, r.drawn, r.dropped,
                skip ? "hidden" : "changed");
    }
    if (skip && !r.drawn && r.dropped)
        return false;   // better the game's mesh than none
    return true;
}

static bool draw(List *l, const Caller &c) {   // true = the game's draw is taken care of
    St &s = stOf(l);
    s.n[T_DRAWS]++;
    if (!s.pipe) {
        s.n[T_NOPIPE]++;
        if (askingWho())
            noteBlind(s, c.k == Caller::Indirect ? "indirect" : c.k == Caller::Indexed ? "indexed" : "plain", c.k == Caller::Indirect ? 0 : c.count);
        return false;
    }
    int tint = 0;
    if (hunting() && hunt(s, c, tint))   // first, so that Windseal still lists what's hidden
        return true;
    if (isHidden(s, c))
        return true;
    if (!tint)
        return drawMods(l, s, c, 0);
    if (drawMods(l, s, c, tint))
        return true;
    Own own;   // no mod has a part in it: the game's own draw, and the colour
    Run r;
    r.l = l;
    r.s = &s;
    r.c = &c;
    r.tint = tint;
    r.go(c);
    return true;
}

static void undo(List *l) {   // after a fault halfway: everything a mod can have changed goes back to what the game had set
    Own own;
    St &s = stOf(l);
    if (s.pso)
        o_SetPso(l, s.pso);
    o_SetIb(l, s.hasIb ? &s.ib : nullptr);
    o_SetVb(l, 0u, 8u, s.vb);
    Root *r = s.root;
    if (!r)
        return;
    for (UINT p = 0; p < 64; p++)
        if (r->size[p] && s.arg[p])
            o_SetTable(l, p, Gpu{ s.arg[p] });
    for (auto &stage : r->srv)
        for (auto &q : stage)
            if (q.kind == 2 && s.arg[q.param])
                o_SetRootSrv(l, q.param, s.arg[q.param]);
}

static void undoSafe(List *l) {
    __try {
        undo(l);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        recover(GetExceptionCode());
        warn("the game's own state couldn't be put back after that (%08lx): this picture may look wrong", GetExceptionCode());
    }
}

bool drawSafe(List *l, const Caller &c) {
    __try {
        return draw(l, c);
    } __except (fault(GetExceptionInformation())) {
        recover(GetExceptionCode());
        undoSafe(l);
        return false;
    }
}

void runJobs(List *l, std::vector<Job> &jobs) {
    ID3D12DescriptorHeap *h = g_mineHeap.Get();
    o_SetHeaps(l, 1, &h);
    l->SetComputeRootSignature(g_shaderRoot.Get());
    std::set<ID3D12Resource *> u;
    for (auto &j : jobs)
        for (auto &g : j.uav)
            u.insert(g->res.Get());
    for (auto *r : u)
        barrier(l, r, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE, D3D12_RESOURCE_STATE_UNORDERED_ACCESS);
    for (auto &j : jobs) {
        o_SetPso(l, j.g->compute.Get());
        l->SetComputeRootDescriptorTable(0, j.table);
        l->Dispatch(j.x, j.y, j.z);
        D3D12_RESOURCE_BARRIER b = { D3D12_RESOURCE_BARRIER_TYPE_UAV };
        l->ResourceBarrier(1, &b);
    }
    for (auto *r : u)
        barrier(l, r, D3D12_RESOURCE_STATE_UNORDERED_ACCESS, D3D12_RESOURCE_STATE_NON_PIXEL_SHADER_RESOURCE);
    jobs.clear();
}
