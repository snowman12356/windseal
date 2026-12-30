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
void noMemory();   // Windows has none left: mods go off, and the game runs on for as long as it can
void recover(DWORD code);   // first thing in the block after it: without this, a thread that ran out of stack once ends the game without a word the next time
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
static const u64 TEXTMOST = 16u << 20;   // no .ini or shader is that long
bool readFile(const std::wstring &path, std::vector<BYTE> &out, u64 most = 1ull << 30);   // when false, GetLastError says why
std::wstring fullPath(const std::wstring &path);   // whole and tidy, without .. or the wrong kind of slash
// a file that a mod names, as a whole path. Empty when it isn't in the mods folder: a mod has no business anywhere else on this PC
std::wstring modFile(const std::wstring &dir, const std::wstring &name);
bool leadsAway(const std::wstring &path);   // a link somewhere in it goes to another computer. That one isn't asked anything
// The folders gone through on the way to this one, for looking through all of a folder. A link back to one of them would never end
struct Trail {
    std::vector<std::wstring> at;   // where each really is, empty when that can't be told
    int left = 50000;   // folders. No mods folder has that many, but links can make a few look like it
    Trail(const std::wstring &top);
    bool enter(const std::wstring &whole, bool link);   // false: not to be looked into. Else leave has to follow
    void leave() { at.pop_back(); }
};
// The game may run with more rights than the program that can write in these folders. So a file is only written, or deleted, when it really is
// where it seems to be: not a link, and not in a folder that leads somewhere else. rel: the file, seen from root
HANDLE makeOwn(const std::wstring &root, const std::wstring &rel, DWORD share = 0);   // empty, to write in; when it fails, GetLastError says why
void removeOwn(const std::wstring &root, const std::wstring &rel);
HMODULE systemDll(const wchar_t *name);   // Windows' own, never a file of that name in the game folder
u64 fileTime(const std::wstring &path);   // 0 = not there

u64 shaderHash(const void *p, size_t n);   // 3DMigoto's: 64-bit FNV-1 that starts at 0
UINT crc32c(UINT crc, const void *p, size_t n);
UINT crc32cStream(UINT crc, const void *p, size_t n);   // for upload memory, which is slow to read the normal way
UINT crc32cJoin(UINT a, UINT b, u64 lenB);   // crc of A followed by B
