#define _WIN32_WINNT 0x0601
#include "Output.h"
#include <stdio.h>

// Separate diagnostic entry point. Never return success from a write trial.
extern "C" __declspec(dllexport) void PluginMain(int16 selector, FilterRecordPtr r, intptr_t*, int16* result)
{
    if (!result) return;
    if (selector == filterSelectorAbout || selector == filterSelectorParameters ||
        selector == filterSelectorPrepare || selector == filterSelectorFinish)
    {
        *result = noErr;
        return;
    }
    *result = paramErr;
    if (selector != filterSelectorStart || !r) return;
    const PlatformData* platform = static_cast<const PlatformData*>(r->platformData);
    HWND owner = platform ? reinterpret_cast<HWND>(platform->hwnd) : NULL;
    const wchar_t* title = L"Curve Warp - M6e layer rollback diagnostic";
    *result = userCanceledErr;
    if (captureChannels(*r)!=4 || !validTarget(*r))
    {
        MessageBoxW(owner,L"Select an unlocked transparent raster layer without a selection.",title,MB_OK);
        return;
    }
    int choice = MessageBoxW(owner,L"Disposable copies only. Invert RGBA until halfway through output.\n"
        L"Yes: inject cancellation.\nNo: inject a filter error.\nCancel: exit without writing.",
        title,MB_YESNOCANCEL | MB_DEFBUTTON3 | MB_ICONWARNING);
    if (choice!=IDYES && choice!=IDNO) return;
    int completed, total;
    *result = interruptLayer(*r,choice==IDYES,completed,total);
    wchar_t message[192];
    if (completed)
        swprintf_s(message,L"Wrote %d of %d RGBA tiles. Returning %d. Check rollback without Undo.",
                   completed,total,int(*result));
    else
        swprintf_s(message,L"Checkpoint not reached. Returning %d. Trial inconclusive.",int(*result));
    MessageBoxW(owner,message,title,MB_OK);
}
