#define _WIN32_WINNT 0x0601
#include "Capture.h"
#ifdef ACTIVE_LAYER
#include "PIProperties.h"
#endif
#include <bcrypt.h>
#include <stdio.h>

int captureChannels(const FilterRecord& r)
{
#ifdef ACTIVE_LAYER
    if (r.filterCase == filterCaseEditableTransparencyNoSelection) return 4;
#else
    (void)r;
#endif
    return 3;
}

#ifdef ACTIVE_LAYER

// CS6 may advertise editable RGBA even when Lock Transparent Pixels is set.
// Only query raster layers. Backgrounds have inherent transparency/position locks.
static bool editablePixels(const FilterRecord& r, const wchar_t** reason)
{
    const PropertyProcs* props = r.propertyProcs;
    intptr_t locks = -1;
    if (!props || props->propertyProcsVersion < kCurrentPropertyProcsVersion ||
        props->numPropertyProcs < 1 || !props->getPropertyProc ||
        props->getPropertyProc('8BIM', propTargetLayerLock, 0, &locks, NULL) != noErr ||
        locks < 0)
    {
        if (reason) *reason = L"Photoshop could not confirm the active layer's lock settings. Curve Warp cannot edit this layer safely.";
        return false;
    }
    if (locks & (propTargetLayerLockTransparency | propTargetLayerLockComposite))
    {
        if (reason) *reason = L"Unlock transparent pixels and image pixels on the active layer before using Curve Warp.";
        return false;
    }
    return true;
}
#endif

bool validTarget(const FilterRecord& r, const wchar_t** reason)
{
    const ReadImageDocumentDesc* d = r.documentInfo;
    if (!d || d->minVersion > 3 || d->maxVersion < 3 || d->layerCount < 0 ||
        d->compositeChannelCount != 3 || d->alphaChannelCount || d->alphaChannels ||
        d->targetLayerMask || d->selection || (d->maxVersion >= 4 && d->targetSmartFilterMask) ||
        r.inLayerMasks || r.inInvertedLayerMasks) return false;
#ifdef ACTIVE_LAYER
    if (r.outLayerMasks || r.outInvertedLayerMasks) return false;
    if (captureChannels(r)==4)
    {
        const BigDocumentStruct* big = r.bigDocumentData;
        if (!big || !r.advanceState || r.haveMask || r.isFloating || d->layerCount < 1 ||
            (r.planes!=3 && r.planes!=4) || r.inLayerPlanes!=3 || r.outLayerPlanes!=3 ||
            r.inTransparencyMask!=1 || r.outTransparencyMask!=1 ||
            r.inNonLayerPlanes || r.outNonLayerPlanes) return false;
        const VRect& box = big->filterRect32;
        return box.left>=0 && box.top>=0 && box.right>box.left && box.bottom>box.top &&
            box.right<=big->imageSize32.h && box.bottom<=big->imageSize32.v &&
            ((r.imageMode==plugInModeRGBColor && (r.depth==8 || r.depth==16)) ||
             (r.imageMode==plugInModeRGB48 && r.depth==16)) && editablePixels(r, reason);
    }
    if (r.outTransparencyMask) return false;
#else
    (void)reason;
    if (d->layerCount > 1) return false;
#endif
    return canTransfer(r) && !r.inTransparencyMask && !d->targetTransparency;
}

static bool copyProfile(const FilterRecord& r, BYTE* dst, DWORD length)
{
    if (!length) return true;
    HandleProcs* h = r.handleProcs;
    if (!h || h->numHandleProcs < 6 || !h->getSizeProc || !h->lockProc || !h->unlockProc ||
        h->getSizeProc(r.iCCprofileData) != int32(length)) return false;
    Ptr src = h->lockProc(r.iCCprofileData, false);
    if (!src) return false;
    memcpy(dst, src, length);
    h->unlockProc(r.iCCprofileData);
    return true;
}

static int16 tiles(FilterRecord& r, BYTE* dst, int width, int height)
{
    const int bytes = r.depth/8, channels = captureChannels(r);
    const VRect bounds = r.bigDocumentData->filterRect32;
    BigDocumentStruct& big = *r.bigDocumentData;
    big.PluginUsing32BitCoordinates = 1;
    const VRect empty = {};
    big.maskRect32 = big.outRect32 = empty;
    r.wantLayout = piLayoutTraditional;
    for (int y = 0; y < height; y += 256)
    {
        int rows = min(256, height - y);
        for (int x = 0; x < width; x += 256)
        {
            int cols = min(256, width - x);
            const VRect rect = { bounds.top+y, bounds.left+x, bounds.top+y+rows, bounds.left+x+cols };
            for (int16 c = 0; c < channels; ++c)
            {
                if (r.abortProc && r.abortProc()) return userCanceledErr;
                big.inRect32 = rect;
                r.inLoPlane = r.inHiPlane = c;
                int16 result = r.advanceState();
                if (result) return result;
                if (!r.inData || r.inRowBytes < cols*bytes || (r.inColumnBytes && r.inColumnBytes != bytes) ||
                    r.inLoPlane != c || r.inHiPlane != c ||
                    memcmp(&big.inRect32, &rect, sizeof(rect))) return filterBadParameters;
                for (int row = 0; row < rows; ++row)
                {
                    const BYTE* source = static_cast<const BYTE*>(r.inData) + size_t(row) * r.inRowBytes;
                    BYTE* target = dst + ((size_t(y + row) * width + x) * channels + c)*bytes;
                    if (bytes == 1)
                        for (int i = 0; i < cols; ++i) target[i * channels] = source[i];
                    else for (int i = 0; i < cols; ++i)
                    {
                        uint16 value;
                        memcpy(&value, source + 2*i, 2);
                        if (value > 32768) return filterBadParameters;
                        memcpy(target + 2*channels*i, &value, 2);
                    }
                }
            }
        }
        if (r.progressProc) r.progressProc(y + rows, height);
    }
    return r.abortProc && r.abortProc() ? userCanceledErr : noErr;
}

