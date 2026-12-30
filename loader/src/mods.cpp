// Windseal loader: reads mod files (the 3DMigoto .ini format), keys and saved presets. GPL-3.0-or-later.
#include "mods.h"
#include <algorithm>
#include <math.h>
#include <unordered_set>

Frame g_frame;
float g_ini[1000][4];

float Expr::eval() const {
    switch (op) {
    case Num: return num;
    case VarRef: return var->v;
    case IniParam: return g_ini[idx][comp];
    case Time: return g_frame.time;
    case Width: return g_frame.width;
    case Height: return g_frame.height;
    case Or: return a->eval() || b->eval();
    case And: return a->eval() && b->eval();
    case Not: return !a->eval();
    case Neg: return -a->eval();
    default: break;
    }
    float x = a->eval(), y = b->eval();
    switch (op) {
    case Eq: return x == y;
    case Ne: return x != y;
    case Lt: return x < y;
    case Le: return x <= y;
    case Gt: return x > y;
    case Ge: return x >= y;
    case Add: return x + y;
    case Sub: return x - y;
    case Mul: return x * y;
    case Div: return x / y;
    case Floor: return floorf(x / y);
    case Mod: return fmodf(x, y);
    case Pow: return powf(x, y);
    default: return 0;
    }
}

struct Line {
    std::string text;
    int no;
};

struct RawSection {
    std::string kind, name, full, space;
    std::vector<Line> lines;
    const struct IniFile *file;
};   // kind in small letters

struct IniFile {
    std::wstring dir;
    std::string rel, space;
};

static const char *KINDS[] = { "textureoverride", "shaderoverride", "shaderregex", "commandlist", "customshader", "resource",
                               "constants",       "present",        "key",         "include",     "preset",       "hunting" };

static bool starts(const std::string &s, const char *p) { return s.compare(0, strlen(p), p) == 0; }

static bool readId(const std::string &s, UINT &id) {
    if (s.size() != 8 || s.find_first_not_of("0123456789abcdefABCDEF") != s.npos)
        return false;
    id = (UINT)strtoul(s.c_str(), 0, 16);
    return id != 0;
}

// meshes that got a new ID in a game update, "old = new" on each line. Windseal writes this file. It counts for every mod, one step
// only: a new ID isn't looked up again
static std::unordered_map<UINT, UINT> readMeshIds() {
    std::unordered_map<UINT, UINT> r;
    std::vector<BYTE> b;
    if (!readFile(g_modsDir + L"\\mesh_ids.ini", b, TEXTMOST))
        return r;
    std::string t = textOf(b), l, n, v;
    for (size_t at = 0; nextLine(t, at, l);) {
        UINT was, now;
        if (splitLine(l, n, v) && readId(n, was) && readId(v, now))
            r[was] = now;
    }
    if (!r.empty())
        say("%zu changed mesh IDs read from mesh_ids.ini", r.size());
    return r;
}

struct Reader {
    Mods &m;
    std::vector<std::unique_ptr<IniFile>> files;
    std::vector<RawSection> raw;
    const RawSection *cur = nullptr;
    int lineNo = 0;

    void warn(const char *what, const std::string &t) {
        std::string f = cur ? cur->file->rel : "?";
        warnOnce(f + what + t, "%s line %d: %s: %.200s", f.c_str(), lineNo, what, t.c_str());
    }

    // ---- files -> raw sections ----
    void readIni(const std::wstring &path, const std::string &rel) {
        std::vector<BYTE> b;
        if (!readFile(path, b, TEXTMOST)) {
            ::warn("can't read %s (Windows error %lu)", rel.c_str(), GetLastError());
            return;
        }
        std::string t = textOf(b);
        size_t mark = b.size() >= 3 && !memcmp(b.data(), "\xEF\xBB\xBF", 3) ? 3 : 0;
        if (t.size() != b.size() - mark || memcmp(t.data(), b.data() + mark, t.size()))
            say("%s is saved in an older text format; read as well as this PC can", rel.c_str());
        files.push_back(std::make_unique<IniFile>());
        IniFile *f = files.back().get();
        f->dir = path.substr(0, path.find_last_of(L'\\'));
        f->rel = rel;
        f->space = lower(rel);
        m.files++;
        RawSection *s = nullptr;
        int no = 0;
        bool top = true;
        std::string l;
        for (size_t at = 0; nextLine(t, at, l);) {
            no++;
            if (l.empty() || l[0] == ';')
                continue;
            if (l[0] == '[') {
                size_t z = l.find(']');
                std::string n = trim(l.substr(1, z == std::string::npos ? z : z - 1)), k = lower(n);
                top = false;
                s = nullptr;
                for (auto *p : KINDS)
                    if (starts(k, p)) {
                        raw.push_back({ p, n, k, f->space, {}, f });
                        s = &raw.back();
                        break;
                    }
                continue;
            }
            if (top) {
                std::string n, v;
                if (splitLine(l, n, v) && n == "namespace")
                    f->space = lower(v);
                continue;
            }
            if (s)
                s->lines.push_back({ l, no });
        }
    }

    static bool wild(const std::string &s, const std::string &p) {
        size_t i = 0, j = 0, star = std::string::npos, back = 0;
        while (i < s.size()) {
            if (j < p.size() && (p[j] == '?' || p[j] == s[i])) {
                i++;
                j++;
            } else if (j < p.size() && p[j] == '*') {
                star = j++;
                back = i;
            } else if (star != std::string::npos) {
                j = star + 1;
                i = ++back;
            } else
                return false;
        }
        while (j < p.size() && p[j] == '*')
            j++;
        return j == p.size();
    }

    std::vector<std::pair<std::wstring, std::pair<std::wstring, std::string>>> found;   // by whole path in capitals: the order mods load in

