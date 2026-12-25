#pragma once
#include "Output.h"
#include <UIAutomationClient.h>
#pragma comment(lib,"ole32.lib")
#pragma comment(lib,"oleaut32.lib")

// Exercise the shipping WPF controls. No test switch in the editor or filter.
static IUIAutomationElement* control(IUIAutomation* ui, IUIAutomationElement* root, const wchar_t* name)
{
    VARIANT id = {};
    id.vt = VT_BSTR;
    id.bstrVal = SysAllocString(name);
    IUIAutomationCondition* condition = NULL;
    assert(SUCCEEDED(ui->CreatePropertyCondition(UIA_AutomationIdPropertyId,id,&condition)));
    VariantClear(&id);
    IUIAutomationElement* result = NULL;
    assert(SUCCEEDED(root->FindFirst(TreeScope_Descendants,condition,&result)) && result);
    condition->Release();
    return result;
}

static DWORD WINAPI operate(void* window)
{
    assert(SUCCEEDED(CoInitializeEx(NULL,COINIT_MULTITHREADED)));
    IUIAutomation* ui = NULL;
    assert(SUCCEEDED(CoCreateInstance(__uuidof(CUIAutomation),NULL,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&ui))));
    IUIAutomationElement* root = NULL;
    assert(SUCCEEDED(ui->ElementFromHandle(static_cast<HWND>(window),&root)));
    const wchar_t* names[] = { L"TestCopy", L"TestInvert", L"TestCancel", L"TestError" };
    IUIAutomationElement* button = control(ui,root,names[trial-CopyOutput]);
    BOOL enabled = TRUE;
    assert(SUCCEEDED(button->get_CurrentIsEnabled(&enabled)) && !enabled);
    IUIAutomationElement* box = control(ui,root,L"Disposable");
    IUIAutomationTogglePattern* toggle = NULL;
    assert(SUCCEEDED(box->GetCurrentPatternAs(UIA_TogglePatternId,IID_PPV_ARGS(&toggle))) && toggle);
    assert(SUCCEEDED(toggle->Toggle()));
    for (int i=0; i<100 && !enabled; ++i)
    {
        Sleep(20);
        assert(SUCCEEDED(button->get_CurrentIsEnabled(&enabled)));
    }
    assert(enabled);
    IUIAutomationInvokePattern* invoke = NULL;
    assert(SUCCEEDED(button->GetCurrentPatternAs(UIA_InvokePatternId,IID_PPV_ARGS(&invoke))) && invoke);
    assert(SUCCEEDED(invoke->Invoke()));
    invoke->Release();
    toggle->Release();
    box->Release();
    button->Release();
    root->Release();
    ui->Release();
    CoUninitialize();
    return 0;
}

#ifdef RGB_APPLY
static BYTE* returned;
#endif
static HANDLE worker;
static int writes, badOutput;
static bool checkpointSeen;
static VRect last;
static int plane;

static void verifyPlane()
{
    if (!writes) return;
    for (int y=last.top; y<last.bottom; ++y)
    {
        for (int x=last.left; x<last.right; ++x)
        {
#ifdef RGB_APPLY
            if (trial==PhotoApply)
            {
                memcpy(returned+((y*width+x)*channels+plane)*bytes,tile+((y-last.top)*259+x-last.left)*bytes,bytes);
                continue;
            }
#endif
            if (bytes==2)
            {
                uint16 value;
                memcpy(&value,tile+2*((y-last.top)*259+x-last.left),2);
                assert(value==wordSample(x,y,plane));
                continue;
            }
            BYTE v = sample(x,y,plane);
            assert(tile[(y-last.top)*259+x-last.left]==(trial==CopyOutput ? v : 255-v));
        }
        assert(tile[((y-last.top)*259+last.right-last.left)*bytes]==0xCD);
    }
}

static OSErr MACPASCAL outputAdvance()
{
    FilterRecord& r = *current;
    if (!r.bigDocumentData->outRect32.right) return advance();
    assert(!r.bigDocumentData->inRect32.right && !r.bigDocumentData->maskRect32.right);
    verifyPlane();
    last = localRect(r.bigDocumentData->outRect32);
    int across = (width+255)/256;
    int x = writes/channels%across*256, y = writes/channels/across*256;
    assert(last.left==x && last.top==y && last.right==min(width,x+256) && last.bottom==min(height,y+256));
    plane = writes%channels;
    assert(r.outLoPlane==plane && r.outHiPlane==plane);
    memset(tile,0xCD,sizeof(tile));
    r.outData = tile;
    r.outRowBytes = 259*bytes;
    r.outColumnBytes = bytes;
    if (++writes==5)
    {
        if (badOutput==1) return memFullErr;
        if (badOutput==2) r.outData = NULL;
        if (badOutput==3) r.outRowBytes = 1;
        if (badOutput==4) r.outColumnBytes = 7;
        if (badOutput==5) ++r.bigDocumentData->outRect32.left;
    }
    return noErr;
}

static void MACPASCAL outputProgress(int32 done, int32 total)
{
    if (!writes) progress(done,total);
    else assert(done*channels==writes && total*channels==expectedRequests());
}

static Boolean MACPASCAL outputAbort() { return badOutput==6 && writes==4; }

static void outputFailures()
{
    trial = CopyOutput;
    for (badOutput=1; badOutput<=6; ++badOutput)
    {
        FilterRecord r = {};
        BigDocumentStruct big = {};
        prepare(r,big);
        Capture input = {};
        const wchar_t* reason;
        assert(input.read(r,reason)==noErr);
        Output out = {};
        out.target.bits = bytes*channels*8;
        out.target.width = width;
        out.target.height = height;
        out.target.stride = input.info.stride;
        out.target.length = input.info.length;
        assert(DuplicateHandle(GetCurrentProcess(),input.mapping,GetCurrentProcess(),&out.mapping,FILE_MAP_READ,FALSE,0));
        writes = 0;
        r.advanceState = outputAdvance;
        r.abortProc = outputAbort;
        r.progressProc = outputProgress;
#ifdef RGB_APPLY
        memcpy(out.digest,input.info.digest,sizeof(out.digest));
#ifdef ACTIVE_LAYER
        if (channels==4)
        {
            assert(lockReads==1);
            layerLocks=propTargetLayerLockTransparency;
            assert(out.publish(r,NULL,'P')==filterBadParameters && !writes && lockReads==2);
            layerLocks=0;
            failLockRead=true;
            assert(out.publish(r,NULL,'P')==filterBadParameters && !writes && lockReads==3);
            failLockRead=false;
        }
#endif
        int16 result = out.publish(r,NULL,'P');
#else
        int16 result = out.publish(r,input.mapping,1);
#endif
        assert(result==(badOutput==1 ? memFullErr : badOutput==6 ? userCanceledErr : filterBadParameters));
        assert(writes==(badOutput==6 ? 4 : 5) && !big.outRect32.right);
    }
    badOutput = 0;
    puts("PASS output callback failure, null plane, strides, rectangle and mid-write abort.");
}
