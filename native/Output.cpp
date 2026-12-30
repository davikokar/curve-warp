#define _WIN32_WINNT 0x0601
#include "Output.h"

bool Output::send(HANDLE process, HANDLE pipe, const CaptureInfo& info, int width, int height)
{
    target.width = width;
    target.height = height;
    target.stride = info.stride;
    target.length = info.length;
    target.revision = 1;
    target.bits = (info.stride/width)*8;
    mapping = CreateFileMappingW(INVALID_HANDLE_VALUE, NULL, PAGE_READWRITE, 0, target.length, NULL);
    if (!mapping || !DuplicateHandle(GetCurrentProcess(), mapping, process, &target.childView,
                                     FILE_MAP_WRITE, FALSE, 0)) return false;
    DWORD sent;
    return WriteFile(pipe, &target, sizeof(target), &sent, NULL) && sent == sizeof(target);
}

// Runs on the Photoshop selector thread, only after the writer exits successfully.
static int16 transfer(FilterRecord& r, const Target& t, const BYTE* pixels, BYTE mode=1, bool* interrupted=NULL)
{
    const int bytes = r.depth/8, channels = captureChannels(r);
    const VRect bounds = r.bigDocumentData->filterRect32;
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
            const VRect rect = { bounds.top+y, bounds.left+x, bounds.top+y+rows, bounds.left+x+cols };
            for (int16 c = 0; c < channels; ++c)
            {
                if (r.abortProc && r.abortProc()) return userCanceledErr;
                big.outRect32 = rect;
                r.outLoPlane = r.outHiPlane = c;
                int16 result = r.advanceState();
                if (result) return result;
                if (!r.outData || r.outRowBytes < cols*bytes || (r.outColumnBytes && r.outColumnBytes != bytes) ||
                    memcmp(&big.outRect32, &rect, sizeof(rect)) || r.outLoPlane != c || r.outHiPlane != c)
                    return filterBadParameters;
                for (int j = 0; j < rows; ++j)
                {
                    BYTE* dst = static_cast<BYTE*>(r.outData) + size_t(j)*r.outRowBytes;
                    const BYTE* src = pixels + (y+j)*t.stride + (x*channels + c)*bytes;
                    if (bytes == 1)
                        for (int i = 0; i < cols; ++i) dst[i] = src[i*channels];
                    else
                        for (int i = 0; i < cols; ++i) memcpy(dst+2*i,src+2*channels*i,2);
                }
            }
            ++done;
            if (interrupted && mode >= 3 && done == (total+1)/2)
            {
                *interrupted = true;
                return mode == 3 ? userCanceledErr : filterBadParameters;
            }
            if (r.progressProc) r.progressProc(done, total);
        }
    return r.abortProc && r.abortProc() ? userCanceledErr : noErr;
}

#ifdef LAYER_ROLLBACK
// FR-HOST-013. Diagnostic build only. Invert all four planes in a private
// copy and reuse the M6d.2 halfway checkpoint in the real tile writer.
int16 interruptLayer(FilterRecord& r, bool cancel, int& completed, int& total)
{
    completed = total = 0;
    if (captureChannels(r) != 4 || !validTarget(r)) return filterBadMode;
    const VRect box = r.bigDocumentData->filterRect32;
    const int depth = r.depth;
    Capture input = {};
    const wchar_t* reason = NULL;
    int16 result = input.read(r, reason);
    if (result) return result;
    Target target = {};
    target.width = box.right-box.left;
    target.height = box.bottom-box.top;
    target.stride = input.info.stride;
    target.length = input.info.length;
    total = ((target.width+255)/256)*((target.height+255)/256);
    if (total < 2) return filterBadParameters;
    BYTE* data = static_cast<BYTE*>(MapViewOfFile(input.mapping, FILE_MAP_COPY, 0, 0, target.length));
    if (!data) return memFullErr;
    if (depth == 8)
        for (DWORD i=0; i<target.length; ++i) data[i] = 255-data[i];
    else
    {
        uint16* words = reinterpret_cast<uint16*>(data);
        for (DWORD i=0; i<target.length/2; ++i) words[i] = 32768-words[i];
    }
    result = filterBadParameters;
    if (r.depth == depth && captureChannels(r)==4 && validTarget(r) &&
        !memcmp(&box,&r.bigDocumentData->filterRect32,sizeof(box)))
    {
        bool interrupted = false;
        result = transfer(r,target,data,cancel ? 3 : 4,&interrupted);
        r.bigDocumentData->outRect32 = VRect();
        if (interrupted) completed = (total+1)/2;
    }
    UnmapViewOfFile(data);
    return result == noErr ? filterBadParameters : result;
}
#endif

int16 Output::publish(FilterRecord& r, HANDLE input, BYTE mode)
{
#ifdef RGB_APPLY
    UNREFERENCED_PARAMETER(input);
    if (mode != 'P') return filterBadParameters;
#else
    if (mode < 1 || mode > 4) return filterBadParameters;
#endif
    if (!validTarget(r)) return filterBadParameters;
    const VRect box = r.bigDocumentData->filterRect32;
    if (target.bits != DWORD(captureChannels(r)*r.depth) ||
        target.stride != target.width*(target.bits/8) ||
        UINT64(target.stride)*target.height != target.length ||
        box.right-box.left != int(target.width) ||
        box.bottom-box.top != int(target.height)) return filterBadParameters;
    const BYTE* dst = static_cast<const BYTE*>(MapViewOfFile(mapping, FILE_MAP_READ, 0, 0, target.length));
    if (!dst) return memFullErr;
    int16 result = filterBadParameters;
#ifdef RGB_APPLY
    BYTE actual[32];
    if (r.abortProc && r.abortProc()) result = userCanceledErr;
    else if (captureDigest(dst,target.length,actual) && !memcmp(actual,digest,sizeof(actual)))
    {
        // Reject out-of-range words before the first Photoshop write, even with a valid digest.
        bool valid = true;
        if (r.depth == 16)
        {
            const uint16* words = reinterpret_cast<const uint16*>(dst);
            for (DWORD i=0; i<target.length/2; ++i)
            {
                if (words[i] > 32768) { valid = false; break; }
                if (!(i % 524288) && r.abortProc && r.abortProc())
                { result = userCanceledErr; valid = false; break; }
            }
        }
        if (valid) result = transfer(r,target,dst);
    }
#else
    const BYTE* src = static_cast<const BYTE*>(MapViewOfFile(input, FILE_MAP_READ, 0, 0, target.length));
    if (!src) result = memFullErr;
    else
    {
        DWORD i = 0;
        for (; i < target.length; ++i)
        {
            if (!(i % 1048576) && r.abortProc && r.abortProc()) { result = userCanceledErr; break; }
            if (dst[i] != (mode == 1 ? src[i] : 255 - src[i])) break;
        }
        if (i == target.length) result = transfer(r,target,dst,mode,&interrupted);
        UnmapViewOfFile(src);
    }
#endif
    const VRect empty = {};
    r.bigDocumentData->outRect32 = empty;
    UnmapViewOfFile(dst);
    return result;
}
