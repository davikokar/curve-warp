#pragma once
#include "Capture.h"

// CW03 uses revision 1. CW04 numbers frozen Apply attempts within one session.
struct Target
{
    GUID session;
    HANDLE childView;
    DWORD width, height, stride, length, revision, bits;
};
static_assert(sizeof(Target)==48, "CW03 target size");

#ifdef LAYER_ROLLBACK
int16 interruptLayer(FilterRecord& r, bool cancel, int& completed, int& total);
#endif

struct Output
{
    Target target;
    HANDLE mapping;
#ifdef RGB_APPLY
    BYTE digest[32];
#else
    bool interrupted;
#endif
    ~Output() { if (mapping) CloseHandle(mapping); }
    bool send(HANDLE process, HANDLE pipe, const CaptureInfo& info, int width, int height);
    int16 publish(FilterRecord& r, HANDLE input, BYTE mode);
};
