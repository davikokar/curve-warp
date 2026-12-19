#include "Transfer.h"
#include "Rollback.h"
#include <assert.h>
#include <stdio.h>

typedef void (*Entry)(int16, FilterRecordPtr, intptr_t*, int16*);
enum Scenario { Normal, Dismiss, Selection, WrongSize, NoCallback, Mask, ExtraPlane, PartialBounds,
    InputError, OutputError, HostCancel, AbortInput, AbortOutput, FinalAbort,
    NullInput, NullOutput, ShortInput, ShortOutput, BadColumn, BadRange };
static FilterRecord r;
static BigDocumentStruct big;
static Scenario scenario;
static int width, height, bytes, total, op, point, stop, calls, lastProgress, pending, verified;
static bool opened, reported;
static DWORD started;
static uint8 buffer[64 * 137], expected[sizeof(buffer)], photo[803 * 521 * 6];
static bool photographic;
static const VRect empty = {};

static uint16 sample(int x, int y, int c)
{
    if (scenario == BadRange && x == width - 1 && y == height - 1 && c == 2) return 32769;
    if (photographic)
    {
        uint16 v = 0;
        memcpy(&v, photo + ((y * width + x) * 3 + c) * bytes, bytes);
        return v;
    }
    const int limit = bytes == 1 ? 255 : 32768;
    return x == 0 ? 0 : x == 1 ? uint16(limit) : uint16((x * 197 + y * 113 + c * 997) % (limit + 1));
}

// Check the previous host buffer, including guards, before reusing the same address.
static void verify()
{
    if (!pending) return;
    assert(!memcmp(buffer, expected, sizeof(buffer)));
    if (pending == 2) ++verified;
    pending = 0;
}

static OSErr MACPASCAL advance()
{
    verify();
    assert(calls < 6 * total && big.PluginUsing32BitCoordinates && r.wantLayout == piLayoutTraditional);
    bool output = calls >= 3 * total;
    int c = calls % 3;
    int tile = (calls / 3) % total;
    int across = (width + 63) / 64;
    int x = tile % across * 64, y = tile / across * 64;
    const VRect& area = output ? big.outRect32 : big.inRect32;
    const VRect& other = output ? big.inRect32 : big.outRect32;
    assert(!memcmp(&other, &empty, sizeof(empty)) && !memcmp(&big.maskRect32, &empty, sizeof(empty)));
    assert(area.left == x && area.top == y && area.right == min(width, x + 64) && area.bottom == min(height, y + 64));
    assert((output ? r.outLoPlane : r.inLoPlane) == c && (output ? r.outHiPlane : r.inHiPlane) == c);
    ++calls;
    if (scenario == InputError && calls == 4) return memFullErr;
    if (scenario == OutputError && calls == total * 3 + 5) return memFullErr;
    if (scenario == HostCancel && calls == total * 6) return userCanceledErr;
    r.inData = r.outData = NULL;
    int stride = bytes * 64 + (output ? 9 : 3);
    if (output)
    {
        if (scenario != NullOutput) r.outData = buffer;
        r.outRowBytes = scenario == ShortOutput ? 1 : stride;
        r.outColumnBytes = scenario == BadColumn ? 7 : bytes;
    }
    else
    {
        if (scenario != NullInput) r.inData = buffer;
        r.inRowBytes = scenario == ShortInput ? 1 : stride;
        r.inColumnBytes = bytes;
    }
    memset(buffer, 0xAB, sizeof(buffer));
    memcpy(expected, buffer, sizeof(buffer));
    pending = output ? 2 : 1;
    if (output && (scenario == ShortOutput || scenario == BadColumn || scenario == NullOutput))
    {
        pending = 1; // Malformed buffer must remain untouched.
        return noErr;
    }
    for (int j = y; j < area.bottom; ++j)
        for (int i = x; i < area.right; ++i)
        {
            uint16 v = sample(i, j, c);
            if (output && op != 2) v = uint16((bytes == 1 ? 255 : 32768) - v);
            int offset = (j - y) * stride + (i - x) * bytes;
            memcpy(expected + offset, &v, bytes);
            if (!output) memcpy(buffer + offset, &v, bytes);
        }
    return noErr;
}

