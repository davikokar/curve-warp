#include "Transfer.h"
#include "Rollback.h"
#include <stdio.h>

extern "C" IMAGE_DOS_HEADER __ImageBase;
static_assert(sizeof(void*) == 8, "x64 only");
static const int edge = 64;
enum Operation { CancelInvert, FailInvert, CompleteCopy, CompleteInvert };
struct Trial
{
    int width, height, depth, tiles;
    bool eligible;
    Operation operation;
    int stop;
};

static int checkpoint(int total, int index)
{
    const int percent[] = { 0, 25, 50, 95, 100 };
    return index == 0 ? 1 : (total * percent[index] + 99) / 100;
}

static INT_PTR CALLBACK choose(HWND window, UINT msg, WPARAM wp, LPARAM lp)
{
    if (msg == WM_INITDIALOG)
    {
        Trial* t = reinterpret_cast<Trial*>(lp);
        SetWindowLongPtrW(window, DWLP_USER, lp);
        wchar_t text[200];
        swprintf_s(text, L"%d x %d pixels, RGB%d. Read all input first, then write %d RGB tiles. "
            L"Only the two completion controls should create history.", t->width, t->height, t->depth, t->tiles);
        SetDlgItemTextW(window, ID_DESCRIPTION, t->eligible ? text :
            L"Requires a 641 x 479 RGB8 or 803 x 521 RGB16 flat background, all three color channels, no selection and 32-bit coordinates.");
        const wchar_t* operations[] = { L"Invert and return cancellation", L"Invert and return error",
            L"Complete copy (adds history)", L"Complete inversion (changes image)" };
        const wchar_t* points[] = { L"First tile", L"25%", L"50%", L"95%", L"Final tile" };
        for (int i = 0; i < 4; ++i)
            SendDlgItemMessageW(window, ID_CASE, CB_ADDSTRING, 0, reinterpret_cast<LPARAM>(operations[i]));
        for (int i = 0; i < 5; ++i)
        {
            swprintf_s(text, L"%s (%d of %d)", points[i], checkpoint(t->tiles, i), t->tiles);
            SendDlgItemMessageW(window, ID_POINT, CB_ADDSTRING, 0, reinterpret_cast<LPARAM>(text));
        }
        for (int id = ID_CASE; id <= ID_POINT; ++id)
        {
            SendDlgItemMessageW(window, id, CB_SETCURSEL, 0, 0);
            EnableWindow(GetDlgItem(window, id), t->eligible);
        }
        EnableWindow(GetDlgItem(window, ID_CONFIRM), t->eligible);
        SetFocus(GetDlgItem(window, IDCANCEL));
        return FALSE;
    }
    if (msg == WM_CLOSE || (msg == WM_COMMAND && LOWORD(wp) == IDCANCEL))
        return EndDialog(window, IDCANCEL);
    if (msg != WM_COMMAND) return FALSE;
    Trial* t = reinterpret_cast<Trial*>(GetWindowLongPtrW(window, DWLP_USER));
    if (!t || !t->eligible) return FALSE;
    int op = int(SendDlgItemMessageW(window, ID_CASE, CB_GETCURSEL, 0, 0));
    int point = int(SendDlgItemMessageW(window, ID_POINT, CB_GETCURSEL, 0, 0));
    bool confirmed = IsDlgButtonChecked(window, ID_CONFIRM) == BST_CHECKED;
    EnableWindow(GetDlgItem(window, ID_POINT), op < CompleteCopy);
    EnableWindow(GetDlgItem(window, IDOK), confirmed);
    if (LOWORD(wp) == IDOK && confirmed && op >= 0 && op <= CompleteInvert && point >= 0 && point < 5)
    {
        t->operation = static_cast<Operation>(op);
        t->stop = checkpoint(t->tiles, point);
        return EndDialog(window, IDOK);
    }
    return FALSE;
}

static INT_PTR CALLBACK report(HWND window, UINT msg, WPARAM wp, LPARAM lp)
{
    if (msg == WM_INITDIALOG)
    {
        SetDlgItemTextW(window, ID_DETAIL, reinterpret_cast<const wchar_t*>(lp));
        return TRUE;
    }
    if (msg == WM_CLOSE || (msg == WM_COMMAND && (LOWORD(wp) == IDOK || LOWORD(wp) == IDCANCEL)))
        return EndDialog(window, IDOK);
    return FALSE;
}

