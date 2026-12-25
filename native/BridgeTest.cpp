#define _WIN32_WINNT 0x0601
#include "PIFilter.h"
#include "Dialog.h"
#include <assert.h>
#include <stdio.h>

typedef void (*Entry)(int16, FilterRecordPtr, intptr_t*, int16*);
enum Trial { CloseEditor, EscapeKey, EnterKey, NativeCancel, HostAbort, CopyOutput, InvertOutput, CancelOutput, ErrorOutput, PhotoApply, Crash, Missing, Wrong, Disconnect, Timeout, Invalid, Truncated, Corrupt, LateCrash, LateCancel, LockedPixels, UnknownLocks };
static Trial trial;
static HWND host, owner;
static HANDLE child;
static bool acted, diagnostic;
static DWORD start;
static Boolean MACPASCAL abortRequested() { return trial == HostAbort && acted; }
#ifdef RGB_CAPTURE
#include "CaptureTrial.h"
#ifdef RGB_OUTPUT
#include "OutputTrial.h"
#endif
#else
static OSErr MACPASCAL advance() { assert(false); return paramErr; }
#endif

static BOOL CALLBACK findEditor(HWND w, LPARAM)
{
    if (GetWindow(w, GW_OWNER) != owner || !IsWindowVisible(w)) return TRUE;
    wchar_t title[256];
    GetWindowTextW(w, title, _countof(title));
    if (!wcsstr(title, L"Curve Warp")) return TRUE;
#ifdef RGB_CAPTURE
    wchar_t expected[80];
#ifdef ACTIVE_LAYER
    swprintf_s(expected,L"%d \xD7 %d px \xB7 %s%d \xB7 M6e",width,height,channels==4 ? L"RGBA" : L"RGB",bytes*8);
#elif defined(RGB16_APPLY)
    swprintf_s(expected, L"%d \xD7 %d px \xB7 RGB%d \xB7 M6d.4", width, height,bytes*8);
#elif defined(RGB_APPLY)
    swprintf_s(expected, L"%d \xD7 %d px \xB7 RGB8 \xB7 M6d.3", width, height);
#elif defined(RGB_EDIT)
    swprintf_s(expected, L"%d \xD7 %d px \xB7 RGB8 preview only", width, height);
#else
    swprintf_s(expected, L"%d \xD7 %d px \xB7 RGB8 inspection", width, height);
#endif
    assert(wcsstr(title, expected));
#else
    assert(wcsstr(title, trial == CloseEditor ? L"641 \xD7 479 px \xB7 3 active channels \xB7 8 bits/channel" :
        L"40001 \xD7 257 px \xB7 4 active channels \xB7 16 bits/channel"));
#endif
    DWORD pid;
    GetWindowThreadProcessId(w, &pid);
    assert(pid != GetCurrentProcessId());
    child = OpenProcess(SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION |
        (trial == Crash ? PROCESS_TERMINATE : 0), FALSE, pid);
    assert(child);
#ifdef RGB_CAPTURE
    PROCESS_MEMORY_COUNTERS memory = {};
    assert(GetProcessMemoryInfo(child, &memory, sizeof(memory)));
    printf("RGB%d %d x %d, editor visible in %lu ms, editor peak %.1f MiB\n", bytes*8, width, height,
           GetTickCount()-start, memory.PeakWorkingSetSize/1048576.0);
#endif
    acted = true;
    switch (trial)
    {
    case CloseEditor: PostMessageW(w, WM_CLOSE, 0, 0); break;
    case EscapeKey: PostMessageW(w, WM_KEYDOWN, VK_ESCAPE, 1); break;
    case EnterKey:
        PostMessageW(w, WM_KEYDOWN, VK_RETURN, 1);
        PostMessageW(w, WM_KEYUP, VK_RETURN, 1);
        break;
    case NativeCancel: PostMessageW(owner, WM_COMMAND, IDCANCEL, 0); break;
#ifdef RGB_OUTPUT
    case CopyOutput: case InvertOutput: case CancelOutput: case ErrorOutput:
        worker = CreateThread(NULL,0,operate,w,0,NULL);
        assert(worker);
        break;
#endif
    case PhotoApply: break;
    case Crash: assert(TerminateProcess(child, 77)); break;
    default: assert(trial == HostAbort);
    }
    return FALSE;
}