static Boolean MACPASCAL abortRequested()
{
    return (scenario == AbortInput && calls == 2) || (scenario == AbortOutput && calls == 3 * total + 4) ||
           (scenario == FinalAbort && calls == 6 * total);
}

static void MACPASCAL progress(int32 done, int32 count)
{
    assert(count == 2 * total && done == lastProgress + 1 && done * 3 == calls);
    lastProgress = done;
}

static BOOL CALLBACK inspect(HWND w, LPARAM)
{
    if (!IsWindowVisible(w)) return TRUE;
    if (GetDlgItem(w, ID_DETAIL))
    {
        wchar_t actual[256], prefix[128];
        GetDlgItemTextW(w, ID_DETAIL, actual, _countof(actual));
        swprintf_s(prefix, L"Wrote %d of %d RGB tiles. Returning %s (%d).", stop, total,
            op == 0 ? L"cancellation" : L"an injected error", op == 0 ? userCanceledErr : filterBadParameters);
        assert(!reported && !wcsncmp(actual, prefix, wcslen(prefix)));
        reported = true;
        PostMessageW(w, WM_CLOSE, 0, 0);
        return FALSE;
    }
    if (!GetDlgItem(w, ID_CONFIRM) || opened) return TRUE;
    opened = true;
    bool allowed = scenario < Selection || scenario > PartialBounds;
    assert(!IsWindowEnabled(GetDlgItem(w, IDOK)));
    assert(!!IsWindowEnabled(GetDlgItem(w, ID_CONFIRM)) == allowed);
    if (!allowed || scenario == Dismiss)
    {
        SendMessageW(w, WM_COMMAND, IDOK, 0); // Unconfirmed Run must do nothing.
        PostMessageW(w, WM_CLOSE, 0, 0);
        return FALSE;
    }
    SendDlgItemMessageW(w, ID_CASE, CB_SETCURSEL, op, 0);
    SendDlgItemMessageW(w, ID_POINT, CB_SETCURSEL, point, 0);
    SendDlgItemMessageW(w, ID_CONFIRM, BM_CLICK, 0, 0);
    assert(IsWindowEnabled(GetDlgItem(w, IDOK)));
    assert(!!IsWindowEnabled(GetDlgItem(w, ID_POINT)) == (op < 2));
    PostMessageW(GetDlgItem(w, IDOK), BM_CLICK, 0, 0);
    return FALSE;
}

static void CALLBACK tick(HWND, UINT, UINT_PTR, DWORD)
{
    if (GetTickCount() - started > 5000) ExitProcess(3);
    EnumThreadWindows(GetCurrentThreadId(), inspect, 0);
}

