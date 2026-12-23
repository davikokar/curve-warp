#pragma once
#include "Transfer.h"

bool captureDigest(const BYTE* data, DWORD size, BYTE* digest);

// CW02 extension. Only the duplicated, read-only child handle crosses the pipe.
struct CaptureInfo
{
    HANDLE view;
    DWORD stride, length, profile, reserved;
    BYTE digest[32];
};
static_assert(sizeof(CaptureInfo) == 56, "CW02 descriptor size");

struct Capture
{
    HANDLE mapping;
    CaptureInfo info;
    ~Capture() { release(); }
    void release() { if (mapping) CloseHandle(mapping); mapping = NULL; }
    int16 read(FilterRecord& r, const wchar_t*& reason);
    bool send(HANDLE process, HANDLE pipe);
};
