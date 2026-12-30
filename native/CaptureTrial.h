#pragma once
#include "Capture.h"
#ifdef ACTIVE_LAYER
#include "PIProperties.h"
#endif
#include <psapi.h>
#pragma comment(lib, "psapi.lib")

// Single-threaded simulated FilterRecord. Reuse and poison one padded plane each call.
static int width = 641, height = 479, calls, captureFault, progressRows;
static FilterRecord* current;
static int bytes = 1, channels = 3;
static int leftOffset() { return channels==4 ? 17 : 0; }
static int topOffset() { return channels==4 ? 31 : 0; }
static VRect localRect(VRect box)
{
    box.left-=leftOffset(); box.right-=leftOffset();
    box.top-=topOffset(); box.bottom-=topOffset();
    return box;
}
static BYTE tile[256 * 259 * 2], profile[65536];
static int profileSize, locks;
static BYTE* photo;
static int16 failure;
static int expectedRequests() { return ((width+255)/256)*((height+255)/256)*channels; }

static BYTE sample(int x, int y, int c)
{
    return photo ? photo[(y * width + x) * channels + c] : BYTE(13*x + 47*y + 61*c);
}

static uint16 wordSample(int x, int y, int c)
{
    uint16 v;
    if (!photo) return uint16((x*257+y*997+c*16384)%32769);
    memcpy(&v,photo+((y*width+x)*channels+c)*2,2);
    return v;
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
    int x = calls/channels%across*256, y = calls/channels/across*256, c = calls%channels;
    assert(r.inLoPlane == c && r.inHiPlane == c);
    const VRect rect = localRect(big.inRect32);
    assert(rect.top == y && rect.left == x && rect.right == min(width,x+256) && rect.bottom == min(height,y+256));
    ++calls;
    if (calls == 5 && failure) return failure;
    memset(tile, 0xCD, sizeof(tile));
    for (int j = y; j < rect.bottom; ++j)
        for (int i = x; i < rect.right; ++i)
            if (bytes==1) tile[(j-y)*259+i-x] = sample(i,j,c);
            else
            {
                uint16 v = captureFault==4 ? 32769 : wordSample(i,j,c);
                memcpy(tile+2*((j-y)*259+i-x),&v,2);
            }
    r.inData = captureFault == 1 ? NULL : tile;
    r.inRowBytes = captureFault == 2 ? 1 : 259*bytes;
    r.inColumnBytes = captureFault == 3 ? 7 : bytes;
    return noErr;
}

static Boolean MACPASCAL captureAbort() { return calls == 4; }

#ifdef ACTIVE_LAYER
static intptr_t layerLocks;
static int lockReads;
static bool failLockRead, omitLockValue;

static OSErr MACPASCAL readLocks(PIType signature, PIType key, int32 index,
                                intptr_t* value, Handle* complexValue)
{
    assert(signature=='8BIM' && key==propTargetLayerLock && !index && value && !complexValue);
    ++lockReads;
    if (failLockRead) return paramErr;
    if (!omitLockValue) *value=layerLocks;
    return noErr;
}
#endif

static void prepare(FilterRecord& r, BigDocumentStruct& big)
{
    static ReadImageDocumentDesc doc;
    static HandleProcs handles = {};
    current = &r;
    calls = captureFault = progressRows = 0;
    failure = 0;
    doc = ReadImageDocumentDesc();
    doc.minVersion = 0;
    doc.maxVersion = 3;
    doc.layerCount = 1;
    doc.compositeChannelCount = 3;
    r.documentInfo = &doc;
    r.bigDocumentData = &big;
    big.imageSize32.h = big.filterRect32.right = width;
    big.imageSize32.v = big.filterRect32.bottom = height;
    r.depth = 8*bytes;
    r.planes = 3;
    r.imageMode = bytes==1 ? plugInModeRGBColor : plugInModeRGB48;
    r.filterCase = filterCaseFlatImageNoSelection;
#ifdef ACTIVE_LAYER
    static PropertyProcs properties = {};
    properties.propertyProcsVersion=kCurrentPropertyProcsVersion;
    properties.numPropertyProcs=kCurrentPropertyProcsCount;
    properties.getPropertyProc=readLocks;
    r.propertyProcs=&properties;
    layerLocks=lockReads=0;
    failLockRead=omitLockValue=false;
    if (channels==4)
    {
        doc.layerCount=3;
        r.planes=4;
        r.filterCase=filterCaseEditableTransparencyNoSelection;
        r.inLayerPlanes=r.outLayerPlanes=3;
        r.inTransparencyMask=r.outTransparencyMask=1;
        big.filterRect32.left=leftOffset();
        big.filterRect32.top=topOffset();
        big.filterRect32.right+=leftOffset();
        big.filterRect32.bottom+=topOffset();
        big.imageSize32.h+=64;
        big.imageSize32.v+=80;
    }
#endif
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

static inline void captureTests(Entry entry)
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
            assert(capture.info.stride == DWORD(channels*width*bytes) && capture.info.length == DWORD(channels*width*height*bytes));
            const BYTE* pixels = static_cast<const BYTE*>(MapViewOfFile(capture.mapping,FILE_MAP_READ,0,0,0));
            assert(pixels);
            for (int y = 0; y < height; ++y)
                for (int x = 0; x < width; ++x)
                    for (int c = 0; c < channels; ++c)
                        if (bytes==1) { assert(pixels[(y*width+x)*channels+c] == sample(x,y,c)); }
                        else { assert(reinterpret_cast<const uint16*>(pixels)[(y*width+x)*channels+c]==wordSample(x,y,c)); }
            assert(!memcmp(pixels+capture.info.length,profile,profileSize));
            UnmapViewOfFile(pixels);
            if (photo) break;
            continue;
        }
        if (i <= 6)
        {
            if (i <= 3) captureFault = i;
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
        case 7: r.depth = 32; break;
        case 8: r.haveMask = true; break;
        case 9:
#ifdef ACTIVE_LAYER
            r.documentInfo->alphaChannelCount = 1;
#else
            r.documentInfo->layerCount = 2;
#endif
            break;
        case 10: r.documentInfo = NULL; break;
        case 11: ++r.inTransparencyMask; break;
        case 12: big.imageSize32.h = big.filterRect32.right = 2147483647; break;
        case 13: r.iCCprofileSize = -1; break;
        case 14: r.filterCase = filterCaseFlatImageWithSelection; break;
        case 15: r.planes = 1; break;
        }
        assert(capture.read(r,reason) != noErr && !calls);
    }
    if (bytes==2)
    {
        FilterRecord r = {};
        BigDocumentStruct big = {};
        prepare(r,big);
        captureFault=4;
        Capture capture = {};
        const wchar_t* reason;
        assert(capture.read(r,reason)==filterBadParameters && calls==1);
    }
    puts("PASS native RGB samples, layout and profile checks.");
}