static BOOL CALLBACK inspect(HWND w, LPARAM)
{
#ifdef ACTIVE_LAYER
    if ((trial==LockedPixels || trial==UnknownLocks) && GetWindow(w,GW_OWNER)==host)
    {
        wchar_t message[256];
        GetWindowTextW(w,message,_countof(message));
        if (wcscmp(message,L"Curve Warp - RGB inspection")) return TRUE;
        HWND label=FindWindowExW(w,NULL,L"Static",NULL);
        while (label && !GetWindowTextLengthW(label)) label=FindWindowExW(w,label,L"Static",NULL);
        assert(label);
        GetWindowTextW(label,message,_countof(message));
        assert(wcsstr(message,trial==LockedPixels ? L"Unlock transparent pixels" : L"could not confirm"));
        diagnostic=true;
        assert(PostMessageW(w,WM_CLOSE,0,0));
        return FALSE;
    }
#endif
#ifdef RGB_OUTPUT
    if (trial == CancelOutput || trial == ErrorOutput)
    {
        wchar_t message[180];
        GetWindowTextW(w, message, _countof(message));
        if (wcsstr(message,L"M6d.2 checkpoint"))
        {
            GetDlgItemTextW(w, ID_HINT, message, _countof(message));
            assert(wcsstr(message, L"3 of 6 RGB tiles") &&
                   wcsstr(message, trial==CancelOutput ? L"-128" : L"-30100"));
            checkpointSeen = true;
            assert(PostMessageW(w,WM_CLOSE,0,0));
            return FALSE;
        }
    }
#endif
    if (GetWindow(w,GW_OWNER) != host || !GetDlgItem(w, ID_HINT)) return TRUE;
    owner = w;
    assert(!IsWindowEnabled(host));
    wchar_t text[256];
    GetDlgItemTextW(w, ID_HINT, text, _countof(text));
    if (!wcsncmp(text, L"Opening", 7)) return FALSE;
    if (!wcsncmp(text, L"Editor connected", 16))
    {
        if (trial==LateCancel && !acted && GetTickCount()-start>1200)
        {
            acted=true;
            PostMessageW(w,WM_COMMAND,IDCANCEL,0);
        }
        if (!acted && trial < Missing) EnumWindows(findEditor, 0);
        return FALSE;
    }
    wprintf(L"Diagnostic: %s\n", text);
    assert((trial == Invalid && wcsstr(text,L"Invalid ")) ||
           (trial == LateCrash && wcsstr(text,L"unexpectedly")) ||
           (trial == Truncated && wcsstr(text,L"connection lost")) ||
           (trial == Crash && wcsstr(text, L"connection lost")) ||
           (trial == Missing && wcsstr(text, L"Cannot launch")) ||
           (trial == Wrong && wcsstr(text, L"Incompatible")) ||
           (trial == Disconnect && wcsstr(text, L"connection lost")) ||
           (trial == Timeout && wcsstr(text, L"timed out")));
    diagnostic = true;
    PostMessageW(w, WM_CLOSE, 0, 0);
    return FALSE;
}

static void CALLBACK tick(HWND, UINT, UINT_PTR, DWORD)
{
    if (GetTickCount() - start > (trial==PhotoApply ? 150000u : 40000u)) { printf("FAIL: dialog timeout, acted %d, trial %d\n", int(acted), int(trial)); ExitProcess(2); }
    EnumThreadWindows(GetCurrentThreadId(), inspect, 0);
}

