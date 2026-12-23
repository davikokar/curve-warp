#define _WIN32_WINNT 0x0601
#include "Output.h"

bool Output::send(HANDLE process, HANDLE pipe, const CaptureInfo& info, int width, int height)
{
    target.width = width;
    target.height = height;
    target.stride = info.stride;
    target.length = info.length;
    target.revision = 1;
    target.bits = 24;
    mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0, target.length, NULL);
    if (!mapping || !DuplicateHandle(GetCurrentProcess(), mapping, process, &target.childView,
                                     FILE_MAP_WRITE, FALSE, 0)) return false;
    DWORD sent;
    return WriteFile(pipe, &target, sizeof(target), &sent, NULL) && sent == sizeof(target);
}

// Runs on the Photoshop selector thread, only after the writer exits successfully.
static int16 transfer(FilterRecord& r, const Target& t, const BYTE* original,
                      const BYTE* pixels, BYTE mode, bool& interrupted)
{
    for (DWORD i = 0; i < t.length; ++i)
    {
        if (!(i % 1048576) && r.abortProc && r.abortProc()) return userCanceledErr;
        if (pixels[i] != (mode == 1 ? original[i] : 255 - original[i])) return filterBadParameters;
    }
    const int width = t.width, height = t.height;
    const int total = ((width + 255)/256) * ((height + 255)/256);
    int done = 0;
    BigDocumentStruct& big = *r.bigDocumentData;
    const VRect empty = {};
    big.inRect32 = big.maskRect32 = empty;
    r.wantLayout = piLayoutTraditional;
    for (int y = 0; y < height; y += 256)
        for (int x = 0; x < width; x += 256)
        {
            const int cols = min(256, width-x), rows = min(256, height-y);
            const VRect rect = { y, x, y+rows, x+cols };
            for (int16 c = 0; c < 3; ++c)
            {
                if (r.abortProc && r.abortProc()) return userCanceledErr;
                big.outRect32 = rect;
                r.outLoPlane = r.outHiPlane = c;
                int16 result = r.advanceState();
                if (result) return result;
                if (!r.outData || r.outRowBytes < cols || (r.outColumnBytes && r.outColumnBytes != 1) ||
                    memcmp(&big.outRect32, &rect, sizeof(rect)) || r.outLoPlane != c || r.outHiPlane != c)
                    return filterBadParameters;
                for (int j = 0; j < rows; ++j)
                {
                    BYTE* dst = static_cast<BYTE*>(r.outData) + size_t(j)*r.outRowBytes;
                    const BYTE* src = pixels + (y+j)*t.stride + x*3 + c;
                    for (int i = 0; i < cols; ++i) dst[i] = src[i*3];
                }
            }
            ++done;
            if (mode >= 3 && done == (total+1)/2)
            {
                interrupted = true;
                return mode == 3 ? userCanceledErr : filterBadParameters;
            }
            if (r.progressProc) r.progressProc(done, total);
        }
    return r.abortProc && r.abortProc() ? userCanceledErr : noErr;
}

int16 Output::publish(FilterRecord& r, HANDLE input, BYTE mode)
{
    if (!canTransfer(r) || r.depth != 8 || mode < 1 || mode > 4 ||
        r.bigDocumentData->imageSize32.h != int(target.width) ||
        r.bigDocumentData->imageSize32.v != int(target.height)) return filterBadParameters;
    const BYTE* src = static_cast<const BYTE*>(MapViewOfFile(input, FILE_MAP_READ, 0, 0, target.length));
    const BYTE* dst = static_cast<const BYTE*>(MapViewOfFile(mapping, FILE_MAP_READ, 0, 0, target.length));
    int16 result = src && dst ? transfer(r, target, src, dst, mode, interrupted) : memFullErr;
    const VRect empty = {};
    r.bigDocumentData->outRect32 = empty;
    if (src) UnmapViewOfFile(src);
    if (dst) UnmapViewOfFile(dst);
    return result;
}
