// What the loader's test programs share. Include it after the loader's own files
#pragma once
#include <stdio.h>
static int bad;

static void check(const std::string &what, bool ok, const std::string &extra = "") {
    printf("%s %s%s\n", ok ? "ok   " : "BREAK", what.c_str(), extra.empty() ? "" : ("  [" + extra + "]").c_str());
    bad += !ok;
}

static void put(const std::wstring &file, const std::string &text) {
    FILE *f;
    if (!_wfopen_s(&f, file.c_str(), L"wb")) {
        fwrite(text.data(), 1, text.size(), f);
        fclose(f);
    }
}

static std::string text(const std::wstring &file) {
    std::vector<BYTE> b;
    readFile(file, b);
    return std::string(b.begin(), b.end());
}

[[noreturn]] static void finish() {
    printf(bad ? "== %d BROKEN\n" : "== all fine\n", bad);
    fflush(stdout);
    ExitProcess(bad);
}