bool captureDigest(const BYTE* data, DWORD size, BYTE* digest)
{
    BCRYPT_ALG_HANDLE algorithm = NULL;
    BCRYPT_HASH_HANDLE hash = NULL;
    bool ok = BCryptOpenAlgorithmProvider(&algorithm, BCRYPT_SHA256_ALGORITHM, NULL, 0) >= 0 &&
        BCryptCreateHash(algorithm, &hash, NULL, 0, NULL, 0, 0) >= 0 &&
        BCryptHashData(hash, const_cast<BYTE*>(data), size, 0) >= 0 && BCryptFinishHash(hash, digest, 32, 0) >= 0;
    if (hash) BCryptDestroyHash(hash);
    if (algorithm) BCryptCloseAlgorithmProvider(algorithm, 0);
    return ok;
}

int16 Capture::read(FilterRecord& r, const wchar_t*& reason)
{
#ifdef ACTIVE_LAYER
    reason = L"Select an RGB background or an editable raster layer with all RGB channels. Remove selections, masks and extra channels and unlock transparency.";
#else
    reason = L"Use a full RGB background with all three channels selected and no selection.";
    if (!canTransfer(r)) return filterBadMode;
#endif
#ifndef RGB16_APPLY
    if (r.depth != 8) return filterBadMode;
#endif
    const int pixelBytes = captureChannels(r) * (r.depth/8);
#ifndef ACTIVE_LAYER
    reason = L"Photoshop did not supply compatible document information. Cannot verify layers and channels.";
    if (!r.documentInfo || r.documentInfo->minVersion > 3 || r.documentInfo->maxVersion < 3)
        return filterBadMode;
    reason = L"Use one flat RGB background without selections, masks, transparency or additional channels.";
#endif
    if (!validTarget(r, &reason)) return filterBadMode;
    const VRect box = r.bigDocumentData->filterRect32;
    int width = box.right-box.left, height = box.bottom-box.top;
    reason = L"Image exceeds the RGB inspection limits (300,000 per side, 512 MiB packed).";
    if (width > 300000 || height > 300000 || UINT64(width) * height * pixelBytes > 512u * 1024 * 1024)
        return filterBadParameters;
    info.stride = width * pixelBytes;
    info.length = info.stride * height;
    reason = L"Cannot read the document ICC profile safely.";
    if (r.canUseICCProfiles)
    {
        if (r.iCCprofileSize < 0 || r.iCCprofileSize > 16 * 1024 * 1024 ||
            !!r.iCCprofileSize != !!r.iCCprofileData) return filterBadParameters;
        info.profile = r.iCCprofileSize;
    }
    DWORD size = info.length + info.profile;
    MEMORYSTATUSEX memory = { sizeof(memory) };
    reason = L"Cannot check available memory for RGB capture.";
    if (!GlobalMemoryStatusEx(&memory)) return memFullErr;
#ifdef RGB16_APPLY
    const CaptureBudget budget(size);
    if (!budget.fits(memory))
    {
        const UINT64 mib = 1024 * 1024;
        swprintf_s(memoryMessage, L"Insufficient memory to open Curve Warp.\n"
            L"Available RAM: %I64u MiB (need %I64u MiB).\n"
            L"Available commit: %I64u MiB (need %I64u MiB).\n"
            L"Close other images or applications, then try again.",
            memory.ullAvailPhys/mib, (budget.physical+mib-1)/mib,
            memory.ullAvailPageFile/mib, (budget.commit+mib-1)/mib);
        reason = memoryMessage;
        return memFullErr;
    }
#else
    reason = L"Insufficient memory for RGB capture and inspection.";
#ifdef RGB_OUTPUT
    const UINT64 copies = 3; // Original, managed capture and diagnostic output.
#else
    const UINT64 copies = 2;
#endif
    if (copies * size + 128ULL * 1024 * 1024 > min(memory.ullAvailPhys, memory.ullAvailPageFile))
        return memFullErr;
#endif
    if (r.abortProc && r.abortProc()) return userCanceledErr;
    reason = L"Cannot allocate the RGB capture. Close other images or applications and try again.";
    mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0, size, NULL);
    if (!mapping) return memFullErr;
    BYTE* view = static_cast<BYTE*>(MapViewOfFile(mapping, FILE_MAP_WRITE, 0, 0, size));
    if (!view) return memFullErr;
    int16 result = filterBadParameters;
    reason = L"Cannot copy the document ICC profile.";
    if (copyProfile(r, view + info.length, info.profile))
    {
        reason = NULL; // Preserve callback errors for Photoshop.
        result = tiles(r, view, width, height);
        const VRect empty = {};
        r.bigDocumentData->inRect32 = empty;
        if (!result && !captureDigest(view, size, info.digest))
        {
            reason = L"Cannot verify the captured RGB data.";
            result = filterBadParameters;
        }
    }
    UnmapViewOfFile(view);
    return result;
}

bool Capture::send(HANDLE process, HANDLE pipe)
{
    if (!DuplicateHandle(GetCurrentProcess(), mapping, process, &info.view,
                         FILE_MAP_READ, FALSE, 0)) return false;
#if !defined(RGB_OUTPUT) || defined(RGB_APPLY)
    release();
#endif
    DWORD sent;
    return WriteFile(pipe, &info, sizeof(info), &sent, NULL) && sent == sizeof(info);
}
