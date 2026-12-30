#define _WIN32_WINNT 0x0601
#include <assert.h>
#include <stdio.h>
#include "Output.h"
typedef void (*Entry)(int16, FilterRecordPtr, intptr_t*, int16*);
#include "CaptureTrial.h"

static int writes;
static bool failWrite;
static VRect last;
static void checkPlane()
{
    if (!writes) return;
    int c = (writes-1)%4;
    for (int y=last.top; y<last.bottom; ++y)
        for (int x=last.left; x<last.right; ++x)
        {
            int i = (y-last.top)*259+x-last.left;
            if (bytes==1) assert(tile[i]==255-sample(x,y,c));
            else
            {
                uint16 value;
                memcpy(&value,tile+2*i,2);
                assert(value==32768-wordSample(x,y,c));
            }
        }
}

static OSErr MACPASCAL nextPlane()
{
    FilterRecord& r = *current;
    if (!r.bigDocumentData->outRect32.right) return advance();
    checkPlane();
    if (failWrite && writes==5) return memFullErr;
    last = localRect(r.bigDocumentData->outRect32);
    assert(r.outLoPlane==writes%4 && r.outHiPlane==writes%4);
    int across = (width+255)/256;
    int x = writes/4%across*256, y = writes/4/across*256;
    assert(last.left==x && last.top==y && last.right==min(x+256,width) && last.bottom==min(y+256,height));
    r.outData = tile;
    r.outRowBytes = 259*bytes;
    r.outColumnBytes = bytes;
    ++writes;
    return noErr;
}

int main()
{
    channels = 4;
    for (bytes=1; bytes<=2; ++bytes)
    {
        // Include an odd tile count so halfway must round up.
        height = bytes==1 ? 479 : 517;
        for (int test=0; test<5; ++test)
        {
            FilterRecord r = {};
            BigDocumentStruct big = {};
            prepare(r,big);
            r.advanceState = nextPlane;
            r.progressProc = NULL;
            writes = 0;
            failWrite = test==1;
            if (!test) layerLocks = propTargetLayerLockTransparency;
            int done,total;
            int16 status = interruptLayer(r,test!=3,done,total);
            assert(!big.outRect32.right);
            if (!test) assert(status==filterBadMode && !writes && !done);
            else if (failWrite) assert(status==memFullErr && writes==5 && !done);
            else
            {
                checkPlane();
                assert(status==(test==3 ? filterBadParameters : userCanceledErr));
                assert(total*4==expectedRequests() && done==(total+1)/2 && writes==done*4);
            }
        }
        printf("PASS RGBA%d lock refusal, callback failure, cancellation, filter error and retry.\n",bytes*8);
    }
}