    void readFolder(const std::wstring &dir, const std::string &rel, const std::vector<std::string> &skip, int depth, Trail &trail) {
        if (depth > 32) {
            ::warn("%s isn't read: it's more than 32 folders deep", rel.c_str());
            return;
        }
        std::vector<std::pair<std::string, std::wstring>> ini, sub;
        std::set<std::wstring> links;
        WIN32_FIND_DATAW d;
        HANDLE h = FindFirstFileW((dir + L"\\*").c_str(), &d);
        if (h == INVALID_HANDLE_VALUE) {
            ::warn("the folder %s can't be read, so no mods come from there (Windows error %lu)", rel.c_str(), GetLastError());
            return;
        }
        do {
            std::wstring n = d.cFileName;
            if (n == L"." || n == L"..")
                continue;
            std::string k = lower(narrow(n));
            bool no = false;
            for (auto &p : skip)
                if (wild(k, lower(narrow(widen(p)))))
                    no = true;
            if (no)
                continue;
            if ((d.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) && leadsAway(dir + L"\\" + n)) {
                ::warn("%s\\%s isn't read: it leads to another computer", rel.c_str(), narrow(n).c_str());
                continue;
            }
            if (d.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) {
                sub.push_back({ k, n });
                if (d.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT)
                    links.insert(n);
            }
            else if (k.size() > 4 && k.compare(k.size() - 4, 4, ".ini") == 0)
                ini.push_back({ k, n });
        } while (FindNextFileW(h, &d));
        FindClose(h);
        std::sort(ini.begin(), ini.end());
        std::sort(sub.begin(), sub.end());
        for (auto &x : ini) {
            std::wstring up = widen(rel) + L"\\" + x.second;
            CharUpperBuffW(up.data(), (DWORD)up.size());
            found.push_back({ up, { dir + L"\\" + x.second, rel + "\\" + narrow(x.second) } });
        }
        for (auto &x : sub) {
            const std::wstring to = dir + L"\\" + x.second;
            if (trail.enter(to, links.count(x.second) != 0)) {
                readFolder(to, rel + "\\" + narrow(x.second), skip, depth + 1, trail);
                trail.leave();
            } else if (trail.left > 0)
                ::warn("%s\\%s isn't read: it leads back to a folder it's in", rel.c_str(), narrow(x.second).c_str());
            else
                warnOnce("folders", "there are too many folders in the mods folder: from %s\\%s on they aren't read", rel.c_str(), narrow(x.second).c_str());
        }
    }

    // ---- names: a mod's own first, then another mod's by its full name ----
    // full name of "ResourceBody" in Mods\X\x.ini is "resource\mods\x\x.ini\body", which is also how other files write it
    static std::string key(const std::string &space, const std::string &name) { return space + "\\" + name; }

    template <class T> T *look(std::map<std::string, std::unique_ptr<T>> &in, const std::string &kind, const std::string &full) {
        std::string n = full.substr(kind.size());
        if (!n.empty() && n[0] == '\\') {
            auto i = in.find(n.substr(1));
            if (i != in.end())
                return i->second.get();
            i = in.find(n);
            return i == in.end() ? nullptr : i->second.get();
        }
        auto i = in.find(key(cur->space, n));
        if (i != in.end())
            return i->second.get();
        i = in.find(key("d3dx.ini", n));
        return i == in.end() ? nullptr : i->second.get();
    }

    std::map<std::string, Var *> locals;

    Var *var(const std::string &n0, bool quiet = false) {   // "$name" or "$\space\name", small letters
        std::string n = n0.substr(1);
        auto l = locals.find(n);
        if (l != locals.end())
            return l->second;
        auto i = m.vars.find(n[0] == '\\' ? n.substr(1) : key(cur->space, n));
        if (i == m.vars.end())
            i = m.vars.find(key("d3dx.ini", n));
        if (i != m.vars.end())
            return i->second.get();
        if (!quiet)
            warn("no such variable", n0);
        return nullptr;
    }

    // ---- expressions ----
    struct Bad {};

    std::string x;
    size_t p = 0;
    int deep = 0, parts = 0;

    struct Deeper {   // thousands of brackets in a damaged file would use up the stack
        int &n;

        Deeper(int &k) : n(k) {
            if (n >= 200)
                throw Bad();
            n++;
        }

        ~Deeper() { n--; }
    };

    void ws() {
        while (p < x.size() && isspace((unsigned char)x[p]))
            p++;
    }

    bool eat(const char *t) {
        ws();
        size_t n = strlen(t);
        if (x.compare(p, n, t))
            return false;
        p += n;
        return true;
    }

    ExprP two(Expr::Op o, ExprP a, ExprP b) {
        if (++parts > 1000)   // a sum is worked out from the inside, so one that never ends would use up the stack too
            throw Bad();
        auto e = std::make_unique<Expr>();
        e->op = o;
        e->a = std::move(a);
        e->b = std::move(b);
        return e;
    }

    static ExprP number(float f) {
        auto e = std::make_unique<Expr>();
        e->num = f;
        return e;
    }

    static bool iniParam(const std::string &s, int *i, int *c) {
        if (s.size() > 4 || s.empty() || !strchr("xyzw", s[0]))
            return false;
        for (size_t k = 1; k < s.size(); k++)
            if (!isdigit((unsigned char)s[k]))
                return false;
        *i = s.size() > 1 ? atoi(s.c_str() + 1) : 0;
        *c = s[0] == 'w' ? 3 : s[0] - 'x';
        return true;
    }

    ExprP atom() {
        Deeper d_(deep);
        ws();
        if (p >= x.size())
            throw Bad();
        if (eat("(")) {
            auto e = level(0);
            if (!eat(")"))
                throw Bad();
            return e;
        }
        if (eat("!"))
            return two(Expr::Not, atom(), nullptr);
        if (eat("-"))
            return two(Expr::Neg, atom(), nullptr);
        if (eat("+"))
            return atom();
        char c = x[p];
        if (isdigit((unsigned char)c) || c == '.') {
            char *e;
            float f = strtof(x.c_str() + p, &e);
            if (e == x.c_str() + p)
                throw Bad();
            p = e - x.c_str();
            return number(f);
        }
        if (c == '$') {
            size_t s = p++;
            bool path = p < x.size() && x[p] == '\\';
            while (p < x.size()) {
                unsigned char d = x[p];
                if (isalnum(d) || d == '_' || d > 127 ||
                    (path && (d == '\\' || d == '.' || d == ' ' || d == '-' || d == '(' || d == '[' || d == ']' || d == '\'')))
                    p++;
                else
                    break;
            }
            std::string n = x.substr(s, p - s);
            if (path) {
                while (!n.empty() && !var(n, true)) {
                    size_t q = n.find_last_of(" -([");
                    if (q == std::string::npos)
                        break;
                    n = n.substr(0, q);
                }
                p = s + n.size();
            }
            Var *v = var(n);
            auto e = std::make_unique<Expr>();
            if (v) {
                e->op = Expr::VarRef;
                e->var = v;
            }
            return e;
        }
        size_t s = p;
        while (p < x.size() && (isalnum((unsigned char)x[p]) || x[p] == '_'))
            p++;
        std::string w = x.substr(s, p - s);
        if (w.empty())
            throw Bad();
        auto e = std::make_unique<Expr>();
        int i, k;
        if (w == "time")
            e->op = Expr::Time;
        else if (w == "res_width" || w == "window_width" || w == "rt_width")
            e->op = Expr::Width;
        else if (w == "res_height" || w == "window_height" || w == "rt_height")
            e->op = Expr::Height;
        else if (iniParam(w, &i, &k)) {
            e->op = Expr::IniParam;
            e->idx = i;
            e->comp = k;
        } else if (w == "hunting" || w == "frame_analysis") {
        }   // 0 in DirectX 12, as mods expect
        else if (w == "null") {
        } else if (w == "inf")
            e->num = INFINITY;
        else
            warn("not known here, counts as 0", w);
        return e;
    }

