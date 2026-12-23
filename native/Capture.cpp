#define _WIN32_WINNT 0x0601
#include "Capture.h"
#include <bcrypt.h>

// Only the flat background case is covered. Version 3 document information
// is needed to distinguish a background in a multilayer document.
static bool supported(const FilterRecord& r)
{
    const ReadImageDocumentDesc* d = r.documentInfo;
    return !r.inTransparencyMask && !r.inLayerMasks && !r.inInvertedLayerMasks &&
        d->layerCount >= 0 && d->layerCount <= 1 && d->compositeChannelCount == 3 &&
        !d->alphaChannelCount && !d->alphaChannels && !d->targetTransparency &&
        !d->targetLayerMask && !d->selection && !(d->maxVersion >= 4 && d->targetSmartFilterMask);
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
            const VRect rect = { y, x, y + rows, x + cols };
            for (int16 c = 0; c < 3; ++c)
            {
                if (r.abortProc && r.abortProc()) return userCanceledErr;
                big.inRect32 = rect;
                r.inLoPlane = r.inHiPlane = c;
                int16 result = r.advanceState();
                if (result) return result;
                if (!r.inData || r.inRowBytes < cols || (r.inColumnBytes && r.inColumnBytes != 1) ||
                    memcmp(&big.inRect32, &rect, sizeof(rect))) return filterBadParameters;
                for (int row = 0; row < rows; ++row)
                {
                    const BYTE* source = static_cast<const BYTE*>(r.inData) + size_t(row) * r.inRowBytes;
                    BYTE* target = dst + (size_t(y + row) * width + x) * 3 + c;
                    for (int i = 0; i < cols; ++i) target[i * 3] = source[i];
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
    reason = L"Use a full RGB8 background with all three channels selected and no selection.";
    if (!canTransfer(r) || r.depth != 8) return filterBadMode;
    reason = L"Photoshop did not supply compatible document information. Cannot verify layers and channels.";
    if (!r.documentInfo || r.documentInfo->minVersion > 3 || r.documentInfo->maxVersion < 3)
        return filterBadMode;
    reason = L"Use one flat RGB8 background without selections, masks, transparency or additional channels.";
    if (!supported(r)) return filterBadMode;
    int width = r.bigDocumentData->imageSize32.h, height = r.bigDocumentData->imageSize32.v;
    reason = L"Image exceeds the RGB8 inspection limits (300,000 per side, 512 MiB packed).";
    if (width > 300000 || height > 300000 || UINT64(width) * height * 3 > 512u * 1024 * 1024)
        return filterBadParameters;
    info.stride = width * 3;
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
    reason = L"Insufficient memory for RGB8 capture and inspection.";
#ifdef RGB_OUTPUT
    const UINT64 copies = 3; // Original, managed capture and diagnostic output.
#else
    const UINT64 copies = 2;
#endif
    if (!GlobalMemoryStatusEx(&memory) ||
        copies * size + 128ULL * 1024 * 1024 > min(memory.ullAvailPhys, memory.ullAvailPageFile))
        return memFullErr;
    if (r.abortProc && r.abortProc()) return userCanceledErr;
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
            reason = L"Cannot verify the captured RGB8 data.";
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
