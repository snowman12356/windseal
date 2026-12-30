// For the test programs that draw: a device's queue and list, and a way to run what's in the list
#pragma once
#include "check.h"
#include <d3dcompiler.h>
#pragma comment(lib, "d3d12")
#pragma comment(lib, "dxgi")
#pragma comment(lib, "d3dcompiler")
#pragma comment(lib, "user32")
#pragma comment(lib, "ole32")
#pragma comment(lib, "dxguid")

static void broken(int line) {
    printf("BREAK line %d\n", line);
    fflush(stdout);
    ExitProcess(9);
}

#define CK(x)                                                                                                                                                  \
    if (FAILED(x))                                                                                                                                             \
        broken(__LINE__);

static ComPtr<ID3D12Device> d;
static ComPtr<ID3D12CommandQueue> q;
static ComPtr<ID3D12CommandAllocator> a;
static ComPtr<ID3D12GraphicsCommandList> l;
static ComPtr<ID3D12Fence> f;
static UINT64 fv;

static void makeQueue() {
    D3D12_COMMAND_QUEUE_DESC qd = {};
    CK(d->CreateCommandQueue(&qd, IID_PPV_ARGS(&q)));
    CK(d->CreateCommandAllocator(D3D12_COMMAND_LIST_TYPE_DIRECT, IID_PPV_ARGS(&a)));
    CK(d->CreateCommandList(0, D3D12_COMMAND_LIST_TYPE_DIRECT, a.Get(), 0, IID_PPV_ARGS(&l)));
    CK(d->CreateFence(0, D3D12_FENCE_FLAG_NONE, IID_PPV_ARGS(&f)));
}

static void run() {
    CK(l->Close());
    ID3D12CommandList *x = l.Get();
    q->ExecuteCommandLists(1, &x);
    q->Signal(f.Get(), ++fv);
    while (f->GetCompletedValue() < fv)
        Sleep(0);
    a->Reset();
    l->Reset(a.Get(), 0);
}
