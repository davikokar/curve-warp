#pragma once
#include "Transfer.h"

bool captureDigest(const BYTE* data, DWORD size, BYTE* digest);

#ifdef RGB16_APPLY
struct CaptureBudget
{
    UINT64 physical, commit;
    explicit CaptureBudget(UINT64 size)
    {
        // CW05 closes the input mapping before rendering touches the output.
        // Both page-file mappings and the managed copy can still overlap in commit.
        physical = 2 * size + 128ULL * 1024 * 1024;
        commit = physical + size;
    }
    bool fits(const MEMORYSTATUSEX& memory) const
    {
        return physical <= memory.ullAvailPhys && commit <= memory.ullAvailPageFile;
    }
};
#endif

// CW06 uses the filter rectangle in host coordinates, packed locally from (0,0).
int captureChannels(const FilterRecord& r);
bool validTarget(const FilterRecord& r, const wchar_t** reason = NULL);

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
#ifdef RGB16_APPLY
    wchar_t memoryMessage[256];
#endif
    ~Capture() { release(); }
    void release() { if (mapping) CloseHandle(mapping); mapping = NULL; }
    int16 read(FilterRecord& r, const wchar_t*& reason);
    bool send(HANDLE process, HANDLE pipe);
};
