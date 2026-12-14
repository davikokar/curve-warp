#include "Transfer.h"
#include "Dialog.h"
#include <stdio.h>

static_assert(sizeof(void*) == 8, "Curve Warp requires x64");

extern "C" IMAGE_DOS_HEADER __ImageBase;

struct DialogInfo
{
    const wchar_t* text;
    bool enabled;
};

static INT_PTR CALLBACK dialogProc(HWND window, UINT message, WPARAM command, LPARAM param)
{
    if (message == WM_INITDIALOG)
    {
        const DialogInfo& info = *reinterpret_cast<const DialogInfo*>(param);
        SetDlgItemTextW(window, ID_METADATA, info.text);
        if (!info.enabled)
        {
            EnableWindow(GetDlgItem(window, ID_COPY_RGB), FALSE);
            EnableWindow(GetDlgItem(window, ID_INVERT_RGB), FALSE);
            SetDlgItemTextW(window, ID_HINT,
                L"Use a flat RGB 8- or 16-bit background with all three channels active and no selection.");
        }
        SetFocus(GetDlgItem(window, IDCANCEL));
        return FALSE;
    }
    if (message == WM_CLOSE)
        return EndDialog(window, IDCANCEL);
    if (message == WM_COMMAND && (LOWORD(command) == ID_COPY_RGB ||
        LOWORD(command) == ID_INVERT_RGB || LOWORD(command) == IDCANCEL))
        return EndDialog(window, LOWORD(command));
    return FALSE;
}

static int16 inspectImage(FilterRecord& record)
{
    const BigDocumentStruct* big = record.bigDocumentData;
    const int width = big ? big->imageSize32.h : record.imageSize.h;
    const int height = big ? big->imageSize32.v : record.imageSize.v;
    if (width <= 0 || height <= 0 || record.planes <= 0 || record.depth <= 0)
        return paramErr;

    wchar_t text[160];
    if (swprintf_s(text, L"Image size: %d x %d pixels\nActive channels: %d\nBit depth: %d bits/channel",
                   width, height, record.planes, static_cast<int>(record.depth)) < 0)
        return paramErr;

    const PlatformData* platform = static_cast<const PlatformData*>(record.platformData);
    HWND owner = platform ? reinterpret_cast<HWND>(platform->hwnd) : NULL;
    DialogInfo info = { text, canTransfer(record) };
    INT_PTR choice = DialogBoxParamW(reinterpret_cast<HINSTANCE>(&__ImageBase),
        MAKEINTRESOURCEW(ID_PROBE), owner, dialogProc, reinterpret_cast<LPARAM>(&info));
    if (choice == ID_COPY_RGB || choice == ID_INVERT_RGB)
        return transfer(record, choice == ID_INVERT_RGB);
    return choice == -1 ? paramErr : userCanceledErr;
}

extern "C" __declspec(dllexport) void PluginMain(int16 selector, FilterRecordPtr record,
                                               intptr_t*, int16* result)
{
    if (!result)
        return;

    switch (selector)
    {
    case filterSelectorAbout: // The host supplies an AboutRecord here.
    case filterSelectorParameters:
    case filterSelectorPrepare:
    case filterSelectorFinish:
        *result = noErr;
        break;
    case filterSelectorStart:
        *result = record ? inspectImage(*record) : paramErr;
        break;
    default: // All tiles are requested synchronously through advanceState.
        *result = paramErr;
    }
}
