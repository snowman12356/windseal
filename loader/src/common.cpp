// Windseal loader: shared helpers. GPL-3.0-or-later.
#include "common.h"
#include <intrin.h>
#include <stdarg.h>
#include <stdio.h>

std::wstring g_gameDir, g_modsDir;
bool g_debug;
std::atomic<bool> g_off;
static SRWLOCK g_logLock = SRWLOCK_INIT;

static void line(const char *s) {
    static HANDLE h = INVALID_HANDLE_VALUE;
    AcquireSRWLockExclusive(&g_logLock);
    if (h == INVALID_HANDLE_VALUE)
        h = CreateFileW((g_gameDir + L"\\windseal_loader.log").c_str(), GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, 0, CREATE_ALWAYS,
                        0, 0);
    if (h != INVALID_HANDLE_VALUE) {
        SYSTEMTIME t;
        GetLocalTime(&t);
        char b[1200];
        DWORD w;
        int n = sprintf_s(b, "[%02d:%02d:%02d.%03d] %s\r\n", t.wHour, t.wMinute, t.wSecond, t.wMilliseconds, s);
        WriteFile(h, b, n, &w, 0);
    }
    ReleaseSRWLockExclusive(&g_logLock);
}

void say(const char *f, ...) {
    char s[1100];
    va_list a;
    va_start(a, f);
    _vsnprintf_s(s, _TRUNCATE, f, a);
    va_end(a);
    line(s);
}

void sayOnce(const std::string &key, const char *f, ...) {
    static std::mutex m;
    static std::set<std::string> seen;
    {
        std::lock_guard<std::mutex> l(m);
        if (seen.size() > 2000 || !seen.insert(key).second)
            return;
    }
    char s[1100];
    va_list a;
    va_start(a, f);
    _vsnprintf_s(s, _TRUNCATE, f, a);
    va_end(a);
    line(s);
}

int fault(EXCEPTION_POINTERS *e) {
    if (!g_off.exchange(true))
        say("the loader made a mistake (%08lx at %p): mods are off until the game restarts", e->ExceptionRecord->ExceptionCode,
            e->ExceptionRecord->ExceptionAddress);
    return EXCEPTION_EXECUTE_HANDLER;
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

bool readFile(const std::wstring &path, std::vector<BYTE> &out) {
    HANDLE h = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, 0, OPEN_EXISTING, FILE_FLAG_SEQUENTIAL_SCAN, 0);
    if (h == INVALID_HANDLE_VALUE)
        return false;
    LARGE_INTEGER z;
    bool ok = GetFileSizeEx(h, &z) && z.QuadPart < (1ll << 30);
    DWORD got = 0;
    if (ok) {
        out.resize((size_t)z.QuadPart);
        ok = !z.QuadPart || (ReadFile(h, out.data(), (DWORD)z.QuadPart, &got, 0) && got == z.QuadPart);
    }
    CloseHandle(h);
    return ok;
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