static void run(Entry entry, Trial which)
{
    trial = which;
    acted = diagnostic = false;
    child = NULL;
    FilterRecord r = {};
    BigDocumentStruct big = {};
    PlatformData platform = {};
    platform.hwnd = reinterpret_cast<intptr_t>(host);
    r.platformData = &platform;
#ifdef RGB_CAPTURE
    prepare(r, big);
#ifdef ACTIVE_LAYER
    if (trial==LockedPixels) layerLocks=propTargetLayerLockTransparency;
    if (trial==UnknownLocks) failLockRead=true;
#endif
#ifdef RGB_OUTPUT
    writes = 0;
    checkpointSeen = false;
    worker = NULL;
    r.advanceState = outputAdvance;
    r.progressProc = outputProgress;
#endif
#else
    r.imageSize.h = 641;
    r.imageSize.v = 479;
    big.imageSize32.h = 40001;
    big.imageSize32.v = 257;
    if (trial != CloseEditor) r.bigDocumentData = &big;
    r.depth = trial == CloseEditor ? 8 : 16;
    r.planes = trial == CloseEditor ? 3 : 4;
    r.advanceState = advance;
#endif
    r.abortProc = abortRequested;
#ifndef RGB_CAPTURE
    FilterRecord original;
    BigDocumentStruct bounds;
    memcpy(&original, &r, sizeof(r));
    memcpy(&bounds, &big, sizeof(big));
#endif
    intptr_t data = 42;
    int16 result = noErr;
    start = GetTickCount();
    UINT_PTR timer = SetTimer(NULL, 0, 50, tick);
    assert(timer);
    entry(filterSelectorStart, &r, &data, &result);
    KillTimer(NULL, timer);
    int16 expected = userCanceledErr;
#ifdef RGB_OUTPUT
#ifdef RGB_APPLY
    if (trial==PhotoApply)
    {
        assert(writes==expectedRequests());
        verifyPlane();
        expected = noErr;
    }
#else
    if (worker)
    {
        assert(WaitForSingleObject(worker,3000)==WAIT_OBJECT_0);
        CloseHandle(worker);
        verifyPlane();
        bool interrupted = trial==CancelOutput || trial==ErrorOutput;
        assert(checkpointSeen==interrupted);
        assert(writes==(interrupted ? (expectedRequests()/3+1)/2*3 : expectedRequests()));
        expected = interrupted ? (trial==CancelOutput ? userCanceledErr : filterBadParameters) : noErr;
    }
#endif
    else assert(!writes);
    if (trial==Corrupt) expected = filterBadParameters;
#endif
    assert(IsWindowEnabled(host) && result == expected && data == 42);
#ifdef ACTIVE_LAYER
    if (trial==LockedPixels || trial==UnknownLocks)
    {
        assert(diagnostic && lockReads==1 && !calls && !writes && !child && !r.cannotUndo);
        printf("PASS RGBA%d %s rejected before capture and launch.\n",bytes*8,
               trial==LockedPixels ? "locked pixels" : "unavailable locks");
        return;
    }
#endif
#ifdef RGB_CAPTURE
    assert(calls == expectedRequests() && progressRows == height && !locks);
    assert(!big.inRect32.right && !big.outRect32.right && !r.cannotUndo);
#else
    assert(!memcmp(&r, &original, sizeof(r)) && !memcmp(&bounds, &big, sizeof(big)));
#endif
    if (trial==LateCancel) assert(acted);
    assert(diagnostic == (trial >= Crash && trial != Corrupt && trial != LateCancel));
    if (trial < Missing)
    {
        assert(acted && WaitForSingleObject(child, 3000) == WAIT_OBJECT_0);
        DWORD code;
        assert(GetExitCodeProcess(child, &code) && code == (trial == Crash ? 77u : 0u));
        CloseHandle(child);
    }
    printf("PASS trial %d in %lu ms\n", int(trial), GetTickCount() - start);
}