static void exercise(Entry entry, Scenario s, int operation, int index = 0)
{
    scenario = s;
    op = operation;
    point = index;
    const int checkpoints[2][5] = { { 1, 22, 44, 84, 88 }, { 1, 30, 59, 112, 117 } };
    total = checkpoints[bytes - 1][4];
    stop = checkpoints[bytes - 1][index];
    opened = reported = false;
    calls = lastProgress = pending = verified = 0;
    memset(&r, 0, sizeof(r));
    memset(&big, 0, sizeof(big));
    big.imageSize32.h = big.filterRect32.right = width + (s == WrongSize);
    big.imageSize32.v = big.filterRect32.bottom = height;
    if (s == PartialBounds) big.filterRect32.left = 1;
    r.bigDocumentData = &big;
    r.depth = bytes * 8;
    r.planes = s == ExtraPlane ? 4 : 3;
    r.haveMask = s == Mask;
    r.imageMode = bytes == 1 ? plugInModeRGBColor : plugInModeRGB48;
    r.filterCase = s == Selection ? filterCaseFlatImageWithSelection : filterCaseFlatImageNoSelection;
    r.advanceState = s == NoCallback ? NULL : advance;
    r.abortProc = abortRequested;
    r.progressProc = progress;
    intptr_t data = 123;
    int16 result = paramErr;
    started = GetTickCount();
    UINT_PTR timer = SetTimer(NULL, 0, 12, tick);
    assert(timer);
    entry(filterSelectorStart, &r, &data, &result);
    KillTimer(NULL, timer);
    verify();
    assert(opened && data == 123 && !r.cannotUndo);
    assert(!memcmp(&big.inRect32, &empty, sizeof(empty)) && !memcmp(&big.outRect32, &empty, sizeof(empty)) &&
           !memcmp(&big.maskRect32, &empty, sizeof(empty)));
    assert(reported == (s == Normal && op < 2));
    const int input = total * 3;
    int expectedCalls = 0, expectedWrites = 0, code = userCanceledErr;
    switch (s)
    {
    case Normal:
        expectedWrites = op < 2 ? stop * 3 : input;
        expectedCalls = input + expectedWrites;
        code = op == 0 ? userCanceledErr : op == 1 ? filterBadParameters : noErr;
        if (op >= 2) assert(lastProgress == total * 2);
        break;
    case InputError: expectedCalls = 4; code = memFullErr; break;
    case OutputError: expectedCalls = input + 5; expectedWrites = 4; code = memFullErr; break;
    case HostCancel: expectedCalls = input * 2; expectedWrites = input - 1; break;
    case AbortInput: expectedCalls = 2; break;
    case AbortOutput: expectedCalls = input + 4; expectedWrites = 4; break;
    case FinalAbort: expectedCalls = input * 2; expectedWrites = input; break;
    case ShortInput: case NullInput: expectedCalls = 1; code = filterBadParameters; break;
    case ShortOutput: case NullOutput: case BadColumn: expectedCalls = input + 1; code = filterBadParameters; break;
    case BadRange: expectedCalls = input; code = filterBadParameters; break;
    default: break;
    }
    assert(result == code && calls == expectedCalls && verified == expectedWrites);
    if (s == Normal) printf("RGB%d action %d: %d/%d RGB tiles verified, result %d\n",
        bytes * 8, op, verified / 3, total, int(result));
}

int wmain(int argc, wchar_t** argv)
{
    assert(argc == 1 || argc == 3);
    photographic = argc == 3;
    HMODULE module = LoadLibraryW(L".\\CurveWarp.8bf");
    assert(module && FindResourceW(module, MAKEINTRESOURCEW(16000), L"PiPL"));
    Entry entry = reinterpret_cast<Entry>(GetProcAddress(module, "PluginMain"));
    assert(entry);
    for (bytes = 1; bytes <= 2; ++bytes)
    {
        width = bytes == 1 ? 641 : 803;
        height = bytes == 1 ? 479 : 521;
        if (photographic)
        {
            FILE* file = NULL;
            assert(!_wfopen_s(&file, argv[bytes], L"rb"));
            size_t size = width * height * bytes * 3;
            assert(fread(photo, 1, size, file) == size && fgetc(file) == EOF);
            fclose(file);
        }
        for (int opIndex = 0; opIndex <= 1; ++opIndex)
            for (int index = 0; index < 5; ++index) exercise(entry, Normal, opIndex, index);
        if (!photographic)
            for (int s = Dismiss; s <= (bytes == 2 ? BadRange : BadColumn); ++s)
                exercise(entry, Scenario(s), 3);
        exercise(entry, Normal, 2);
        exercise(entry, Normal, 3);
    }
    FreeLibrary(module);
    puts("PASS: split transfers, checkpoints, padding, return codes and complete controls.");
}
