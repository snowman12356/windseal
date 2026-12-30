// Windseal loader: follows the game's DirectX 12 calls and draws mods. GPL-3.0-or-later.
#pragma once
#include "gpu.h"
void installDevice(ID3D12Device *d);   // hooks, once, on the first device
void installFactory();   // hooks swap chains
void reloadMods();   // at the next frame
bool hookAt(void *target, void *mine, void **orig, const char *name);   // counts from applyHooks on
bool applyHooks(const char *of);
void watch();   // writes down how it's going, from a thread of its own
