#include "PIFilter.h"
#include "Dialog.h"
#include <assert.h>
#include <stdio.h>

typedef void (*Entry)(int16, FilterRecordPtr, intptr_t*, int16*);
static const wchar_t* expected;
static bool matched;
static HANDLE finished;
static int action;
static bool enabled;

static BOOL CALLBACK checkDialog(HWND dialog, LPARAM)
{
    wchar_t title[64] = {};
    GetWindowTextW(dialog, title, _countof(title));
    if (wcscmp(title, L"Curve Warp") != 0 || !IsWindowVisible(dialog))
        return TRUE;
    wchar_t text[160] = {};
    GetDlgItemTextW(dialog, ID_METADATA, text, _countof(text));
    matched = wcscmp(text, expected) == 0 &&
              !!IsWindowEnabled(GetDlgItem(dialog, ID_COPY_RGB)) == enabled &&
              !!IsWindowEnabled(GetDlgItem(dialog, ID_INVERT_RGB)) == enabled;
    if (matched && action)
        PostMessageW(GetDlgItem(dialog, action), BM_CLICK, 0, 0);
    else
        PostMessageW(dialog, WM_CLOSE, 0, 0);
    return FALSE;
}

// Limit inspection and dismissal to the harness's own UI thread.
static DWORD WINAPI watchDialog(void* context)
{
    DWORD thread = *static_cast<DWORD*>(context);
    for (int i = 0; i < 100; ++i)
    {
        if (WaitForSingleObject(finished, 50) == WAIT_OBJECT_0)
            return 0;
        EnumThreadWindows(thread, checkDialog, 0);
    }
    fputs("Timed out waiting for the filter to return.\n", stderr);
    ExitProcess(1);
}

static int16 exercise(Entry entry, FilterRecord& record, const wchar_t* message,
                      int button = 0, bool allowTransfer = false)
{
    expected = message;
    action = button;
    enabled = allowTransfer;
    matched = false;
    FilterRecord before;
    memcpy(&before, &record, sizeof(record));
    intptr_t data = 0;
    int16 result = paramErr;
    DWORD thread = GetCurrentThreadId();
    finished = CreateEventW(NULL, TRUE, FALSE, NULL);
    assert(finished);
    HANDLE watcher = CreateThread(NULL, 0, watchDialog, &thread, 0, NULL);
    assert(watcher);
    entry(filterSelectorStart, &record, &data, &result);
    SetEvent(finished);
    WaitForSingleObject(watcher, INFINITE);
    CloseHandle(watcher);
    CloseHandle(finished);
    assert(matched && data == 0);
    if (!button || button == IDCANCEL)
        assert(result == userCanceledErr && memcmp(&record, &before, sizeof(record)) == 0);
    return result;
}

// Simulate Photoshop's topleft tile pointers with distinct, odd byte strides.
const int width = 259, height = 257;
const int inStride = width * 2 + 3, outStride = width * 2 + 9;
static uint8 input[3][height][inStride], output[3][height][outStride];
static FilterRecord* current;
static int calls;
enum Scenario { Normal, Abort, HostError, ShortRow, MissingData, BadRange, Selection };
static Scenario scenario;

static Boolean MACPASCAL abortRequested()
{
    return scenario == Abort && calls == 4;
}

static OSErr MACPASCAL advance()
{
    FilterRecord& r = *current;
    const BigDocumentStruct& big = *r.bigDocumentData;
    const VRect& tile = big.inRect32;
    assert(big.PluginUsing32BitCoordinates && !memcmp(&tile, &big.outRect32, sizeof(tile)));
    assert(tile.left >= 0 && tile.left < tile.right && tile.right <= width);
    assert(tile.top >= 0 && tile.top < tile.bottom && tile.bottom <= height);
    const int p = r.inLoPlane;
    assert(p >= 0 && p < 3 && r.inHiPlane == p && r.outLoPlane == p && r.outHiPlane == p);
    ++calls;
    if (scenario == HostError && calls == 5)
        return memFullErr;
    const int bytes = r.depth / 8;
    r.inData = &input[p][tile.top][tile.left * bytes];
    r.outData = scenario == MissingData ? NULL : &output[p][tile.top][tile.left * bytes];
    r.inRowBytes = inStride;
    r.outRowBytes = scenario == ShortRow ? 1 : outStride;
    r.inColumnBytes = r.outColumnBytes = bytes;
    return noErr;
}

static uint16 sample(int plane, int x, int y, int maximum)
{
    if (x == 0) return 0;
    if (x == 1) return static_cast<uint16>(maximum);
    return static_cast<uint16>((plane * 1117 + x * 73 + y * 257) % (maximum + 1));
}

