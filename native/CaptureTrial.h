#pragma once
#include "Capture.h"
#include <psapi.h>
#pragma comment(lib, "psapi.lib")

// Single-threaded simulated FilterRecord. Reuse and poison one padded plane each call.
static int width = 641, height = 479, calls, fault, progressRows;
static FilterRecord* current;
static BYTE tile[256 * 259], profile[65536];
static int profileSize, locks;
static BYTE* photo;
static int16 failure;
static int expectedRequests() { return ((width+255)/256)*((height+255)/256)*3; }

static BYTE sample(int x, int y, int c)
{
    return photo ? photo[(y * width + x) * 3 + c] : BYTE(13*x + 47*y + 61*c);
}

static int32 MACPASCAL profileLength(Handle) { return profileSize; }
static Ptr MACPASCAL lockProfile(Handle, Boolean) { ++locks; return reinterpret_cast<Ptr>(profile); }
static void MACPASCAL unlockProfile(Handle) { --locks; }
static void MACPASCAL progress(int32 done, int32 total)
{
    assert(total == height && done > progressRows && done <= total);
    progressRows = done;
}

static OSErr MACPASCAL advance()
{
    FilterRecord& r = *current;
    const BigDocumentStruct& big = *r.bigDocumentData;
    VRect empty = {};
    assert(big.PluginUsing32BitCoordinates && !memcmp(&big.outRect32, &empty, sizeof(empty)));
    assert(!memcmp(&big.maskRect32, &empty, sizeof(empty)) && !locks);
    int across = (width+255)/256;
    int x = calls/3%across*256, y = calls/3/across*256, c = calls%3;
    assert(r.inLoPlane == c && r.inHiPlane == c);
    const VRect& rect = big.inRect32;
    assert(rect.top == y && rect.left == x && rect.right == min(width,x+256) && rect.bottom == min(height,y+256));
    ++calls;
    if (calls == 5 && failure) return failure;
    memset(tile, 0xCD, sizeof(tile));
    for (int j = y; j < rect.bottom; ++j)
        for (int i = x; i < rect.right; ++i)
            tile[(j-y)*259+i-x] = sample(i,j,c);
    r.inData = fault == 1 ? NULL : tile;
    r.inRowBytes = fault == 2 ? 1 : 259;
    r.inColumnBytes = fault == 3 ? 2 : 1;
    return noErr;
}

static Boolean MACPASCAL captureAbort() { return calls == 4; }

static void prepare(FilterRecord& r, BigDocumentStruct& big)
{
    static ReadImageDocumentDesc doc;
    static HandleProcs handles = {};
    current = &r;
    calls = fault = progressRows = 0;
    failure = 0;
    doc.minVersion = 0;
    doc.maxVersion = 3;
    doc.layerCount = 1;
    doc.compositeChannelCount = 3;
    r.documentInfo = &doc;
    r.bigDocumentData = &big;
    big.imageSize32.h = big.filterRect32.right = width;
    big.imageSize32.v = big.filterRect32.bottom = height;
    r.depth = 8;
    r.planes = 3;
    r.imageMode = plugInModeRGBColor;
    r.filterCase = filterCaseFlatImageNoSelection;
    r.advanceState = advance;
    r.progressProc = progress;
    r.canUseICCProfiles = true;
    r.iCCprofileSize = profileSize;
    r.iCCprofileData = profileSize ? reinterpret_cast<Handle>(profile) : NULL;
    handles.numHandleProcs = 6;
    handles.getSizeProc = profileLength;
    handles.lockProc = lockProfile;
    handles.unlockProc = unlockProfile;
    r.handleProcs = &handles;
}

static void captureTests(Entry entry)
{
    for (int i = 0; i <= 15; ++i)
    {
        FilterRecord r = {};
        BigDocumentStruct big = {};
        prepare(r, big);
        Capture capture = {};
        const wchar_t* reason;
        if (!i)
        {
            assert(capture.read(r,reason) == noErr && calls == expectedRequests() && !locks);
            assert(capture.info.stride == DWORD(3*width) && capture.info.length == DWORD(3*width*height));
            const BYTE* pixels = static_cast<const BYTE*>(MapViewOfFile(capture.mapping,FILE_MAP_READ,0,0,0));
            assert(pixels);
            for (int y = 0; y < height; ++y)
                for (int x = 0; x < width; ++x)
                    for (int c = 0; c < 3; ++c)
                        assert(pixels[(y*width+x)*3+c] == sample(x,y,c));
            assert(!memcmp(pixels+capture.info.length,profile,profileSize));
            UnmapViewOfFile(pixels);
            if (photo) break;
            continue;
        }
        if (i <= 6)
        {
            if (i <= 3) fault = i;
            if (i == 4) failure = memFullErr;
            if (i == 5) failure = userCanceledErr;
            if (i == 6) r.abortProc = captureAbort;
            int16 result = noErr;
            entry(filterSelectorStart, &r, NULL, &result);
            assert(result == (i <= 3 ? filterBadParameters : i == 4 ? memFullErr : userCanceledErr));
            assert(calls == (i <= 3 ? 1 : i == 6 ? 4 : 5));
            assert(!big.inRect32.right && !big.outRect32.right);
            continue;
        }
        switch (i)
        {
        case 7: r.depth = 16; break;
        case 8: r.haveMask = true; break;
        case 9: r.documentInfo->layerCount = 2; break;
        case 10: r.documentInfo = NULL; break;
        case 11: r.inTransparencyMask = 1; break;
        case 12: big.imageSize32.h = big.filterRect32.right = 2147483647; break;
        case 13: r.iCCprofileSize = -1; break;
        case 14: r.filterCase = filterCaseFlatImageWithSelection; break;
        case 15: r.planes = 4; break;
        }
        assert(capture.read(r,reason) != noErr && !calls);
    }
    puts("PASS native RGB samples, layout and profile checks.");
}

static void readPhoto(wchar_t** argv)
{
    width = _wtoi(argv[2]);
    height = _wtoi(argv[3]);
    assert(width > 0 && width <= 40000 && height > 0 && height <= 10000 && UINT64(width)*height <= 50000000);
    size_t size = width*height*3;
    FILE* file = NULL;
    assert(!_wfopen_s(&file,argv[4],L"rb"));
    photo = static_cast<BYTE*>(malloc(size));
    assert(photo && fread(photo,1,size,file) == size);
    profileSize = int(fread(profile,1,sizeof(profile),file));
    assert(feof(file));
    fclose(file);
}