    ExprP power() {
        Deeper d_(deep);
        auto a = atom();
        if (eat("**"))
            return two(Expr::Pow, std::move(a), power());
        return a;
    }

    ExprP level(int n) {
        static const std::vector<std::vector<std::pair<const char *, Expr::Op>>> T = {
            { { "||", Expr::Or } },
            { { "&&", Expr::And } },
            { { "===", Expr::Eq }, { "!==", Expr::Ne }, { "==", Expr::Eq }, { "!=", Expr::Ne } },
            { { "<=", Expr::Le }, { ">=", Expr::Ge }, { "<", Expr::Lt }, { ">", Expr::Gt } },
            { { "+", Expr::Add }, { "-", Expr::Sub } },
            { { "//", Expr::Floor }, { "*", Expr::Mul }, { "/", Expr::Div }, { "%", Expr::Mod } }
        };
        if (n == (int)T.size())
            return power();
        auto a = level(n + 1);
        for (;;) {
            bool any = false;
            for (auto &o : T[n])
                if (eat(o.first)) {
                    a = two(o.second, std::move(a), level(n + 1));
                    any = true;
                    break;
                }
            if (!any)
                return a;
        }
    }

    ExprP expr(const std::string &t) {
        x = lower(t);
        p = 0;
        parts = 0;
        try {
            auto e = level(0);
            ws();
            if (p != x.size())
                throw Bad();
            return e;
        } catch (Bad &) {
            warn("can't work this out", t);
            return nullptr;
        }
    }

    static std::vector<std::string> split(const std::string &s) {
        std::vector<std::string> r;
        size_t a = 0;
        int depth = 0;
        for (size_t i = 0; i <= s.size(); i++) {
            if (i < s.size() && s[i] == '(')
                depth++;
            if (i < s.size() && s[i] == ')')
                depth--;
            if (i == s.size() || (s[i] == ',' && !depth)) {
                r.push_back(trim(s.substr(a, i - a)));
                a = i + 1;
            }
        }
        return r;
    }

    static constexpr const char *LEFTOUT = "this can't be done yet, so the line is left out";
    static constexpr const char *OUTSIDE = "a mod can only use files in the mods folder, so this one is left out";

    // ---- commands ----
    std::vector<std::pair<Section *, std::string>> later;

    Resource *resource(const std::string &v) {
        std::string n = lower(v);
        for (const char *pre : { "ref ", "copy ", "copy_desc ", "reference " })
            if (starts(n, pre))
                n = trim(n.substr(strlen(pre)));
        if (!starts(n, "resource"))
            return nullptr;
        Resource *r = look(m.res, "resource", n);
        if (!r)
            warn("no such resource", v);
        return r;
    }

    int intOf(const std::string &k, const std::string &v) {
        char *e;
        errno = 0;
        const long n = strtol(v.c_str(), &e, 10);
        if (e == v.c_str())
            warn("isn't a number, so it counts as 0", k + " = " + v);
        else if (errno == ERANGE)
            warn("is too big a number", k + " = " + v);
        return (int)n;
    }

    bool isMatch(Section &s, const std::string &k, const std::string &v) {
        if (k == "hash") {
            s.hash = strtoull(v.c_str(), 0, 16);
            return true;
        }
        if (k == "match_priority") {
            s.priority = intOf(k, v);
            return true;
        }
        if (k == "match_first_index") {
            s.firstIndex = intOf(k, v);
            return true;
        }
        if (k == "match_index_count") {
            s.indexCount = intOf(k, v);
            return true;
        }
        // known, but not done. The first ones change what a mod does, the others make no difference here
        static const std::set<std::string> missing = { "match_first_vertex", "match_vertex_count",    "filter_index",    "checktextureoverride", "iteration",
                                                       "override_byte_stride", "override_vertex_count", "uav_byte_stride", "max_executions_per_frame", "depth_filter",
                                                       "partner", "model" },
                                           quiet = { "allow_duplicate_hash", "analyse_options", "stereomode", "deny_cpu_read", "expand_region_copy" };
        if (missing.count(k) && !(k == "checktextureoverride" && lower(v) == "ib")) {   // meshes are always looked up by their index buffer
            warn(LEFTOUT, k + " = " + v);
            return true;
        }
        return quiet.count(k) || missing.count(k);
    }

    // the number of a register, such as the 12 in ps-t12
    static bool slot(const std::string &s, int most, int &n) {
        if (s.empty() || s.size() > 3 || s.find_first_not_of("0123456789") != s.npos)
            return false;
        n = atoi(s.c_str());
        return n <= most;
    }

    struct Flow {   // the open ifs of one list, and the jumps to their endif
        std::vector<Cmd> &out;
        std::vector<int> open;
        std::vector<std::vector<int>> ends;

        void begin(ExprP e) {
            Cmd c{};
            c.k = Cmd::If;
            c.e[0] = std::move(e);
            open.push_back((int)out.size());
            ends.push_back({});
            out.push_back(std::move(c));
        }

        void other(bool eif, ExprP e) {
            Cmd j{};
            j.k = Cmd::EndIf;
            j.jump = -1;
            ends.back().push_back((int)out.size());
            out.push_back(std::move(j));   // the branch above is done: leave
            if (open.back() >= 0)
                out[open.back()].jump = (int)out.size();
            open.back() = -1;
            if (!eif)
                return;
            Cmd c{};
            c.k = Cmd::ElseIf;
            c.e[0] = std::move(e);
            open.back() = (int)out.size();
            out.push_back(std::move(c));
        }

