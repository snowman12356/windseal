// Windseal loader: shared helpers. GPL-3.0-or-later.
#include "common.h"
#include <intrin.h>
#include <malloc.h>
#include <psapi.h>
#include <stdarg.h>
#include <stdio.h>
#include <winioctl.h>

std::wstring g_gameDir, g_modsDir;
bool g_debug;
std::atomic<bool> g_off;
static SRWLOCK g_logLock = SRWLOCK_INIT;

static const int KEEP = 5;   // logs of earlier starts, the newest is number 1
static const u64 MOST = 8u << 20;   // bytes; after that only what's wrong is still written down
static thread_local bool t_writing;

static std::wstring logFile(int n) { return g_gameDir + L"\\windseal_loader." + (n ? std::to_wstring(n) + L".log" : L"log"); }

// how: 0 as usual, 1 something is wrong, 2 the game is closing. Other threads are gone by then, maybe in the middle of a line
static void line(const char *s, int how = 0) {
    static HANDLE h = INVALID_HANDLE_VALUE;
    static u64 size;
    if (t_writing)   // it went wrong in here
        return;
    if (how < 2)
        AcquireSRWLockExclusive(&g_logLock);
    else if (!TryAcquireSRWLockExclusive(&g_logLock))
        return;
    t_writing = true;
    if (h == INVALID_HANDLE_VALUE && how < 2) {
        // the log of a start that went wrong has to survive the next start
        for (int i = KEEP; i > 0; i--)
            MoveFileExW(logFile(i - 1).c_str(), logFile(i).c_str(), MOVEFILE_REPLACE_EXISTING);
        h = makeOwn(g_gameDir, L"windseal_loader.log", FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE);
    }
    if (h != INVALID_HANDLE_VALUE && (size < MOST || how)) {
        SYSTEMTIME t;
        GetLocalTime(&t);
        char b[1200];
        DWORD w = 0;
        // cut off when it's too long: sprintf_s would end the game instead
        int n = _snprintf_s(b, _TRUNCATE, "[%02d:%02d:%02d.%03d] %s%.1150s\r\n", t.wHour, t.wMinute, t.wSecond, t.wMilliseconds, how == 1 ? "! " : "", s);
        WriteFile(h, b, n, &w, 0);
        if (size < MOST && size + w >= MOST) {
            const char full[] = "! this log is full: from here on only what's wrong is written down\r\n";
            WriteFile(h, full, sizeof full - 1, &w, 0);
        }
        size += n;
    }
    t_writing = false;
    ReleaseSRWLockExclusive(&g_logLock);
}

static void swapIn(std::string &s, const std::string &from, const char *to) {   // capitals don't count
    if (from.size() < 4)
        return;
    for (size_t i = 0; i + from.size() <= s.size(); i++)
        if (!_strnicmp(s.c_str() + i, from.c_str(), from.size()) && (i + from.size() == s.size() || !isalnum((BYTE)s[i + from.size()]))) {
            s.replace(i, from.size(), to);
            i += strlen(to) - 1;
        }
}

// The folders above a file can hold someone's name, so only the game's and the mods' own part of a path is written down:
// "<mods>\Mods\Coat\a.dds", and "<elsewhere>\ReShade64.dll" for anything else
std::string masked(std::string s) {
    static const std::string game = narrow(g_gameDir), mods = narrow(g_modsDir);
    if (mods.size() > game.size()) {   // one may be inside the other
        swapIn(s, mods, "<mods>");
        swapIn(s, game, "<game>");
    } else {
        swapIn(s, game, "<game>");
        swapIn(s, mods, "<mods>");
    }
    auto slash = [](char c) { return c == '\\' || c == '/'; };
    auto drive = [&](size_t i) { return i + 2 < s.size() && isalpha((BYTE)s[i]) && s[i + 1] == ':' && slash(s[i + 2]) && (!i || !isalnum((BYTE)s[i - 1])); };
    auto share = [&](size_t i) { return i + 2 < s.size() && s[i] == '\\' && s[i + 1] == '\\' && isalnum((BYTE)s[i + 2]) && (!i || !slash(s[i - 1])); };
    for (size_t i = 0; i < s.size(); i++) {
        if (!drive(i) && !share(i))
            continue;
        size_t j = i + 2, last = j;
        for (; j < s.size() && !strchr(":*?\"<>|\r\n", s[j]) && !(j > i + 2 && (drive(j) || share(j))); j++)
            if (slash(s[j]))
                last = j;
        s.replace(i, last - i, "<elsewhere>");
        i += 10;
    }
    return s;
}