static void testTransfer(Entry entry, int depth, int button, Scenario trial = Normal)
{
    FilterRecord r = {};
    BigDocumentStruct big = {};
    big.imageSize32.h = big.filterRect32.right = width;
    big.imageSize32.v = big.filterRect32.bottom = height;
    r.bigDocumentData = &big;
    r.planes = 3;
    r.depth = depth;
    r.imageMode = depth == 8 ? plugInModeRGBColor : plugInModeRGB48;
    r.filterCase = trial == Selection ? filterCaseFlatImageWithSelection : filterCaseFlatImageNoSelection;
    r.advanceState = advance;
    r.abortProc = abortRequested;
    current = &r;
    calls = 0;
    scenario = trial;
    const int bytes = depth / 8, maximum = depth == 8 ? 255 : 32768;
    memset(input, 0xCC, sizeof(input));
    memset(output, 0xAA, sizeof(output));
    for (int p = 0; p < 3; ++p)
        for (int y = 0; y < height; ++y)
            for (int x = 0; x < width; ++x)
            {
                uint16 value = sample(p, x, y, maximum);
                memcpy(&input[p][y][x * bytes], &value, bytes);
            }
    if (trial == BadRange)
        memset(input[0][0], 0xFF, 2);

    int16 result = exercise(entry, r, depth == 8 ?
        L"Image size: 259 x 257 pixels\nActive channels: 3\nBit depth: 8 bits/channel" :
        L"Image size: 259 x 257 pixels\nActive channels: 3\nBit depth: 16 bits/channel",
        button, trial != Selection);
    assert(!big.inRect32.right && !big.outRect32.right);
    if (button == IDCANCEL) { assert(!calls); return; }
    if (trial == Abort) { assert(result == userCanceledErr && calls == 4); return; }
    if (trial == HostError) { assert(result == memFullErr && calls == 5); return; }
    if (trial != Normal) { assert(result == filterBadParameters && calls == 1); return; }
    assert(result == noErr && calls == 12);
    for (int p = 0; p < 3; ++p)
        for (int y = 0; y < height; ++y)
        {
            for (int x = 0; x < width; ++x)
            {
                uint16 value = sample(p, x, y, maximum);
                assert(!memcmp(&input[p][y][x * bytes], &value, bytes));
                if (button == ID_INVERT_RGB)
                    value = static_cast<uint16>(maximum - value);
                assert(!memcmp(&output[p][y][x * bytes], &value, bytes));
            }
            for (int i = width * bytes; i < outStride; ++i)
                assert(output[p][y][i] == 0xAA);
        }
}

int main()
{
    HMODULE module = LoadLibraryW(L".\\CurveWarp.8bf");
    assert(module);
    HRSRC resource = FindResourceW(module, MAKEINTRESOURCEW(16000), L"PiPL");
    assert(resource && SizeofResource(module, resource) > 10);
    Entry entry = reinterpret_cast<Entry>(GetProcAddress(module, "PluginMain"));
    assert(entry);
    FilterRecord record = {};
    intptr_t data = 0;
    int16 result = paramErr;
    entry(filterSelectorParameters, &record, &data, &result);
    assert(result == noErr);
    entry(filterSelectorPrepare, &record, &data, &result);
    assert(result == noErr);
    entry(filterSelectorStart, &record, &data, &result);
    assert(result == paramErr);

    record.imageSize.h = 641;
    record.imageSize.v = 479;
    record.planes = 3;
    record.depth = 8;
    exercise(entry, record, L"Image size: 641 x 479 pixels\nActive channels: 3\nBit depth: 8 bits/channel");

    BigDocumentStruct big = {};
    big.imageSize32.h = 40001;
    big.imageSize32.v = 257;
    record.bigDocumentData = &big;
    record.planes = 4;
    record.depth = 16;
    exercise(entry, record, L"Image size: 40001 x 257 pixels\nActive channels: 4\nBit depth: 16 bits/channel");
    testTransfer(entry, 8, ID_COPY_RGB);
    testTransfer(entry, 8, ID_INVERT_RGB);
    testTransfer(entry, 16, ID_COPY_RGB);
    testTransfer(entry, 16, ID_INVERT_RGB);
    testTransfer(entry, 8, IDCANCEL);
    testTransfer(entry, 16, IDCANCEL, Selection);
    testTransfer(entry, 8, ID_INVERT_RGB, Abort);
    testTransfer(entry, 16, ID_COPY_RGB, HostError);
    testTransfer(entry, 8, ID_COPY_RGB, ShortRow);
    testTransfer(entry, 16, ID_INVERT_RGB, MissingData);
    testTransfer(entry, 16, ID_INVERT_RGB, BadRange);
    FreeLibrary(module);
    puts("PASS: x64 load, dialogs, RGB8/16 copy and inversion, padding, cancellation and errors.");
}