// The fault harness runs a copy of this executable in a private test directory.
static int fake(const wchar_t* id)
{
    wchar_t name[96], fault[32];
    GetEnvironmentVariableW(L"CURVE_WARP_TEST_FAULT", fault, _countof(fault));
    if (!wcscmp(fault, L"timeout")) { Sleep(30000); return 1; }
    swprintf_s(name, L"\\\\.\\pipe\\CurveWarp-%s", id);
    HANDLE pipe = CreateFileW(name, GENERIC_READ | GENERIC_WRITE, 0, NULL, OPEN_EXISTING, 0, NULL);
    assert(pipe != INVALID_HANDLE_VALUE);
    char packet[32];
    DWORD count;
    assert(ReadFile(pipe, packet, sizeof(packet), &count, NULL) && count == sizeof(packet));
#ifdef RGB_CAPTURE
    CaptureInfo info;
    assert(ReadFile(pipe, &info, sizeof(info), &count, NULL) && count == sizeof(info));
    assert(!MapViewOfFile(info.view, FILE_MAP_WRITE, 0, 0, 0));
    CloseHandle(info.view);
#endif
#ifdef RGB_OUTPUT
    Target target;
    assert(ReadFile(pipe,&target,sizeof(target),&count,NULL) && count==sizeof(target));
#endif
    char reply[] = "CW00R";
    if (wcscmp(fault, L"wrong")) memcpy(reply, packet, 4);
    assert(WriteFile(pipe, reply, 5, &count, NULL));
#ifdef RGB_OUTPUT
    if (wcscmp(fault,L"wrong") && wcscmp(fault,L"disconnect"))
    {
        if (!wcscmp(fault,L"bits")) target.bits=24;
        if (!wcscmp(fault,L"session")) ++target.session.Data1;
        if (!wcscmp(fault,L"revision")) ++target.revision;
        if (!wcscmp(fault,L"stride")) ++target.stride;
        if (!wcscmp(fault,L"length")) --target.length;
        if (!wcscmp(fault,L"width")) ++target.width;
#ifdef RGB_APPLY
        BYTE response[1+sizeof(Target)+32] = { 'P' };
        if (!wcscmp(fault,L"latecancel") || !wcscmp(fault,L"latecrash") || !wcscmp(fault,L"corrupt") || !wcscmp(fault,L"range"))
        {
            BYTE* pixels = static_cast<BYTE*>(MapViewOfFile(target.childView,FILE_MAP_WRITE,0,0,target.length));
            assert(pixels);
            memset(pixels,123,target.length);
            if (!wcscmp(fault,L"range")) pixels[target.length-1]=255;
            assert(captureDigest(pixels,target.length,response+1+sizeof(Target)));
            if (!wcscmp(fault,L"corrupt")) pixels[target.length-1]^=1;
            UnmapViewOfFile(pixels);
        }
        if (wcscmp(fault,L"nobegin")) assert(WriteFile(pipe,"B",1,&count,NULL));
        if (!wcscmp(fault,L"stale")) assert(WriteFile(pipe,"B",1,&count,NULL));
#else
        BYTE response[1+sizeof(Target)] = { 1 };
#endif
        memcpy(response+1,&target,sizeof(target));
        assert(WriteFile(pipe,response,!wcscmp(fault,L"truncated") ? 8 : sizeof(response),&count,NULL));
        if (!wcscmp(fault,L"latecrash")) return 77;
        if (!wcscmp(fault,L"latecancel"))
        {
            char command;
            assert(ReadFile(pipe,&command,1,&count,NULL) && count==1 && command=='X');
        }
    }
#endif
    CloseHandle(pipe);
    // A broken pipe must be detected even when the process remains alive.
    if (!wcscmp(fault, L"disconnect")) Sleep(30000);
    return 0;
}

#ifdef RGB16_APPLY
static void checkCaptureBudget()
{
    const UINT64 mib = 1024 * 1024;
    const UINT64 size = 8192ULL * 5464 * 6 + 588;
    const CaptureBudget budget(size);
    MEMORYSTATUSEX m = { sizeof(m) };
    // Test 15a: replay a measured prelaunch sample without exhausting the machine.
    m.ullAvailPhys = 844 * mib;
    m.ullAvailPageFile = 7890 * mib;
    assert(3 * size + 128 * mib > min(m.ullAvailPhys,m.ullAvailPageFile));
    assert(budget.fits(m));
    assert(budget.physical == 2 * size + 128 * mib && budget.commit == 3 * size + 128 * mib);
    m.ullAvailPhys = budget.physical;
    m.ullAvailPageFile = budget.commit;
    assert(budget.fits(m));
    --m.ullAvailPhys;
    assert(!budget.fits(m));
    m.ullAvailPhys = 2048 * mib;
    --m.ullAvailPageFile;
    assert(!budget.fits(m));
    assert(CaptureBudget(528*mib).commit == 1712*mib);
    printf("PASS RGB16 45 MP startup: 844 MiB RAM rejected by prior guard, accepted with %.1f MiB RAM and %.1f MiB commit minima.\n",
        budget.physical/double(mib), budget.commit/double(mib));
}