static bool first(const std::string &key) {
    static std::mutex m;
    static std::set<std::string> seen;
    std::lock_guard<std::mutex> l(m);
    return seen.size() <= 2000 && seen.insert(key).second;
}

#define LINE(how)                                                                                                                                              \
    char s[1100];                                                                                                                                              \
    va_list a;                                                                                                                                                 \
    va_start(a, f);                                                                                                                                            \
    _vsnprintf_s(s, _TRUNCATE, f, a);                                                                                                                          \
    va_end(a);                                                                                                                                                 \
    line(strpbrk(s, "\\/") ? masked(s).c_str() : s, how);

void say(const char *f, ...) { LINE(0) }

void warn(const char *f, ...) { LINE(1) }

void sayOnce(const std::string &key, const char *f, ...) {
    if (!first(key))
        return;
    LINE(0)
}

void warnOnce(const std::string &key, const char *f, ...) {
    if (!first(key))
        return;
    LINE(1)
}

void sayLast(const char *s) { line(s, 2); }

std::string errorText(HRESULT h) {
    static const std::map<UINT, const char *> M = { { 0x887A0001, "invalid call" },
                                                    { 0x887A0005, "device removed" },
                                                    { 0x887A0006, "device hung" },
                                                    { 0x887A0007, "device reset" },
                                                    { 0x887A0020, "driver internal error" },
                                                    { 0x887A0026, "access lost" },
                                                    { 0x8007000E, "out of memory" },
                                                    { 0x80070057, "invalid argument" },
                                                    { 0x80004002, "no such interface" },
                                                    { 0x80004001, "not implemented" },
                                                    { 0x80004005, "unspecified failure" },
                                                    { 0x80070005, "access denied" } };
    char b[60];
    auto i = M.find((UINT)h);
    sprintf_s(b, "%08lx%s%s", h, i == M.end() ? "" : ", ", i == M.end() ? "" : i->second);
    return b;
}

bool works(const char *what, HRESULT h) {
    if (SUCCEEDED(h))
        return true;
    warn("%s didn't work (%s)", what, errorText(h).c_str());
    return false;
}

// ---- when the loader itself goes wrong ----
static thread_local Doing *t_doing;

Doing::Doing(const char *w, const char *n, UINT i) : what(w), name(n), id(i), up(t_doing) { t_doing = this; }

Doing::~Doing() { t_doing = up; }

// "dxgi.dll+0x1234": tests\where.py turns that into a line of the source. Without asking Windows' module list, which another thread may hold
static void place(u64 p, char *to, size_t n) {
    MEMORY_BASIC_INFORMATION m;
    char f[MAX_PATH];
    if (VirtualQuery((void *)p, &m, sizeof m) && m.Type == MEM_IMAGE && K32GetMappedFileNameA(GetCurrentProcess(), m.AllocationBase, f, MAX_PATH)) {
        const char *b = strrchr(f, '\\');
        sprintf_s(to, n, "%.60s+0x%llx", b ? b + 1 : f, p - (u64)m.AllocationBase);
    } else
        sprintf_s(to, n, "%016llx", p);
}