#ifdef ACTIVE_LAYER
static inline void layerFailures()
{
    // CS6 can offer four editable planes while Lock Transparent Pixels is set.
    for (int i=0;i<9;++i)
    {
        FilterRecord r = {};
        BigDocumentStruct big = {};
        prepare(r,big);
        switch (i)
        {
        case 0: layerLocks=propTargetLayerLockTransparency; break;
        case 1: layerLocks=propTargetLayerLockComposite; break;
        case 2: layerLocks=propTargetLayerLockTransparency | propTargetLayerLockPosition; break;
        case 3: r.propertyProcs=NULL; break;
        case 4: r.propertyProcs->propertyProcsVersion=0; break;
        case 5: r.propertyProcs->numPropertyProcs=0; break;
        case 6: r.propertyProcs->getPropertyProc=NULL; break;
        case 7: failLockRead=true; break;
        case 8: omitLockValue=true; break;
        }
        Capture capture = {};
        const wchar_t* reason=NULL;
        assert(capture.read(r,reason)==filterBadMode && !calls && !capture.mapping && reason);
        assert(lockReads==((i>=3 && i<=6) ? 0 : 1));
        prepare(r,big);
        layerLocks=propTargetLayerLockPosition;
        assert(validTarget(r) && lockReads==1);
    }
    puts("PASS editable RGBA lock rejection, unavailable property and position-only retry.");
    for (int i=0;i<14;i++)
    {
        FilterRecord r = {};
        BigDocumentStruct big = {};
        prepare(r,big);
        ReadChannelDesc mask;
        switch (i)
        {
        case 0: r.filterCase=filterCaseProtectedTransparencyNoSelection; break;
        case 1: r.filterCase=filterCaseEditableTransparencyWithSelection; break;
        case 2: r.inLayerPlanes=2; break;
        case 3: r.outLayerPlanes=2; break;
        case 4: r.inTransparencyMask=0; break;
        case 5: r.outTransparencyMask=0; break;
        case 6: r.outNonLayerPlanes=1; break;
        case 7: r.documentInfo->targetLayerMask=&mask; break;
        case 8: r.documentInfo->selection=&mask; break;
        case 9: r.outLayerMasks=1; break;
        case 10: big.filterRect32.left=-1; break;
        case 11: big.filterRect32.bottom=big.imageSize32.v+1; break;
        case 12: big.filterRect32.right=big.filterRect32.left; break;
        case 13: r.documentInfo->maxVersion=4; r.documentInfo->targetSmartFilterMask=&mask; break;
        }
        Capture capture = {};
        const wchar_t* reason;
        assert(capture.read(r,reason)==filterBadMode && !calls && !capture.mapping);
    }
    channels=3;
    FilterRecord r = {};
    BigDocumentStruct big = {};
    prepare(r,big);
    r.documentInfo->layerCount=3;
    layerLocks=propTargetLayerLockTransparency | propTargetLayerLockPosition;
    assert(validTarget(r) && !lockReads);
    channels=4;
    puts("PASS layered Background and unsupported layer, channel, mask and bounds checks.");
}
#endif

static inline void readPhoto(wchar_t** argv)
{
    width = _wtoi(argv[2]);
    height = _wtoi(argv[3]);
    assert(width > 0 && width <= 40000 && height > 0 && height <= 10000 && UINT64(width)*height <= 50000000);
    size_t size = width*height*channels*bytes;
    FILE* file = NULL;
    assert(!_wfopen_s(&file,argv[4],L"rb"));
    photo = static_cast<BYTE*>(malloc(size));
    assert(photo && fread(photo,1,size,file) == size);
    profileSize = int(fread(profile,1,sizeof(profile),file));
    assert(feof(file));
    fclose(file);
}