        void end() {
            if (open.back() >= 0)
                out[open.back()].jump = (int)out.size();
            for (int i : ends.back())
                out[i].jump = (int)out.size();
            open.pop_back();
            ends.pop_back();
        }
    };

    // as in 3DMigoto: an if counts for the post lines inside it too, and is looked at again after the draw
    void commands(Section &s, const std::vector<Line> &lines, bool match, Shader *own = nullptr) {
        locals.clear();
        Flow flow[2] = { { s.cmds }, { s.post } };
        auto &open = flow[0].open;
        for (auto &ln : lines) {
            lineNo = ln.no;
            std::string t = ln.text, lt = lower(t);
            Cmd c{};
            if (starts(lt, "if ") || starts(lt, "if(")) {
                for (auto &f : flow)
                    f.begin(expr(trim(t.substr(2))));
                continue;
            }
            bool eif = starts(lt, "elif ") || starts(lt, "elif(") || starts(lt, "else if");
            if (eif || lt == "else") {
                if (open.empty()) {
                    warn("without an if", t);
                    continue;
                }
                for (auto &f : flow)
                    f.other(eif, eif ? expr(trim(t.substr(lt[2] == 'i' ? 4 : 7))) : nullptr);
                continue;
            }
            if (lt == "endif") {
                if (open.empty()) {
                    warn("without an if", t);
                    continue;
                }
                for (auto &f : flow)
                    f.end();
                continue;
            }
            size_t q = t.find('=');
            if (q == std::string::npos) {
                if (starts(lt, "local ")) {
                    local(trim(lt.substr(6)));
                    continue;
                }
                warn("not understood", t);
                continue;
            }
            std::string k = trim(lt.substr(0, q)), v = trim(t.substr(q + 1)), lv = lower(v);
            bool pre = false, post = false;
            if (match && isMatch(s, k, v))
                continue;
            if (own && shaderSetting(*own, k, v))
                continue;
            if (starts(k, "pre ")) {
                k = trim(k.substr(4));
                pre = true;
            }
            if (starts(k, "post ")) {
                k = trim(k.substr(5));
                post = true;
            }
            if (starts(k, "local ")) {
                k = trim(k.substr(6));
                local(k);
            }
            if (!one(c, k, v, lv))
                continue;
            if (c.k == Cmd::RunList && !pre && !post) {   // a list's own post lines wait for the draw too
                Cmd d{};
                d.k = Cmd::RunList;
                d.list = c.list;
                d.half = 2;
                s.post.push_back(std::move(d));
                c.half = 1;
            }
            (post ? s.post : s.cmds).push_back(std::move(c));
        }
        while (!open.empty()) {
            warn("an if has no endif in", s.name);
            for (auto &f : flow)
                f.end();
        }
    }

    bool bind(Cmd &c, const std::string &k, const std::string &v, const std::string &lv) {
        c.res = resource(v);
        if (!c.res && !starts(lv, "resource"))
            warn("not supported", k + " = " + v);
        return c.res != nullptr;
    }

    void local(const std::string &n) {
        if (n.empty() || n[0] != '$')
            return;
        std::string k = "local\\" + cur->space + "\\" + cur->full + "\\" + n.substr(1);
        auto &v = m.vars[k];
        if (!v) {
            v = std::make_unique<Var>();
            v->full = k;
        }
        locals[n.substr(1)] = v.get();
    }

    bool one(Cmd &c, const std::string &k, const std::string &v, const std::string &lv) {
        if (k[0] == '$') {
            c.k = Cmd::SetVar;
            c.var = var(k);
            c.e[0] = expr(v);
            return c.var && c.e[0];
        }
        if (iniParam(k, &c.idx, &c.comp)) {
            c.k = Cmd::SetIni;
            c.e[0] = expr(v);
            return c.e[0] != nullptr;
        }
        if (k == "handling") {
            if (lv == "skip" || lv == "abort") {
                c.k = Cmd::Skip;
                return true;
            }
            if (lv != "original")
                warn("not supported", k + " = " + v);
            return false;
        }
        if (k == "run") {
            if (starts(lv, "commandlist")) {
                c.k = Cmd::RunList;
                c.list = look(m.lists, "commandlist", lv);
                if (!c.list)
                    warn("no such command list", v);
                return c.list != nullptr;
            }
            if (starts(lv, "customshader")) {
                c.k = Cmd::RunShader;
                c.shader = look(m.shaders, "customshader", lv);
                if (!c.shader)
                    warn("no such custom shader", v);
                return c.shader != nullptr;
            }
            if (!starts(lv, "builtin"))
                warn("not supported", k + " = " + v);
            return false;
        }
        if (k == "ib" || (k.size() == 3 && starts(k, "vb") && isdigit((unsigned char)k[2]))) {
            c.k = k == "ib" ? Cmd::BindIb : Cmd::BindVb;
            c.idx = k == "ib" ? 0 : k[2] - '0';
            if (lv == "null")
                return true;
            return bind(c, k, v, lv);
        }
        if (k.size() > 4 && k[2] == '-' && (k[1] == 's')) {
            c.stage = k[0];
            const char *r = k.c_str() + 3;
            if (starts(r, "cb")) {
                c.k = Cmd::BindCb;
                std::string f = lv;
                for (const char *pre : { "copy ", "ref " })
                    if (starts(f, pre))
                        f = trim(f.substr(strlen(pre)));
                if (lv == "null")
                    return false;
                if (f.size() > 5 && f[1] == 's' && starts(f.c_str() + 3, "cb") && slot(k.substr(5), 13, c.idx) && slot(f.substr(5), 13, c.jump)) {
                    c.comp = f[0];
                    return true;
                }
                warn("not supported", k + " = " + v);
                return false;
            }
            if ((r[0] == 't' || r[0] == 'u') && slot(k.substr(4), r[0] == 't' ? 127 : 7, c.idx)) {
                c.k = r[0] == 't' ? Cmd::BindSrv : Cmd::BindUav;
                if (lv == "null")
                    return true;
                if (lv == "iniparams") {
                    c.iniparams = true;
                    return true;
                }
                return bind(c, k, v, lv);
            }
        }
        if (k == "draw" || k == "drawindexed" || k == "drawinstanced" || k == "drawindexedinstanced" || k == "dispatch") {
            if (lv == "from_caller") {
                c.k = Cmd::DrawCaller;
                return true;
            }
            if (lv == "auto") {
                c.k = Cmd::DrawAuto;
                return true;
            }
            auto a = split(v);
            size_t want = k == "draw" ? 2 : k == "drawinstanced" ? 4 : k == "drawindexedinstanced" ? 5 : 3;
            if (a.size() != want) {
                warn("needs another count of numbers", k + " = " + v);
                return false;
            }
            for (size_t i = 0; i < want; i++)
                if (!(c.e[i] = expr(a[i])))
                    return false;
            if (k == "drawindexed") {
                c.k = Cmd::DrawIndexed;
                c.e[3] = std::move(c.e[2]);
                c.e[2] = std::move(c.e[1]);
            }   // count, first, base -> count, -, first, base
            else if (k == "draw") {
                c.k = Cmd::Draw;
                c.e[2] = std::move(c.e[1]);
            } else
                c.k = k == "dispatch" ? Cmd::Dispatch : k == "drawinstanced" ? Cmd::Draw : Cmd::DrawIndexed;
            return true;
        }
        warn("not supported", k + " = " + v);
        return false;
    }