static const char *thrown(const EXCEPTION_RECORD *r) {   // the name of the C++ type, as the compiler left it in the program
    if (r->ExceptionCode != 0xE06D7363 || r->NumberParameters < 4 || !r->ExceptionInformation[2])
        return nullptr;
    __try {
        auto *base = (const char *)r->ExceptionInformation[3];
        auto *info = (const int *)r->ExceptionInformation[2];
        auto *types = (const int *)(base + info[3]);
        return types[0] > 0 ? base + ((const int *)(base + types[1]))[1] + 16 : nullptr;
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        return nullptr;
    }
}

static void tell(const EXCEPTION_POINTERS *e) {   // no memory is asked for in here: that may be what's broken
    const EXCEPTION_RECORD *r = e->ExceptionRecord;
    char at[100], s[1000];
    __try {
        place((u64)r->ExceptionAddress, at, sizeof at);
        int n = sprintf_s(s, "where: %s, thread %lu", at, GetCurrentThreadId());
        if (r->ExceptionCode == EXCEPTION_ACCESS_VIOLATION && r->NumberParameters >= 2)
            sprintf_s(s + n, sizeof s - n, ", %s address %llx",
                      r->ExceptionInformation[0] == 1   ? "writing to"
                      : r->ExceptionInformation[0] == 8 ? "running code at"
                                                        : "reading from",
                      (u64)r->ExceptionInformation[1]);
        else if (const char *c = thrown(r))
            sprintf_s(s + n, sizeof s - n, ", thrown: %.200s", c);
        line(s, 1);
        n = sprintf_s(s, "while:");
        int k = 0;
        for (Doing *d = t_doing; d && k < 6; d = d->up, k++)
            n += sprintf_s(s + n, sizeof s - n, d->id ? "%s %.60s %.70s %08x" : "%s %.60s %.70s", k ? " <" : "", d->what, d->name ? d->name : "", d->id);
        line(k ? s : "while: nothing in particular", 1);
        if (r->ExceptionCode == EXCEPTION_STACK_OVERFLOW)   // no room left to look around
            return;
        CONTEXT c = *e->ContextRecord;
        n = sprintf_s(s, "called from:");
        for (int i = 0; i < 24 && c.Rip && n < 850; i++) {
            u64 base, frame;
            void *data;
            if (auto *f = RtlLookupFunctionEntry(c.Rip, &base, nullptr))
                RtlVirtualUnwind(UNW_FLAG_NHANDLER, base, c.Rip, f, &c, &data, &frame, nullptr);
            else {
                c.Rip = *(u64 *)c.Rsp;
                c.Rsp += 8;
            }
            if (!c.Rip)
                break;
            place(c.Rip, at, sizeof at);
            n += sprintf_s(s + n, sizeof s - n, "%s %s", i ? " <" : "", at);
        }
        line(s, 1);
    } __except (EXCEPTION_EXECUTE_HANDLER) {
        line("(the rest couldn't be found out)", 1);
    }
}

int fault(EXCEPTION_POINTERS *e) {
    static std::atomic<int> told;
    if (!g_off.exchange(true))
        warn("the loader made a mistake (%08lx at %p): mods are off until the game restarts", e->ExceptionRecord->ExceptionCode,
             e->ExceptionRecord->ExceptionAddress);
    else if (told < 4)
        warn("another mistake after that (%08lx at %p)", e->ExceptionRecord->ExceptionCode, e->ExceptionRecord->ExceptionAddress);
    if (told++ < 4)
        tell(e);
    return EXCEPTION_EXECUTE_HANDLER;
}

void noMemory() {
    if (!g_off.exchange(true))
        warn("there's no memory left: mods are off until the game restarts");
}

void recover(DWORD code) {
    if (code == EXCEPTION_STACK_OVERFLOW && !_resetstkoflw())
        warn("the stack couldn't be put right after that");
}

std::string narrow(const std::wstring &w) {
    int n = WideCharToMultiByte(CP_UTF8, 0, w.data(), (int)w.size(), 0, 0, 0, 0);
    std::string s(n, 0);
    WideCharToMultiByte(CP_UTF8, 0, w.data(), (int)w.size(), s.data(), n, 0, 0);
    return s;
}

