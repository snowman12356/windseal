// Windseal loader: shared helpers. GPL-3.0-or-later.
#pragma once
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>
#include <d3d12.h>
#include <dxgi1_6.h>
#include <atomic>
#include <functional>
#include <map>
#include <memory>
#include <mutex>
#include <set>
#include <string>
#include <unordered_map>
#include <vector>
typedef unsigned long long u64;

extern std::wstring g_gameDir, g_modsDir;   // no slash at the end
extern bool g_debug;
extern std::atomic<bool> g_off;   // something went wrong: the game runs on without mods
int fault(EXCEPTION_POINTERS *e);   // for __except: says what happened and where, and switches mods off
void say(const char *f, ...);
void sayOnce(const std::string &key, const char *f, ...);   // the same thing only once
void warn(const char *f, ...);   // something is wrong: these lines start with "! ", so that they are easy to find
void warnOnce(const std::string &key, const char *f, ...);
std::string masked(std::string s);   // say and warn do this by themselves: folders of this PC stay out of the log, since people send it along
void sayLast(const char *s);   // while the game closes: never waits for another thread
std::string errorText(HRESULT h);   // the number, and its name when it's one of the usual ones
bool works(const char *what, HRESULT h);   // false, and a line in the log, when it failed

struct Doing {   // what this thread is busy with, for the log if it goes wrong there. The texts have to outlive it
    const char *what, *name;
    UINT id;
    Doing *up;
    Doing(const char *what, const char *name = "", UINT id = 0);
    ~Doing();
};

std::string narrow(const std::wstring &w);
std::wstring widen(const std::string &s);
std::string lower(std::string s);
std::string trim(const std::string &s);
bool nextLine(const std::string &t, size_t &at, std::string &line);   // without the spaces around it; false after the last one
bool splitLine(const std::string &line, std::string &name, std::string &value);   // "name = value", the name in small letters; false without a =
std::string textOf(const std::vector<BYTE> &b);   // a text file in any format, as UTF-8
bool readFile(const std::wstring &path, std::vector<BYTE> &out);   // when false, GetLastError says why
HMODULE systemDll(const wchar_t *name);   // Windows' own, never a file of that name in the game folder
u64 fileTime(const std::wstring &path);   // 0 = not there

u64 shaderHash(const void *p, size_t n);   // 3DMigoto's: 64-bit FNV-1 that starts at 0
UINT crc32c(UINT crc, const void *p, size_t n);
UINT crc32cStream(UINT crc, const void *p, size_t n);   // for upload memory, which is slow to read the normal way
UINT crc32cJoin(UINT a, UINT b, u64 lenB);   // crc of A followed by B