static void reopenTrial(Entry entry)
{
    width=8192; height=5464; bytes=2;
    DWORD warmHandles=0;
    SIZE_T warmPrivate=0;
    for (int i=0;i<4;i++)
    {
        MEMORYSTATUSEX m = { sizeof(m) };
        assert(GlobalMemoryStatusEx(&m));
        printf("Launch %d: %.1f MiB RAM, %.1f MiB commit available\n",
            i+1, m.ullAvailPhys/1048576.0, m.ullAvailPageFile/1048576.0);
        assert(CaptureBudget(UINT64(width)*height*6).fits(m));
        run(entry,i%2 ? CloseEditor : EscapeKey);
        PROCESS_MEMORY_COUNTERS_EX usage = {};
        DWORD handles;
        assert(GetProcessMemoryInfo(GetCurrentProcess(),reinterpret_cast<PROCESS_MEMORY_COUNTERS*>(&usage),sizeof(usage)));
        assert(GetProcessHandleCount(GetCurrentProcess(),&handles));
        printf("After exit: %lu handles, %.2f MiB host private\n",handles,usage.PrivateUsage/1048576.0);
        if (!i) { warmHandles=handles; warmPrivate=usage.PrivateUsage; }
        assert(handles <= warmHandles+2 && usage.PrivateUsage <= warmPrivate+16*1024*1024);
    }
}
#endif