    bool shaderSetting(Shader &s, const std::string &k, const std::string &v) {
        auto file = [&](std::wstring &f) {
            if (lower(v) != "null" && (f = modFile(cur->file->dir, widen(v))).empty()) {
                warn(OUTSIDE, v);
                s.state = 3;
            }
        };
        if (k == "vs")
            file(s.vs);
        else if (k == "ps")
            file(s.ps);
        else if (k == "cs")
            file(s.cs);
        else if (k == "blend")
            s.blend = lower(v);
        else if (k == "cull")
            s.cull = lower(v);
        else if (k == "topology")
            s.topology = lower(v);
        else if (k == "o0" || k == "hs" || k == "ds" || k == "gs" || k == "od" || k == "sampler" || k == "flags" || k == "max_executions_per_frame" ||
                 starts(k, "depth_") || k == "fill") {
            // fine when it asks for what's done anyway: these shaders draw onto the finished picture, filled, without a depth
            std::string l = lower(v);
            bool same = l == "null" || k == "flags" || (k == "o0" && l.size() >= 2 && l.compare(l.size() - 2, 2, "bb") == 0) || (k == "fill" && l == "solid") ||
                        (k == "depth_enable" && (l == "false" || l == "0")) || (k == "depth_write_mask" && l == "zero");
            if (!same)
                warn(LEFTOUT, k + " = " + v);
        } else
            return false;
        return true;
    }

    // ---- keys ----
    static int vkey(std::string s) {
        static const std::map<std::string, int> K = {
            { "lbutton", 1 },    { "rbutton", 2 },     { "mbutton", 4 },       { "xbutton1", 5 },    { "xbutton2", 6 },   { "back", 8 },
            { "backspace", 8 },  { "tab", 9 },         { "return", 13 },       { "enter", 13 },      { "shift", 16 },     { "control", 17 },
            { "ctrl", 17 },      { "menu", 18 },       { "alt", 18 },          { "pause", 19 },      { "capital", 20 },   { "caps", 20 },
            { "caps_lock", 20 }, { "escape", 27 },     { "space", 32 },        { "prior", 33 },      { "page_up", 33 },   { "next", 34 },
            { "page_down", 34 }, { "end", 35 },        { "home", 36 },         { "left", 37 },       { "up", 38 },        { "right", 39 },
            { "down", 40 },      { "snapshot", 44 },   { "print_screen", 44 }, { "insert", 45 },     { "delete", 46 },    { "lwin", 91 },
            { "rwin", 92 },      { "multiply", 106 },  { "add", 107 },         { "separator", 108 }, { "subtract", 109 }, { "decimal", 110 },
            { "divide", 111 },   { "numlock", 144 },   { "scroll", 145 },      { "lshift", 160 },    { "rshift", 161 },   { "lcontrol", 162 },
            { "rcontrol", 163 }, { "lmenu", 164 },     { "rmenu", 165 },       { "oem_1", 186 },     { ";", 186 },        { "oem_plus", 187 },
            { "=", 187 },        { "oem_comma", 188 }, { ",", 188 },           { "oem_minus", 189 }, { "-", 189 },        { "oem_period", 190 },
            { ".", 190 },        { "oem_2", 191 },     { "/", 191 },           { "oem_3", 192 },     { "`", 192 },        { "oem_4", 219 },
            { "[", 219 },        { "oem_5", 220 },     { "\\", 220 },          { "oem_6", 221 },     { "]", 221 },        { "oem_7", 222 },
            { "'", 222 },        { "oem_8", 223 },     { "oem_102", 226 }
        };
        if (starts(s, "vk_"))
            s = s.substr(3);
        auto i = K.find(s);
        if (i != K.end())
            return i->second;
        if (s.size() == 1 && isalnum((unsigned char)s[0]))
            return toupper(s[0]);
        if (s[0] == 'f' && s.size() > 1 && s.size() < 4) {
            int n = atoi(s.c_str() + 1);
            if (n > 0 && n < 25)
                return 111 + n;
        }
        if (starts(s, "numpad")) {
            size_t q = 6;
            while (q < s.size() && !isdigit((unsigned char)s[q]))
                q++;
            if (q < s.size())
                return 96 + s[q] - '0';
        }
        if (starts(s, "0x"))
            return (int)strtol(s.c_str(), 0, 16) & 255;
        return 0;
    }

    bool combo(const std::string &v, Key::Combo &c) {
        std::string s = lower(v) + " ", w;
        for (char ch : s) {
            if (!isspace((unsigned char)ch)) {
                w += ch;
                continue;
            }
            if (w.empty())
                continue;
            if (w == "no_modifiers") {
                for (int k : { 16, 17, 18, 91, 92 })
                    c.up.push_back(k);
            } else if (starts(w, "no_")) {
                int k = vkey(w.substr(3));
                if (w == "no_windows" || w == "no_win") {
                    c.up.push_back(91);
                    c.up.push_back(92);
                } else if (k)
                    c.up.push_back(k);
            } else {
                int k = vkey(w);
                if (!k) {
                    warn("no such key", w);
                    return false;
                }
                c.down.push_back(k);
            }
            w.clear();
        }
        return !c.down.empty();
    }

