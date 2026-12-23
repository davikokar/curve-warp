#pragma once
#include "Capture.h"

// CW03. One immutable diagnostic revision per invocation, packed RGB8 only.
struct Target
{
    GUID session;
    HANDLE childView;
    DWORD width, height, stride, length, revision, bits;
};
static_assert(sizeof(Target)==48, "CW03 target size");

struct Output
{
    Target target;
    HANDLE mapping;
    bool interrupted;
    ~Output() { if (mapping) CloseHandle(mapping); }
    bool send(HANDLE process, HANDLE pipe, const CaptureInfo& info, int width, int height);
    int16 publish(FilterRecord& r, HANDLE input, BYTE mode);
};
