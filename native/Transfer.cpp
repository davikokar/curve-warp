#include "Transfer.h"
#include <string.h>

bool canTransfer(const FilterRecord& r)
{
    const BigDocumentStruct* big = r.bigDocumentData;
    if (!big || !r.advanceState || r.planes != 3 || r.haveMask || r.isFloating ||
        r.filterCase != filterCaseFlatImageNoSelection)
        return false;

    const VRect& bounds = big->filterRect32;
    return bounds.top == 0 && bounds.left == 0 &&
           bounds.right > 0 && bounds.right == big->imageSize32.h &&
           bounds.bottom > 0 && bounds.bottom == big->imageSize32.v &&
           ((r.imageMode == plugInModeRGBColor && (r.depth == 8 || r.depth == 16)) ||
            (r.imageMode == plugInModeRGB48 && r.depth == 16));
}

// One plane per request in traditional layout. Row strides are independent byte counts.
static int16 processTile(const FilterRecord& r, int width, int height, bool invert)
{
    const int bytes = r.depth / 8;
    const int rowSize = width * bytes;
    if (!r.inData || !r.outData || r.inRowBytes < rowSize || r.outRowBytes < rowSize ||
        (r.inColumnBytes && r.inColumnBytes != bytes) ||
        (r.outColumnBytes && r.outColumnBytes != bytes))
        return filterBadParameters;

    for (int y = 0; y < height; ++y)
    {
        const uint8* src = static_cast<const uint8*>(r.inData) + size_t(y) * r.inRowBytes;
        uint8* dst = static_cast<uint8*>(r.outData) + size_t(y) * r.outRowBytes;
        if (!invert)
        {
            memmove(dst, src, rowSize);
            continue;
        }
        if (bytes == 1)
        {
            for (int x = 0; x < width; ++x)
                dst[x] = static_cast<uint8>(255 - src[x]);
        }
        else
        {
            // Trial Photoshop's 0..32768 convention. Never wrap unexpected samples.
            for (int i = 0; i < rowSize; i += 2)
            {
                uint16 value;
                memcpy(&value, src + i, sizeof(value));
                if (value > 32768)
                    return filterBadParameters;
                value = static_cast<uint16>(32768 - value);
                memcpy(dst + i, &value, sizeof(value));
            }
        }
    }
    return noErr;
}

// FR-HOST-003/004/013. Photoshop owns the buffers and the commit/rollback decision.
int16 transfer(FilterRecord& r, bool invert)
{
    if (!canTransfer(r))
        return filterBadParameters;

    BigDocumentStruct& big = *r.bigDocumentData;
    big.PluginUsing32BitCoordinates = 1;
    const VRect empty = {};
    big.maskRect32 = empty;
    r.wantLayout = piLayoutTraditional;
    const VRect bounds = big.filterRect32;
    int16 result = noErr;
    VRect tile = {};
    for (tile.top = 0; !result && tile.top < bounds.bottom; tile.top = tile.bottom)
    {
        tile.bottom = tile.top + min(256, bounds.bottom - tile.top);
        for (tile.left = 0; !result && tile.left < bounds.right; tile.left = tile.right)
        {
            tile.right = tile.left + min(256, bounds.right - tile.left);
            for (int16 plane = 0; !result && plane < 3; ++plane)
            {
                if (r.abortProc && r.abortProc())
                {
                    result = userCanceledErr;
                    break;
                }
                r.inLoPlane = r.inHiPlane = r.outLoPlane = r.outHiPlane = plane;
                big.inRect32 = big.outRect32 = tile;
                result = r.advanceState();
                if (!result)
                    result = processTile(r, tile.right - tile.left, tile.bottom - tile.top, invert);
            }
        }
        if (!result && r.progressProc)
            r.progressProc(tile.bottom, bounds.bottom);
    }
    big.inRect32 = big.outRect32 = empty;
    if (!result && r.abortProc && r.abortProc())
        return userCanceledErr;
    return result;
}