    void key(const RawSection &r) {
        auto k = std::make_unique<Key>();
        k->name = r.name;
        for (auto &l : r.lines) {
            lineNo = l.no;
            std::string n, v;
            if (!splitLine(l.text, n, v))
                continue;
            std::string lv = lower(v);
            Key::Combo c;
            if (n == "key") {
                if (combo(v, c))
                    k->keys.push_back(c);
            } else if (n == "back") {
                if (combo(v, c))
                    k->back.push_back(c);
            } else if (n == "type")
                k->type = lv == "hold" ? Key::Hold : lv == "toggle" ? Key::Toggle : lv == "cycle" ? Key::Cycle : Key::Activate;
            else if (n == "condition") {
                k->cond = expr(v);
                if (!k->cond)
                    k->cond = number(0);
            } else if (n == "release_delay")
                k->releaseDelay = std::max(0, intOf(n, v));
            else if (n == "wrap")
                k->wrap = lv == "true" || strtol(v.c_str(), 0, 10) != 0;
            else if (n == "run") {
                Section *s = starts(lv, "commandlist") ? look(m.lists, "commandlist", lv) : nullptr;
                if (s)
                    k->run.push_back(s);
                else
                    warn("no such command list", v);
            } else if (n[0] == '$') {
                if (Var *x_ = var(n)) {
                    std::vector<float> f;
                    for (auto &p_ : split(v))
                        f.push_back(strtof(p_.c_str(), 0));
                    k->vars.push_back({ x_, f });
                }
            } else if (n == "delay" || n == "transition" || n == "release_transition") {
                if (strtol(v.c_str(), 0, 10))
                    warn(LEFTOUT, l.text);
            } else if (n != "transition_type" && n != "release_transition_type" && n != "smart")
                warn("not supported", l.text);
        }
        if (!k->keys.empty())
            m.keys.push_back(std::move(k));
    }

    // ---- everything together ----
    // Lists can run each other in circles, or thousands in a row, so none of this goes from one into the next by calling itself
    void dropEmptyPosts() {   // "post" lines, or lists run after the draw, that come to nothing
        std::unordered_map<const Section *, std::vector<const Section *>> usedBy;
        std::unordered_set<const Section *> real;
        std::vector<const Section *> todo;
        auto each = [&](const std::function<void(Section *)> &f) {
            for (auto &s : m.all)
                f(s.get());
            for (auto &l : m.lists)
                f(l.second.get());
        };
        each([&](Section *s) {
            for (auto &c : s->post)
                if (c.k == Cmd::RunList && c.half == 2)
                    usedBy[c.list].push_back(s);
                else if (c.k != Cmd::If && c.k != Cmd::ElseIf && c.k != Cmd::EndIf && real.insert(s).second)
                    todo.push_back(s);
        });
        while (!todo.empty()) {
            const Section *s = todo.back();
            todo.pop_back();
            for (auto *u : usedBy[s])
                if (real.insert(u).second)
                    todo.push_back(u);
        }
        each([&](Section *s) {
            if (!real.count(s))
                s->post.clear();
        });
    }

    static void collectUses(Section *top) {   // everything a section needs, also through the lists it runs
        std::unordered_set<Section *> seen{ top };
        std::vector<Section *> todo{ top };
        auto also = [&](Section *s) {
            if (s && seen.size() < 4096 && seen.insert(s).second)
                todo.push_back(s);
        };
        for (size_t i = 0; i < todo.size(); i++) {
            Section *s = todo[i];
            for (auto *v : { &s->cmds, &s->post })
                for (auto &c : *v) {
                    if (c.res)
                        top->uses.push_back(c.res);
                    if (c.k == Cmd::RunList)
                        also(c.list);
                    if (c.k == Cmd::RunShader) {
                        top->shaders.push_back(c.shader);
                        also(c.shader->list);
                    }
                }
        }
    }

