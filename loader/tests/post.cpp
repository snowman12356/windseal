// "post" lines, broken register numbers and faults: what loader 0.8 put right. No game needed
// cl /EHa /std:c++17 /utf-8 post.cpp ..\src\mods.cpp ..\src\common.cpp user32.lib, then: post <an empty folder>
#include "../src/mods.h"
#include <stdio.h>
void reloadMods() {}
static int bad;

static void check(const char *what, bool ok) {
    printf("%s %s\n", ok ? "ok   " : "BREAK", what);
    bad += !ok;
}

static void put(const std::wstring &file, const std::string &text) {
    FILE *f;
    if (!_wfopen_s(&f, file.c_str(), L"wb")) {
        fwrite(text.data(), 1, text.size(), f);
        fclose(f);
    }
}

static SRWLOCK g_lock = SRWLOCK_INIT;
static int g_own;
static int *volatile g_nowhere;

struct Held {
    Held() {
        AcquireSRWLockShared(&g_lock);
        g_own++;
    }

    ~Held() {
        g_own--;
        ReleaseSRWLockShared(&g_lock);
    }
};

__declspec(noinline) static void breaks(std::vector<int> &v) {
    v.push_back(1);
    *g_nowhere = 1;
}

__declspec(noinline) static void holds() {
    Held h;
    std::vector<int> v;
    breaks(v);
}

static void caught() {
    __try {
        holds();
    } __except (fault(GetExceptionInformation())) {
    }
}

int wmain(int c, wchar_t **v) {
    if (c < 2)
        return 1;
    g_modsDir = g_gameDir = v[1];
    CreateDirectoryW((g_modsDir + L"\\Mods").c_str(), 0);
    put(g_modsDir + L"\\d3dx.ini", "");
    put(g_modsDir + L"\\Mods\\a.ini", R"([Constants]
global $on = 1
global $off = 0
global $a = 0
global $b = 0
global $c = 0
global $d = 0
global $order = 0
run = CommandListOne
post $order = $order * 10 + 3

[CommandListOne]
$order = $order * 10 + 1
post $order = $order * 10 + 2
if $on == 1
  post $a = 1
else
  post $a = 2
endif
if $off == 1
  post $b = 1
elif $on == 1
  post $b = 2
  if $off == 1
    post $c = 1
  endif
  post $d = 4
else
  post $b = 3
endif

[TextureOverridePlain]
hash = 11111111
if $on == 1
  handling = skip
endif
run = CommandListNoPost

[CommandListNoPost]
$a = 5

[TextureOverridePost]
hash = 22222222
$a = 1
post $a = 0
run = CommandListOne

[TextureOverrideTogether]
hash = 33333333
pre run = CommandListOne

[TextureOverrideNumbers]
hash = 44444444
ps-t-1 = ResourceR
ps-t128 = ResourceR
ps-t127 = ResourceR
ps-tx = ResourceR
cs-u8 = ResourceR
cs-cb-3 = vs-cb0
cs-cb1 = vs-cb14
cs-cb1 = copy vs-cb2

[TextureOverrideDeep]
hash = 55555555
$a = )" + std::string(100000, '(') + "1\n$b = ((((1))))\n[ResourceR]\nfilename = r.dds\n");
    auto m = loadMods();
    auto val = [&](const char *n) { return m->vars[std::string("mods\\a.ini\\") + n]->v; };
    auto mesh = [&](UINT id) { return m->byMesh[id].at(0); };
    check("post lines come after the others, also through a list", val("order") == 123);
    check("a post line inside an if counts when the if does", val("a") == 1);
    check("elif and else work for post lines", val("b") == 2);
    check("so does an if inside an if", val("c") == 0 && val("d") == 4);
    check("a mesh without post lines has none, not even its ifs", mesh(0x11111111)->post.empty() && mesh(0x11111111)->cmds.size() == 3);
    auto *p = mesh(0x22222222);
    check("a mesh keeps its post lines", p->post.size() == 2 && p->post[0].k == Cmd::SetVar && p->post[1].k == Cmd::RunList);
    check("a list is run in two halves", p->cmds.size() == 2 && p->cmds[1].half == 1 && p->post[1].half == 2);
    p = mesh(0x33333333);
    check("with pre in front it's run at once", p->post.empty() && p->cmds.size() == 1 && p->cmds[0].half == 0);
    p = mesh(0x44444444);
    check("only real register numbers are taken", p->cmds.size() == 2 && p->cmds[0].idx == 127 && p->cmds[1].idx == 1 && p->cmds[1].jump == 2);
    check("thousands of brackets are refused, a few are fine", mesh(0x55555555)->cmds.size() == 1);
    caught();
    bool freed = TryAcquireSRWLockExclusive(&g_lock) != 0;
    check("a fault that's caught lets go of its locks", freed && g_own == 0);
    check("and switches mods off", g_off);
    return bad;
}
