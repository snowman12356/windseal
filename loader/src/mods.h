// Windseal loader: mod files (the 3DMigoto .ini format) as data. GPL-3.0-or-later.
#pragma once
#include "common.h"

struct Var {
    std::string full;
    float v = 0;
    bool persist = false;
};

struct Frame {
    float time = 0, width = 0, height = 0;
};

extern Frame g_frame;
extern float g_ini[1000][4];   // IniParams: x0..w999

struct Expr {   // a small tree; leaves are numbers, variables or built-in values

    enum Op { Num, VarRef, IniParam, Time, Width, Height, Or, And, Eq, Ne, Lt, Le, Gt, Ge, Add, Sub, Mul, Div, Floor, Mod, Pow, Not, Neg } op = Num;

    float num = 0;
    Var *var = nullptr;
    int idx = 0, comp = 0;
    std::unique_ptr<Expr> a, b;
    float eval() const;
};

typedef std::unique_ptr<Expr> ExprP;

struct Resource {   // [Resource...]
    std::string name;
    std::wstring file;
    std::string type, format;
    UINT stride = 0, arraySize = 0;
    bool rw = false;
    std::string data;
    std::atomic<int> state{ 0 };   // 0 not asked for, 1 loading, 2 ready, 3 failed
    std::shared_ptr<struct GpuRes> gpu;   // set before state becomes 2
};
struct Section;

struct Shader {   // [CustomShader...]
    std::string name;
    std::wstring vs, ps, cs;
    Section *list = nullptr;
    std::string blend, cull, topology;
    std::atomic<int> state{ 0 };
    std::shared_ptr<struct GpuShader> gpu;
};

struct Cmd {
    enum Kind {
        SetVar,
        SetIni,
        If,
        ElseIf,
        EndIf,
        Skip,
        RunList,
        RunShader,
        BindSrv,
        BindUav,
        BindCb,
        BindVb,
        BindIb,
        DrawCaller,
        Draw,
        DrawIndexed,
        DrawAuto,
        Dispatch
    } k;

    Var *var = nullptr;
    int idx = 0, comp = 0;
    char stage = 0;
    Resource *res = nullptr;
    bool iniparams = false;
    ExprP e[5];
    Section *list = nullptr;
    Shader *shader = nullptr;
    int jump = 0;   // where to go when an if is false / a branch ends
    int half = 0;   // RunList: 0 all of it, 1 only what comes before the draw, 2 only what comes after
};

struct Section {   // anything that holds commands
    std::string name;
    std::vector<Cmd> cmds, post;   // post: after the draw
    // [TextureOverride] and [ShaderOverride]
    u64 hash = 0;
    int priority = 0;
    int firstIndex = -1, indexCount = -1;
    std::vector<Resource *> uses;
    std::vector<Shader *> shaders;
    std::atomic<int> ready{ 0 };   // 0 not looked at, 1 waiting for files, 2 go
};

struct Key {
    std::string name;

    struct Combo {
        std::vector<int> down, up;
    };

    std::vector<Combo> keys, back;

    enum { Activate, Hold, Toggle, Cycle } type = Activate;

    ExprP cond;
    std::vector<std::pair<Var *, std::vector<float>>> vars;
    std::vector<Section *> run;
    int releaseDelay = 0;
    bool wrap = true;
    bool was = false, on = false;
    int at = -1;
    u64 releaseAt = 0;
    std::vector<float> before;

    void set() {
        before.clear();
        for (auto &v : vars) {
            before.push_back(v.first->v);
            if (!v.second.empty())
                v.first->v = v.second[0];
        }
    }

    void unset() {
        for (size_t i = 0; i < vars.size() && i < before.size(); i++)
            vars[i].first->v = before[i];
    }
};

struct Mods {
    std::map<std::string, std::unique_ptr<Var>> vars;
    std::map<std::string, std::unique_ptr<Resource>> res;
    std::map<std::string, std::unique_ptr<Shader>> shaders;
    std::map<std::string, std::unique_ptr<Section>> lists;
    std::vector<std::unique_ptr<Section>> all;
    std::vector<std::unique_ptr<Key>> keys;
    Key reload;
    std::unordered_map<UINT, std::vector<Section *>> byMesh;
    std::unordered_map<u64, std::vector<Section *>> byShader;
    std::vector<Section *> constants, present;
    std::map<std::string, std::string> onDisk;   // d3dx_user.ini as it was last read or written, also for mods that are off
    int files = 0;
};

static const int MOSTSTEPS = 100000;   // commands a mod may run for one draw or one picture. Lists can run each other, or themselves, without an end
std::unique_ptr<Mods> loadMods();
bool saveUser(Mods &m);   // false: not now, try again in a moment
extern bool (*g_keyDown)(int vk);   // whether a key is down now; only asked while the game is in front
void pollKeys(Mods &m, bool inFront, const std::function<void(Section *, bool post)> &run);   // reload keys call reloadMods
void reloadMods();