    void run() {
        readIni(g_modsDir + L"\\d3dx.ini", "d3dx.ini");
        std::vector<std::string> inc, skip = { "disabled*", "desktop.ini" };
        for (size_t i = 0; i < raw.size(); i++)
            if (raw[i].kind == "include")
                for (auto &l : raw[i].lines) {
                    std::string k, v;
                    if (!splitLine(l.text, k, v))
                        continue;
                    if (k == "include_recursive")
                        inc.push_back(v);
                    if (k == "exclude_recursive")
                        skip.push_back(v);
                }
        if (inc.empty())
            inc.push_back("Mods");
        for (auto &d : inc) {
            std::wstring at = modFile(g_modsDir, widen(d));
            if (at.empty() && fullPath(g_modsDir + L"\\" + widen(d)) == fullPath(g_modsDir))   // the mods folder itself, "."
                at = g_modsDir;
            if (at.empty()) {
                ::warn("include_recursive = %s in d3dx.ini isn't read: it isn't in the mods folder", d.c_str());
                continue;
            }
            Trail trail(at);
            readFolder(at, d, skip, 0, trail);
        }
        std::sort(found.begin(), found.end());
        for (auto &x_ : found)
            readIni(x_.second.first, x_.second.second);
        auto ids = readMeshIds();
        // names first, so that the order in the files doesn't matter
        std::map<const RawSection *, Section *> sec;
        for (auto &r : raw) {
            cur = &r;
            std::string n = r.full.size() > r.kind.size() ? r.full.substr(r.kind.size()) : "";
            if (n.size() && n[0] == '\\')
                n = n.substr(1);
            std::string k = key(r.space, n);
            if (r.kind == "constants")
                for (auto &l : r.lines) {
                    std::string t = lower(l.text);
                    bool per = false, glob = false;
                    for (;;) {
                        if (starts(t, "global ")) {
                            glob = true;
                            t = trim(t.substr(7));
                        } else if (starts(t, "persist ")) {
                            per = true;
                            t = trim(t.substr(8));
                        } else
                            break;
                    }
                    if (!glob || t.empty() || t[0] != '$')
                        continue;
                    std::string vn = trim(t.substr(1, t.find('=') == std::string::npos ? t.npos : t.find('=') - 1));
                    auto &v = m.vars[key(r.space, vn)];
                    v = std::make_unique<Var>();
                    v->full = key(r.space, vn);
                    v->persist = per;
                }
            else if (r.kind == "resource") {
                auto x_ = std::make_unique<Resource>();
                x_->name = r.name;
                for (auto &l : r.lines) {
                    std::string a, v;
                    if (!splitLine(l.text, a, v))
                        continue;
                    if (a == "filename") {
                        if ((x_->file = modFile(r.file->dir, widen(v))).empty() && !v.empty()) {
                            warn(OUTSIDE, v);
                            x_->state = 3;
                        }
                    } else if (a == "type") {
                        x_->type = lower(v);
                        x_->rw = starts(x_->type, "rw");
                    } else if (a == "format")
                        x_->format = lower(v);
                    else if (a == "stride")
                        x_->stride = (UINT)strtoul(v.c_str(), 0, 0);
                    else if (a == "array")
                        x_->arraySize = (UINT)strtoul(v.c_str(), 0, 0);
                    else if (a == "data")
                        x_->data = v;
                }
                m.res[k] = std::move(x_);
            } else if (r.kind == "commandlist" || r.kind == "customshader") {
                auto s = std::make_unique<Section>();
                s->name = r.name;
                sec[&r] = s.get();
                if (r.kind == "customshader") {
                    auto h = std::make_unique<Shader>();
                    h->name = r.name;
                    h->list = s.get();
                    m.shaders[k] = std::move(h);
                    m.all.push_back(std::move(s));
                } else {
                    auto &l = m.lists[k];
                    if (l)
                        m.all.push_back(std::move(l));
                    l = std::move(s);
                }
            }   // the same name twice: the last one counts, and the first is still read
        }
        for (auto &r : raw) {
            cur = &r;
            if (r.kind == "commandlist")
                commands(*sec[&r], r.lines, false);
            else if (r.kind == "customshader") {
                std::string n = r.full.substr(12);
                commands(*sec[&r], r.lines, false, m.shaders[key(r.space, n)].get());
            } else if (r.kind == "key")
                key(r);
            else if (r.kind == "constants") {
                auto s = std::make_unique<Section>();
                s->name = r.name;
                std::vector<Line> l;
                for (auto &q : r.lines) {
                    std::string t = q.text, lt = lower(t);
                    for (;;) {
                        if (starts(lt, "global "))
                            t = trim(t.substr(7));
                        else if (starts(lt, "persist "))
                            t = trim(t.substr(8));
                        else
                            break;
                        lt = lower(t);
                    }
                    if (t.find('=') != std::string::npos || starts(lt, "if") || starts(lt, "el") || lt == "endif")
                        l.push_back({ t, q.no });
                }
                commands(*s, l, false);
                m.constants.push_back(s.get());
                m.all.push_back(std::move(s));
            } else if (r.kind == "present") {
                auto s = std::make_unique<Section>();
                s->name = r.name;
                commands(*s, r.lines, false);
                m.present.push_back(s.get());
                m.all.push_back(std::move(s));
            } else if (r.kind == "textureoverride" || r.kind == "shaderoverride") {
                auto s = std::make_unique<Section>();
                s->name = r.file->rel + " [" + r.name + "]";
                commands(*s, r.lines, true);
                if (s->hash && !(s->cmds.empty() && s->post.empty())) {
                    if (r.kind[0] == 't') {
                        auto to = ids.find((UINT)s->hash);
                        m.byMesh[to == ids.end() ? (UINT)s->hash : to->second].push_back(s.get());
                    } else
                        m.byShader[s->hash].push_back(s.get());
                }
                m.all.push_back(std::move(s));
            } else if (r.kind == "hunting") {
                for (auto &l : r.lines) {
                    lineNo = l.no;
                    std::string n, v;
                    Key::Combo c;
                    if (splitLine(l.text, n, v) && n == "reload_config" && combo(v, c))
                        m.reload.keys.push_back(c);
                }
            } else if (r.kind == "shaderregex")
                warn("can't be done in DirectX 12", r.name);
            else if (r.kind == "preset")
                warn("a section of this kind can't be done yet, so it's left out", r.name);
        }
        if (m.reload.keys.empty())
            m.reload.keys.push_back({ { VK_F10 }, { 16, 17, 18 } });   // as in 3DMigoto
        dropEmptyPosts();
        for (auto &s : m.all)
            collectUses(s.get());
        auto order = [](Section *a, Section *b) {
            return a->priority < b->priority;
        };
        for (auto &x_ : m.byMesh)
            std::stable_sort(x_.second.begin(), x_.second.end(), order);
        for (auto &x_ : m.byShader)
            std::stable_sort(x_.second.begin(), x_.second.end(), order);
    }
};

static void runPlain(Section *s, int &steps, int depth = 0, int half = 0) {   // variables only: for [Constants]
    for (auto *v : { &s->cmds, &s->post }) {
        if (half == (v == &s->cmds ? 2 : 1))
            continue;
        for (size_t i = 0; i < v->size();) {
            if (++steps > MOSTSTEPS)
                return;
            auto &c = (*v)[i];
            if (c.k == Cmd::If || c.k == Cmd::ElseIf) {
                i = c.e[0] && c.e[0]->eval() ? i + 1 : c.jump;
                continue;
            }
            if (c.k == Cmd::EndIf) {
                i = c.jump;
                continue;
            }
            if (c.k == Cmd::SetVar)
                c.var->v = c.e[0]->eval();
            if (c.k == Cmd::SetIni)
                g_ini[c.idx][c.comp] = c.e[0]->eval();
            if (c.k == Cmd::RunList && depth < 16)
                runPlain(c.list, steps, depth + 1, c.half);
            i++;
        }
    }
}

static std::wstring userFile() { return g_modsDir + L"\\d3dx_user.ini"; }

// the saved settings: full name in small letters -> value. False when there is a file but it can't be read now, such as while a virus
// scanner has it: that isn't the same as nothing saved
static bool readUser(std::map<std::string, std::string> &r) {
    std::vector<BYTE> b;
    if (!readFile(userFile(), b, TEXTMOST)) {
        DWORD e = GetLastError();
        return e == ERROR_FILE_NOT_FOUND || e == ERROR_PATH_NOT_FOUND;
    }
    std::string t = textOf(b), l;
    for (size_t at = 0; nextLine(t, at, l);) {
        size_t q = l.rfind('=');
        if (l.size() < 4 || l[0] != '$' || q == std::string::npos)
            continue;
        size_t from = l[1] == '\\' ? 2 : 1;
        r[lower(trim(l.substr(from, q - from)))] = trim(l.substr(q + 1));
    }
    return true;
}

static std::string number(float v) {
    char b[64];
    sprintf_s(b, "%.9g", v);
    return b;
}