std::wstring widen(const std::string &s) {
    UINT cp = CP_UTF8;
    DWORD fl = MB_ERR_INVALID_CHARS;
    int n = MultiByteToWideChar(cp, fl, s.data(), (int)s.size(), 0, 0);
    if (!n && !s.empty()) {
        cp = CP_ACP;
        fl = 0;
        n = MultiByteToWideChar(cp, fl, s.data(), (int)s.size(), 0, 0);
    }
    std::wstring w(n, 0);
    MultiByteToWideChar(cp, fl, s.data(), (int)s.size(), w.data(), n);
    return w;
}

std::string lower(std::string s) {   // names in any language: Windows knows their small letters
    bool plain = true;
    for (char &c : s) {
        if ((unsigned char)c > 127)
            plain = false;
        else if (c >= 'A' && c <= 'Z')
            c += 32;
    }
    if (plain)
        return s;
    std::wstring w = widen(s);
    CharLowerBuffW(w.data(), (DWORD)w.size());
    return narrow(w);
}

std::string trim(const std::string &s) {
    size_t a = s.find_first_not_of(" \t\r\n"), b = s.find_last_not_of(" \t\r\n");
    return a == std::string::npos ? "" : s.substr(a, b - a + 1);
}

bool nextLine(const std::string &t, size_t &at, std::string &line) {
    if (at >= t.size())
        return false;
    size_t e = std::min(t.find('\n', at), t.size());
    line = trim(t.substr(at, e - at));
    at = e + 1;
    return true;
}

bool splitLine(const std::string &line, std::string &name, std::string &value) {
    size_t q = line.find('=');
    if (q == std::string::npos)
        return false;
    name = lower(trim(line.substr(0, q)));
    value = trim(line.substr(q + 1));
    return true;
}

// UTF-8, UTF-16 with or without its mark (then every other byte is empty), or this PC's older text format
std::string textOf(const std::vector<BYTE> &b) {
    size_t n = b.size(), skip = 0, zero[2] = {};
    int wide = 0;   // 1: small end first, 2: the other way round
    if (n >= 2 && b[0] == 0xFF && b[1] == 0xFE) {
        wide = 1;
        skip = 2;
    } else if (n >= 2 && b[0] == 0xFE && b[1] == 0xFF) {
        wide = 2;
        skip = 2;
    } else if (n % 2 == 0) {
        for (size_t i = 0; i < n; i++)
            if (!b[i])
                zero[i & 1]++;
        size_t hi = std::max(zero[0], zero[1]), lo = std::min(zero[0], zero[1]);
        if (hi && hi * 8 >= n && lo * 8 <= hi)
            wide = zero[1] > zero[0] ? 1 : 2;
    }
    if (wide) {
        std::wstring w;
        w.reserve(n / 2);
        for (size_t i = skip; i + 1 < n; i += 2)
            w += (wchar_t)(wide == 1 ? b[i] | b[i + 1] << 8 : b[i] << 8 | b[i + 1]);
        if (!w.empty() && w[0] == 0xFEFF)
            w.erase(0, 1);
        return narrow(w);
    }
    if (n >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
        skip = 3;
    std::string t(b.begin() + skip, b.end());
    return t.empty() || MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, t.data(), (int)t.size(), 0, 0) ? t : narrow(widen(t));
}

bool readFile(const std::wstring &path, std::vector<BYTE> &out, u64 most) {
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, 0, OPEN_EXISTING, FILE_FLAG_SEQUENTIAL_SCAN, 0);
    if (h == INVALID_HANDLE_VALUE)
        return false;
    LARGE_INTEGER z;
    bool ok = GetFileSizeEx(h, &z) != 0;
    DWORD got = 0, why = ok ? 0 : GetLastError();
    if (ok && (u64)z.QuadPart >= most) {
        ok = false;
        why = ERROR_FILE_TOO_LARGE;
    }
    if (ok) {
        out.resize((size_t)z.QuadPart);
        ok = !z.QuadPart || ReadFile(h, out.data(), (DWORD)z.QuadPart, &got, 0);
        why = ok ? 0 : GetLastError();
        if (ok && got != z.QuadPart) {
            ok = false;
            why = ERROR_HANDLE_EOF;
        }
    }
    CloseHandle(h);
    SetLastError(why);   // for the log
    return ok;
}