int wmain(int argc, wchar_t** argv)
{
    if ((argc == 4 || (argc == 5 && (!wcscmp(argv[4], L"--edit") || !wcscmp(argv[4], L"--output") || !wcscmp(argv[4], L"--apply")))) &&
        !wcscmp(argv[1], L"--photoshop")) return fake(argv[2]);
    setvbuf(stdout, NULL, _IONBF, 0);
    HMODULE module = LoadLibraryW(L".\\CurveWarp.8bf");
    assert(module && FindResourceW(module, MAKEINTRESOURCEW(16000), L"PiPL"));
    Entry entry = reinterpret_cast<Entry>(GetProcAddress(module, "PluginMain"));
    assert(entry);
    host = CreateWindowW(L"STATIC", L"Simulated host", WS_OVERLAPPEDWINDOW, 20, 20, 800, 600,
                         NULL, NULL, GetModuleHandle(NULL), NULL);
    assert(host);
    FilterRecord empty = {};
    int16 result = noErr;
    entry(filterSelectorStart, &empty, NULL, &result);
    assert(result == paramErr);
#ifdef RGB16_APPLY
    if (argc==1) checkCaptureBudget();
    if (argc==2 && !wcscmp(argv[1],L"--reopen16"))
    {
        checkCaptureBudget();
        reopenTrial(entry);
        DestroyWindow(host);
        FreeLibrary(module);
        return 0;
    }
#endif
#ifdef RGB_CAPTURE
#ifdef RGB_APPLY
    #ifdef RGB16_APPLY
#ifdef ACTIVE_LAYER
    if (argc==5 && (!wcscmp(argv[1],L"--layer8") || !wcscmp(argv[1],L"--layer16")))
    {
        channels=4;
        bytes=!wcscmp(argv[1],L"--layer16") ? 2 : 1;
    }
#endif
    bool reapply = argc==5 && !wcscmp(argv[1],L"--reapply-photo16");
    if (reapply || (argc==5 && !wcscmp(argv[1],L"--apply-photo16"))) bytes=2;
#endif
    if (argc == 5 && (channels==4 || bytes==2 || !wcscmp(argv[1], L"--apply-photo")))
    {
        readPhoto(argv);
        returned = static_cast<BYTE*>(malloc(width*height*channels*bytes));
        assert(returned);
        run(entry,PhotoApply);
#ifdef RGB16_APPLY
        if (reapply)
        {
            // Model Undo by reading the untouched source again. Keep the previous
            // result resident as a host would for Redo until output starts.
            BYTE first[32], second[32];
            assert(captureDigest(returned,width*height*6,first));
            MEMORYSTATUSEX m = { sizeof(m) };
            assert(GlobalMemoryStatusEx(&m));
            printf("Reapply with original and result retained: %.1f MiB RAM, %.1f MiB commit available\n",
                m.ullAvailPhys/1048576.0,m.ullAvailPageFile/1048576.0);
            assert(CaptureBudget(UINT64(width)*height*6+profileSize).fits(m));
            run(entry,PhotoApply);
            assert(captureDigest(returned,width*height*6,second) && !memcmp(first,second,32));
            puts("PASS repeated RGB16 Apply with identical results.");
        }
#endif
        HANDLE file = CreateFileW(L"returned.rgb",GENERIC_WRITE,0,NULL,CREATE_NEW,0,NULL);
        assert(file!=INVALID_HANDLE_VALUE);
        DWORD written, countBytes = width*height*channels*bytes;
        assert(WriteFile(file,returned,countBytes,&written,NULL) && written==countBytes);
        CloseHandle(file);
        free(returned);
        free(photo);
        return 0;
    }
#endif
    if (argc == 5 && !wcscmp(argv[1], L"--photo"))
    {
        readPhoto(argv);
        captureTests(entry);
        run(entry, EscapeKey);
#if defined(RGB_OUTPUT) && !defined(RGB_APPLY)
        run(entry, InvertOutput);
#endif
        free(photo);
        return 0;
    }
    if (argc == 1) captureTests(entry);
#endif
    if (argc == 2)
    {
        #ifdef RGB16_APPLY
#ifdef ACTIVE_LAYER
        if (!wcsncmp(argv[1],L"layer-",6)) { channels=4; argv[1]+=6; }
#endif
        if (!wcsncmp(argv[1],L"16-",3)) { bytes=2; argv[1]+=3; }
#endif
        SetEnvironmentVariableW(L"CURVE_WARP_TEST_FAULT", argv[1]);
        if (!wcscmp(argv[1], L"missing")) run(entry, Missing);
        else if (!wcscmp(argv[1], L"wrong")) run(entry, Wrong);
        else if (!wcscmp(argv[1], L"disconnect")) run(entry, Disconnect);
        else if (!wcscmp(argv[1], L"timeout")) run(entry, Timeout);
#ifdef RGB_OUTPUT
        else if ((!wcscmp(argv[1],L"corrupt") || !wcscmp(argv[1],L"range"))) run(entry,Corrupt);
        else if (!wcscmp(argv[1],L"latecancel")) run(entry,LateCancel);
        else if (!wcscmp(argv[1],L"latecrash")) run(entry,LateCrash);
        else if (!wcscmp(argv[1],L"truncated")) run(entry,Truncated);
        else run(entry,Invalid);
#else
        else return 1;
#endif
    }
    else
    {
#ifdef RGB_OUTPUT
        outputFailures();
#ifdef RGB16_APPLY
        bytes=2;
        captureTests(entry);
        outputFailures();
#ifdef ACTIVE_LAYER
        channels=4;
        for (bytes=1;bytes<=2;++bytes)
        {
            captureTests(entry);
            outputFailures();
            layerFailures();
            run(entry,LockedPixels);
            run(entry,UnknownLocks);
            run(entry,EscapeKey);
        }
        channels=3;
        bytes=2;
#endif
        run(entry,EscapeKey);
        bytes=1;
#endif
#ifndef RGB_APPLY
        run(entry, CopyOutput);
        run(entry, InvertOutput);
        run(entry, CancelOutput);
        run(entry, ErrorOutput);
#endif
#endif
        run(entry, CloseEditor);
        run(entry, EscapeKey);
#ifndef RGB_CAPTURE
        run(entry, EnterKey);
#endif
        run(entry, NativeCancel);
        run(entry, HostAbort);
        run(entry, Crash);
        run(entry, CloseEditor);
    }
    DestroyWindow(host);
    FreeLibrary(module);
    return 0;
}