// One bounded planar buffer. A host pointer is used only until the next advance.
static int16 plane(FilterRecord& r, const Trial& t, VRect tile, int16 channel, bool output, uint8* pixels)
{
    if (r.abortProc && r.abortProc()) return userCanceledErr;
    BigDocumentStruct& big = *r.bigDocumentData;
    const VRect empty = {};
    big.inRect32 = output ? empty : tile;
    big.outRect32 = output ? tile : empty;
    r.inLoPlane = r.inHiPlane = r.outLoPlane = r.outHiPlane = channel;
    int16 result = r.advanceState();
    if (result) return result;

    const int bytes = t.depth / 8;
    const int size = (tile.right - tile.left) * bytes;
    int stride = output ? r.outRowBytes : r.inRowBytes;
    int column = output ? r.outColumnBytes : r.inColumnBytes;
    uint8* data = static_cast<uint8*>(output ? r.outData : r.inData);
    if (!data || stride < size || (column && column != bytes)) return filterBadParameters;
    for (int y = tile.top; y < tile.bottom; ++y)
    {
        uint8* row = pixels + ((channel * t.height + y) * t.width + tile.left) * bytes;
        uint8* host = data + size_t(y - tile.top) * stride;
        if (output) memcpy(host, row, size);
        else memcpy(row, host, size);
    }
    return noErr;
}

static int16 run(FilterRecord& r, const Trial& t, uint8* pixels, bool& injected)
{
    r.bigDocumentData->PluginUsing32BitCoordinates = 1;
    r.wantLayout = piLayoutTraditional;
    const VRect empty = {};
    r.bigDocumentData->maskRect32 = empty;
    for (int pass = 0; pass < 2; ++pass)
    {
        if (pass && t.operation != CompleteCopy)
        {
            const int samples = t.width * t.height * 3;
            for (int i = 0; i < samples; ++i)
            {
                if (t.depth == 8) pixels[i] = uint8(255 - pixels[i]);
                else
                {
                    uint16 sample;
                    memcpy(&sample, pixels + i * 2, 2);
                    if (sample > 32768) return filterBadParameters;
                    sample = uint16(32768 - sample);
                    memcpy(pixels + i * 2, &sample, 2);
                }
            }
        }
        int done = 0;
        for (int y = 0; y < t.height; y += edge)
            for (int x = 0; x < t.width; x += edge)
            {
                VRect tile = { y, x, min(y + edge, t.height), min(x + edge, t.width) };
                for (int16 c = 0; c < 3; ++c)
                {
                    int16 result = plane(r, t, tile, c, pass != 0, pixels);
                    if (result) return result;
                }
                ++done;
                if (pass && t.operation < CompleteCopy && done == t.stop)
                {
                    injected = true;
                    return t.operation == CancelInvert ? userCanceledErr : filterBadParameters;
                }
                if (r.progressProc) r.progressProc(pass * t.tiles + done, 2 * t.tiles);
            }
    }
    return r.abortProc && r.abortProc() ? userCanceledErr : noErr;
}

static int16 start(FilterRecord& r)
{
    Trial t = {};
    if (r.bigDocumentData)
    {
        t.width = r.bigDocumentData->imageSize32.h;
        t.height = r.bigDocumentData->imageSize32.v;
    }
    t.depth = r.depth;
    t.eligible = canTransfer(r) && ((t.width == 641 && t.height == 479 && t.depth == 8) ||
                                    (t.width == 803 && t.height == 521 && t.depth == 16));
    if (t.eligible) t.tiles = ((t.width + edge - 1) / edge) * ((t.height + edge - 1) / edge);
    const PlatformData* platform = static_cast<const PlatformData*>(r.platformData);
    HWND owner = platform ? reinterpret_cast<HWND>(platform->hwnd) : NULL;
    HINSTANCE module = reinterpret_cast<HINSTANCE>(&__ImageBase);
    INT_PTR choice = DialogBoxParamW(module, MAKEINTRESOURCEW(ID_TRIAL), owner, choose, reinterpret_cast<LPARAM>(&t));
    if (choice != IDOK || !t.eligible) return choice == -1 ? paramErr : userCanceledErr;

    // The fixture allowlist bounds this allocation to 2,510,178 bytes.
    uint8* pixels = static_cast<uint8*>(malloc(size_t(t.width) * t.height * 3 * (t.depth / 8)));
    if (!pixels) return memFullErr;
    bool injected = false;
    int16 result = run(r, t, pixels, injected);
    const VRect empty = {};
    r.bigDocumentData->inRect32 = r.bigDocumentData->outRect32 = r.bigDocumentData->maskRect32 = empty;
    free(pixels);
    if (injected)
    {
        wchar_t text[200];
        swprintf_s(text, L"Wrote %d of %d RGB tiles. Returning %s (%d).\n"
            L"After closing, check pixels, History and modified status in Photoshop.",
            t.stop, t.tiles, t.operation == CancelInvert ? L"cancellation" : L"an injected error", int(result));
        DialogBoxParamW(module, MAKEINTRESOURCEW(ID_RESULT), owner, report, reinterpret_cast<LPARAM>(text));
    }
    return result;
}

extern "C" __declspec(dllexport) void PluginMain(int16 selector, FilterRecordPtr r, intptr_t*, int16* result)
{
    if (!result) return;
    switch (selector)
    {
    case filterSelectorAbout:
    case filterSelectorParameters:
    case filterSelectorPrepare:
    case filterSelectorFinish:
        *result = noErr;
        break;
    case filterSelectorStart:
        *result = r ? start(*r) : paramErr;
        break;
    default:
        *result = paramErr;
    }
}