std::wstring fullPath(const std::wstring &p) {
    std::wstring r(p.size() + MAX_PATH, 0);
    DWORD n = GetFullPathNameW(p.c_str(), (DWORD)r.size(), r.data(), nullptr);
    if (n > r.size()) {
        r.resize(n);
        n = GetFullPathNameW(p.c_str(), (DWORD)r.size(), r.data(), nullptr);
    }
    r.resize(n < r.size() ? n : 0);
    return r;
}

std::wstring modFile(const std::wstring &dir, const std::wstring &name) {
    if (name.empty() || name.find(L':') != name.npos)   // another drive, or something hidden behind a file
        return L"";
    std::wstring f = fullPath(dir + L"\\" + name), in = fullPath(g_modsDir) + L"\\";
    bool under = f.size() > in.size() && CompareStringOrdinal(f.c_str(), (int)in.size(), in.c_str(), (int)in.size(), TRUE) == CSTR_EQUAL;
    return under && f.find(L"\\..") == f.npos && !leadsAway(f) ? f : L"";
}

// where a link goes, read from the link itself, so that nothing is opened there. Empty when it's no link
static std::wstring linkTo(const std::wstring &p) {
    DWORD at = GetFileAttributesW(p.c_str());
    if (at == INVALID_FILE_ATTRIBUTES || !(at & FILE_ATTRIBUTE_REPARSE_POINT))
        return L"";
    HANDLE h = CreateFileW(p.c_str(), 0, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, 0, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT | FILE_FLAG_BACKUP_SEMANTICS, 0);
    if (h == INVALID_HANDLE_VALUE)
        return L"";
    std::vector<BYTE> b(MAXIMUM_REPARSE_DATA_BUFFER_SIZE);
    DWORD n = 0;
    bool ok = DeviceIoControl(h, FSCTL_GET_REPARSE_POINT, 0, 0, b.data(), (DWORD)b.size(), &n, 0) != 0;
    CloseHandle(h);
    if (!ok || n < 16)
        return L"";
    const UINT tag = *(const UINT *)b.data();
    if (tag != IO_REPARSE_TAG_SYMLINK && tag != IO_REPARSE_TAG_MOUNT_POINT)   // OneDrive's files and the like
        return L"";
    const size_t text = tag == IO_REPARSE_TAG_SYMLINK ? 20 : 16, off = *(const USHORT *)&b[8], len = *(const USHORT *)&b[10];
    return text + off + len <= n ? std::wstring((const wchar_t *)&b[text + off], len / 2) : L"";
}

static bool elsewhere(const std::wstring &p) {   // a whole path on another computer
    if (p.size() > 1 && p[0] == L'\\' && p[1] == L'\\')
        return true;
    return p.size() > 1 && p[1] == L':' && GetDriveTypeW((p.substr(0, 2) + L"\\").c_str()) == DRIVE_REMOTE;
}

bool leadsAway(const std::wstring &path) {
    std::wstring p = path;
    for (int links = 0; links < 32; links++) {
        const std::wstring home = fullPath(g_modsDir) + L"\\";   // the mods folder itself may be anywhere
        const bool in = p.size() > home.size() && CompareStringOrdinal(p.c_str(), (int)home.size(), home.c_str(), (int)home.size(), TRUE) == CSTR_EQUAL;
        if (!in && elsewhere(p))
            return true;
        bool found = false;
        for (size_t i = in ? home.size() : 3; i < p.size() && !found; i++) {
            i = std::min(p.find(L'\\', i), p.size());
            std::wstring to = linkTo(p.substr(0, i));
            if (to.empty())
                continue;
            if (!_wcsnicmp(to.c_str(), L"\\??\\UNC\\", 8))
                return true;
            if (to.compare(0, 4, L"\\??\\") == 0)
                to = to.substr(4);
            else if (to.size() > 1 && to[0] == L'\\' && to[1] == L'\\')
                return true;
            else if (to[0] == L'\\')
                to = p.substr(0, 2) + to;
            else
                to = p.substr(0, p.find_last_of(L'\\', i - 1)) + L"\\" + to;
            if (to.compare(0, 7, L"Volume{") == 0)   // a drive of this PC without a letter
                return false;
            p = fullPath(to + p.substr(i));
            found = true;
        }
        if (!found)
            return false;
    }
    return true;   // links in a circle
}