std::unique_ptr<Mods> loadMods() {
    auto m = std::make_unique<Mods>();
    {
        Reader r{ *m };
        r.run();
    }
    for (auto *s : m->constants) {
        int steps = 0;
        runPlain(s, steps);
        if (steps > MOSTSTEPS)
            warn("[%s] never ends: its lists run each other over and over, so it was broken off", s->name.c_str());
    }
    // saved presets win over what the mod starts with
    bool known = readUser(m->onDisk);
    for (int i = 0; !known && i < 5; i++) {
        Sleep(10);
        known = readUser(m->onDisk);
    }
    if (!known) {
        warn("the saved settings in d3dx_user.ini can't be read now (Windows error %lu): mods start with their own", GetLastError());
        // as if those were saved, so that only what is changed from here on goes into the file
        for (auto &v : m->vars)
            if (v.second->persist)
                m->onDisk[v.first] = number(v.second->v);
    }
    for (auto &x : m->onDisk) {
        auto i = m->vars.find(x.first);
        if (i != m->vars.end() && i->second->persist)
            i->second->v = strtof(x.second.c_str(), 0);
    }
    size_t n = 0;
    for (auto &x : m->byMesh)
        n += x.second.size();
    size_t h = 0;
    for (auto &x : m->byShader)
        h += x.second.size();
    say("mods read from %s: %d files, %zu mesh sections, %zu shader sections, %zu resources, %zu keys", narrow(g_modsDir).c_str(), m->files, n, h,
        m->res.size(), m->keys.size());
    return m;
}

// Windseal writes this file too. So only what changed in the game goes in, and the rest stays as it is in the file now
bool saveUser(Mods &m) {
    std::map<std::string, std::string> all;
    if (!readUser(all)) {   // written now, it would lose what's in it for mods that are off
        warnOnce("user file", "d3dx_user.ini can't be read now (Windows error %lu): settings are saved a little later", GetLastError());
        return false;
    }
    for (auto &v : m.vars)
        if (v.second->persist) {
            auto was = m.onDisk.find(v.first);
            bool same = was != m.onDisk.end() && strtof(was->second.c_str(), 0) == v.second->v;
            if (same && all.count(v.first))
                continue;
            all[v.first] = number(v.second->v);
        }
    std::string t = "; AUTOMATICALLY GENERATED FILE - DO NOT EDIT\r\n;\r\n; The mod loader writes this file when a setting that is kept (persist)\r\n; changes "
                    "in the game.\r\n;\r\n[Constants]\r\n";
    for (auto &v : all)
        t += "$\\" + v.first + " = " + v.second + "\r\n";
    std::wstring f = userFile(), n = f + L".part";   // not .new, which is what Windseal writes
    HANDLE h = makeOwn(g_modsDir, L"d3dx_user.ini.part");
    DWORD w = 0, why = 0;
    bool ok = h != INVALID_HANDLE_VALUE && WriteFile(h, t.data(), (DWORD)t.size(), &w, 0) && w == t.size();
    if (!ok)
        why = GetLastError();
    if (h != INVALID_HANDLE_VALUE)
        CloseHandle(h);
    if (!ok || !MoveFileExW(n.c_str(), f.c_str(), MOVEFILE_REPLACE_EXISTING)) {
        warn("couldn't save the settings in d3dx_user.ini (Windows error %lu)", ok ? GetLastError() : why);
        return true;   // said, and with the next change it's tried again
    }
    m.onDisk = std::move(all);
    return true;
}

bool (*g_keyDown)(int) = [](int k) {
    return GetAsyncKeyState(k) < 0;
};

void pollKeys(Mods &m, bool mine, const std::function<void(Section *, bool post)> &run) {
    u64 now = GetTickCount64();
    static int told;   // what was pressed just before something went wrong
    auto pressed = [&](const Key &k) {
        if (told < 300)
            say("key [%s] pressed%s", k.name.c_str(), ++told == 300 ? "; no more of these from here on" : "");
    };
    auto held = [&](const std::vector<Key::Combo> &v) {
        if (!mine)
            return false;
        for (auto &c : v) {
            bool ok = true;
            for (int k : c.down)
                if (!g_keyDown(k))
                    ok = false;
            for (int k : c.up)
                if (g_keyDown(k))
                    ok = false;
            if (ok)
                return true;
        }
        return false;
    };
    {
        bool d = held(m.reload.keys);
        if (d && !m.reload.was) {
            say("reload key pressed");
            reloadMods();
        }
        m.reload.was = d;
    }
    for (auto &kp : m.keys) {
        Key &k = *kp;
        bool fwd = held(k.keys), bk = !fwd && held(k.back), d = fwd || bk;
        if (k.type == Key::Hold) {
            if (d)
                k.releaseAt = 0;
            if (d && !k.on && (!k.cond || k.cond->eval())) {
                k.on = true;
                pressed(k);
                k.set();
                for (auto *s : k.run)
                    run(s, false);
            }
            if (!d && k.on) {
                if (!k.releaseAt)
                    k.releaseAt = now + k.releaseDelay;
                if (now >= k.releaseAt) {
                    k.on = false;
                    k.releaseAt = 0;
                    k.unset();
                    for (auto *s : k.run)
                        run(s, true);
                }
            }
            k.was = d;
            continue;
        }
        bool hit = d && !k.was;
        k.was = d;
        if (!hit || (k.cond && !k.cond->eval()))
            continue;
        pressed(k);
        if (k.type == Key::Cycle) {
            size_t n = 0;
            for (auto &v : k.vars)
                n = std::max(n, v.second.size());
            if (n) {
                int at = -1;
                for (size_t i = 0; i < n && at < 0; i++) {
                    bool same = true;
                    for (auto &v : k.vars)
                        if (!v.second.empty() && v.first->v != v.second[std::min(i, v.second.size() - 1)])
                            same = false;
                    if (same)
                        at = (int)i;
                }   // go on from where the values are now
                int to = at < 0 ? (k.at < 0 ? 0 : k.at) : at + (bk ? -1 : 1);
                if (at < 0 && k.at >= 0)
                    to = k.at + (bk ? -1 : 1);
                if (to < 0)
                    to = k.wrap ? (int)n - 1 : 0;
                if (to >= (int)n)
                    to = k.wrap ? 0 : (int)n - 1;
                k.at = to;
                for (auto &v : k.vars)
                    if (!v.second.empty())
                        v.first->v = v.second[std::min((size_t)to, v.second.size() - 1)];
            }
        } else if (k.type == Key::Toggle) {
            k.on = !k.on;
            if (k.on) {
                k.set();
            } else
                k.unset();
        } else
            for (auto &v : k.vars)
                if (!v.second.empty())
                    v.first->v = v.second[0];
        for (auto *s : k.run)
            run(s, k.type == Key::Toggle && !k.on);   // switching off runs the post lines, as in 3DMigoto
    }
}