// where an open file or folder really is, after all links
static std::wstring realPath(HANDLE h) {
    std::wstring r(1024, 0);
    DWORD n = GetFinalPathNameByHandleW(h, r.data(), (DWORD)r.size(), VOLUME_NAME_NT);
    if (n > r.size()) {
        r.resize(n);
        n = GetFinalPathNameByHandleW(h, r.data(), (DWORD)r.size(), VOLUME_NAME_NT);
    }
    r.resize(n < r.size() ? n : 0);
    return r;
}

static std::wstring realFolder(const std::wstring &p) {
    HANDLE h = CreateFileW(p.c_str(), FILE_READ_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, 0, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, 0);
    if (h == INVALID_HANDLE_VALUE)
        return L"";
    std::wstring r = realPath(h);
    CloseHandle(h);
    return r;
}

Trail::Trail(const std::wstring &top) : at{ realFolder(top) } {}

bool Trail::enter(const std::wstring &whole, bool link) {
    if (left <= 0)
        return false;
    left--;
    std::wstring r = link ? realFolder(whole) : at.back().empty() ? L"" : at.back() + whole.substr(whole.find_last_of(L'\\'));
    if (link && !r.empty())
        for (auto &x : at)
            if (CompareStringOrdinal(x.c_str(), -1, r.c_str(), -1, TRUE) == CSTR_EQUAL)
                return false;
    at.push_back(r);
    return true;
}

static bool inPlace(HANDLE h, const std::wstring &root, const std::wstring &rel) {
    HANDLE d = CreateFileW(root.c_str(), FILE_READ_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, 0, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, 0);
    if (d == INVALID_HANDLE_VALUE)
        return false;
    std::wstring at = realPath(d), is = realPath(h);
    CloseHandle(d);
    if (at.empty()) {   // an odd kind of drive, which can't say. Then no part of the way there may be a link
        for (size_t i = 0; i < rel.size(); i++) {
            i = std::min(rel.find(L'\\', i), rel.size());
            const DWORD a = GetFileAttributesW((root + L"\\" + rel.substr(0, i)).c_str());
            if (a == INVALID_FILE_ATTRIBUTES || (a & FILE_ATTRIBUTE_REPARSE_POINT))
                return false;
        }
        return true;
    }
    at += (at.back() == L'\\' ? L"" : L"\\") + rel;
    return CompareStringOrdinal(at.c_str(), -1, is.c_str(), -1, TRUE) == CSTR_EQUAL;
}

HANDLE makeOwn(const std::wstring &root, const std::wstring &rel, DWORD share) {
    HANDLE h = CreateFileW((root + L"\\" + rel).c_str(), GENERIC_WRITE | FILE_READ_ATTRIBUTES, share, 0, OPEN_ALWAYS, FILE_FLAG_OPEN_REPARSE_POINT, 0);
    if (h == INVALID_HANDLE_VALUE)
        return h;
    BY_HANDLE_FILE_INFORMATION i;
    bool ok = GetFileInformationByHandle(h, &i) && !(i.dwFileAttributes & (FILE_ATTRIBUTE_REPARSE_POINT | FILE_ATTRIBUTE_DIRECTORY)) && i.nNumberOfLinks <= 1 && inPlace(h, root, rel);
    DWORD why = ok ? 0 : ERROR_CANT_ACCESS_FILE;
    if (ok && !SetEndOfFile(h)) {   // only now is what was in it gone
        ok = false;
        why = GetLastError();
    }
    if (ok)
        return h;
    CloseHandle(h);
    SetLastError(why);
    return INVALID_HANDLE_VALUE;
}

void removeOwn(const std::wstring &root, const std::wstring &rel) {
    HANDLE h = CreateFileW((root + L"\\" + rel).c_str(), DELETE | FILE_READ_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, 0, OPEN_EXISTING,
                           FILE_FLAG_OPEN_REPARSE_POINT, 0);
    if (h == INVALID_HANDLE_VALUE)
        return;
    FILE_DISPOSITION_INFO gone = { TRUE };
    if (inPlace(h, root, rel))
        SetFileInformationByHandle(h, FileDispositionInfo, &gone, sizeof gone);
    CloseHandle(h);
}

u64 fileTime(const std::wstring &p) {
    WIN32_FILE_ATTRIBUTE_DATA d;
    return GetFileAttributesExW(p.c_str(), GetFileExInfoStandard, &d) ? (u64)d.ftLastWriteTime.dwHighDateTime << 32 | d.ftLastWriteTime.dwLowDateTime : 0;
}

u64 shaderHash(const void *p, size_t n) {
    u64 h = 0;
    for (auto *b = (const BYTE *)p, *e = b + n; b < e; b++) {
        h *= 0x100000001b3ull;
        h ^= *b;
    }
    return h;
}

UINT crc32c(UINT crc, const void *p, size_t n) {
    u64 c = (UINT)~crc;
    auto *b = (const BYTE *)p;
    for (; n >= 8; n -= 8, b += 8)
        c = _mm_crc32_u64(c, *(const u64 *)b);
    UINT d = (UINT)c;
    for (; n; n--)
        d = _mm_crc32_u8(d, *b++);
    return ~d;
}

UINT crc32cStream(UINT crc, const void *p, size_t n) {
    auto *b = (const BYTE *)p;
    alignas(16) BYTE t[4096];
    size_t head = std::min<size_t>((16 - ((size_t)b & 15)) & 15, n);
    crc = crc32c(crc, b, head);
    b += head;
    n -= head;
    while (n >= 64) {
        size_t k = std::min<size_t>(n & ~(size_t)63, sizeof t);
        for (size_t i = 0; i < k; i += 16)
            _mm_store_si128((__m128i *)(t + i), _mm_stream_load_si128((__m128i *)(b + i)));
        crc = crc32c(crc, t, k);
        b += k;
        n -= k;
    }
    return crc32c(crc, b, n);
}

// the same matrix trick zlib uses for joining checksums, with CRC32C's polynomial
static UINT times(const UINT *m, UINT v) {
    UINT s = 0;
    for (; v; v >>= 1, m++)
        if (v & 1)
            s ^= *m;
    return s;
}

static void square(UINT *o, const UINT *m) {
    for (int i = 0; i < 32; i++)
        o[i] = times(m, m[i]);
}

UINT crc32cJoin(UINT a, UINT b, u64 len) {
    if (!len)
        return a;
    UINT ev[32], od[32];
    od[0] = 0x82F63B78;
    for (int i = 1; i < 32; i++)
        od[i] = 1u << (i - 1);
    square(ev, od);
    square(od, ev);
    do {
        square(ev, od);
        if (len & 1)
            a = times(ev, a);
        len >>= 1;
        if (!len)
            break;
        square(od, ev);
        if (len & 1)
            a = times(od, a);
        len >>= 1;
    } while (len);
    return a ^ b;
}

HMODULE systemDll(const wchar_t *n) {
    wchar_t p[MAX_PATH];
    UINT k = GetSystemDirectoryW(p, MAX_PATH - 64);
    return k ? LoadLibraryW((std::wstring(p, k) + L"\\" + n).c_str()) : nullptr;
}
