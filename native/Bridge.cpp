#define _WIN32_WINNT 0x0601
#include "PIFilter.h"
#include "Dialog.h"
#ifdef RGB_CAPTURE
#include "Capture.h"
#endif
#ifdef RGB_OUTPUT
#include "Output.h"
#endif
#include <objbase.h>
#include <sddl.h>
#include <stdio.h>

extern "C" IMAGE_DOS_HEADER __ImageBase;
static_assert(sizeof(void*) == 8, "x64 only");

// One local, byte-mode pipe per invocation. No inherited handles or remote clients.
static HANDLE createPipe(const wchar_t* name)
{
    HANDLE token;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token)) return NULL;
    BYTE info[sizeof(TOKEN_USER) + SECURITY_MAX_SID_SIZE];
    DWORD bytes;
    BOOL ok = GetTokenInformation(token, TokenUser, info, sizeof(info), &bytes);
    CloseHandle(token);
    LPWSTR sid;
    if (!ok || !ConvertSidToStringSidW(reinterpret_cast<TOKEN_USER*>(info)->User.Sid, &sid))
        return NULL;
    wchar_t acl[256];
    swprintf_s(acl, L"D:P(A;;GA;;;%s)", sid);
    LocalFree(sid);
    PSECURITY_DESCRIPTOR descriptor;
    if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(acl, SDDL_REVISION_1, &descriptor, NULL))
        return NULL;
    SECURITY_ATTRIBUTES security = { sizeof(security), descriptor, FALSE };
    HANDLE pipe = CreateNamedPipeW(name, PIPE_ACCESS_DUPLEX | FILE_FLAG_FIRST_PIPE_INSTANCE,
        PIPE_TYPE_BYTE | PIPE_NOWAIT | PIPE_REJECT_REMOTE_CLIENTS, 1, 256, 256, 0, &security);
    LocalFree(descriptor);
    return pipe == INVALID_HANDLE_VALUE ? NULL : pipe;
}

struct Metadata
{
    char version[4];
    int width, height, planes, depth;
    DWORD host;
    HWND owner;
};
static_assert(sizeof(Metadata) == 32, "CW01 packet size");

struct Bridge
{
    Metadata image;
#ifdef RGB_CAPTURE
    Capture capture;
#endif
    TestAbortProc abort;
    HANDLE pipe, job, process;
    DWORD child;
    ULONGLONG started, stopping;
    bool connected, ready, failed, polling;
#ifdef RGB_OUTPUT
    Output output;
#ifdef RGB_APPLY
    DWORD attempts;
    char reply[6 + sizeof(Target) + 32];
#else
    char reply[6 + sizeof(Target)];
#endif
    ULONGLONG finishing;
#else
    char reply[6];
#endif
    DWORD used;

    ~Bridge() { release(); }

    void release()
    {
#ifdef RGB_CAPTURE
        capture.release();
#endif
        if (pipe) CloseHandle(pipe);
        if (job) CloseHandle(job); // Kill only this invocation's editor on failure.
        if (process) CloseHandle(process);
        pipe = job = process = NULL;
    }

    const wchar_t* launch()
    {
        GUID id;
        wchar_t session[40], name[96], exe[MAX_PATH], command[MAX_PATH + 100];
        if (FAILED(CoCreateGuid(&id)) || !StringFromGUID2(id, session, _countof(session)))
            return L"Could not create a session ID.";
        swprintf_s(name, L"\\\\.\\pipe\\CurveWarp-%s", session);
#ifdef RGB_OUTPUT
        output.target.session = id;
#endif
        pipe = createPipe(name);
        if (!pipe) return L"Could not create a private local connection.";

        DWORD n = GetModuleFileNameW(reinterpret_cast<HMODULE>(&__ImageBase), exe, MAX_PATH);
        const wchar_t suffix[] = L"Desktop\\CurveWarp.Desktop.exe";
        if (!n || n >= MAX_PATH || !wcsrchr(exe, L'\\')) return L"Invalid filter location.";
        wchar_t* tail = wcsrchr(exe, L'\\') + 1;
        if (tail - exe + _countof(suffix) > MAX_PATH) return L"Editor path too long.";
        wcscpy_s(tail, MAX_PATH - (tail - exe), suffix);
        swprintf_s(command, L"\"%s\" --photoshop %s %lu", exe, session, image.host);
#ifdef RGB_APPLY
        wcscat_s(command, L" --apply");
#elif defined(RGB_OUTPUT)
        wcscat_s(command, L" --output");
#elif defined(RGB_EDIT)
        wcscat_s(command, L" --edit");
#endif

        job = CreateJobObjectW(NULL, NULL);
        JOBOBJECT_EXTENDED_LIMIT_INFORMATION limits = {};
        limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        if (!job || !SetInformationJobObject(job, JobObjectExtendedLimitInformation, &limits, sizeof(limits)))
            return L"Could not manage the editor lifetime.";
        STARTUPINFOW si = { sizeof(si) };
        PROCESS_INFORMATION pi = {};
        if (!CreateProcessW(exe, command, NULL, NULL, FALSE, CREATE_SUSPENDED, NULL, NULL, &si, &pi))
            return L"Cannot launch Desktop\\CurveWarp.Desktop.exe beside the filter.";
        process = pi.hProcess;
        child = pi.dwProcessId;
        bool ok = AssignProcessToJobObject(job, process) && ResumeThread(pi.hThread) != DWORD(-1);
        CloseHandle(pi.hThread);
        if (!ok)
        {
            TerminateProcess(process, 1);
            return L"Cannot supervise the editor process.";
        }
        started = GetTickCount64();
        return NULL;
    }

    void error(const wchar_t* reason)
    {
        failed = true;
        KillTimer(image.owner, 1);
        release();
        SetDlgItemTextW(image.owner, ID_HINT, reason);
        SetDlgItemTextW(image.owner, IDCANCEL, L"Close");
    }

    void cancel()
    {
        if (failed || !ready) { EndDialog(image.owner, IDCANCEL); return; }
        if (stopping) return;
        stopping = GetTickCount64();
        DWORD sent;
        if (!WriteFile(pipe, "X", 1, &sent, NULL) || sent != 1)
            EndDialog(image.owner, IDCANCEL);
    }

    void poll()
    {
        if (!stopping && abort && abort()) { cancel(); return; }
        ULONGLONG now = GetTickCount64();
        bool exited = WaitForSingleObject(process, 0) == WAIT_OBJECT_0;
        if (stopping && now - stopping > 3000) { EndDialog(image.owner, IDCANCEL); return; }
        if (!ready && now - started > 15000) { error(L"Editor startup timed out."); return; }
        if (!connected)
        {
            if (!ConnectNamedPipe(pipe, NULL) && GetLastError() != ERROR_PIPE_CONNECTED)
            {
                DWORD status = GetLastError();
                if (exited || status != ERROR_PIPE_LISTENING)
                {
                    DWORD code = 0;
                    GetExitCodeProcess(process, &code);
                    wchar_t detail[120];
                    swprintf_s(detail, L"Editor failed to connect (pipe %lu, process 0x%08lX).", status, code);
                    error(detail);
                }
                return;
            }
            DWORD peer, sent;
            if (!GetNamedPipeClientProcessId(pipe, &peer) || peer != child ||
                !WriteFile(pipe, &image, sizeof(image), &sent, NULL) || sent != sizeof(image))
            {
                error(L"Cannot verify the editor connection.");
                return;
            }
#ifdef RGB_CAPTURE
            if (!capture.send(process, pipe))
            {
                error(L"Could not share the read-only RGB capture.");
                return;
            }
#endif
#ifdef RGB_OUTPUT
            if (!output.send(process, pipe, capture.info, image.width, image.height))
            {
                error(L"Cannot allocate Photoshop output.");
                return;
            }
#endif
            connected = true;
        }
        bool complete = used == sizeof(reply) || (used == 6 && reply[5] == 'C');
        if (!complete)
        {
            DWORD available = 0, received = 0;
            DWORD wanted = DWORD(sizeof(reply)) - used;
#ifdef RGB_APPLY
            // A begin byte freezes a new revision. Never consume a following
            // retry or completion as part of the same command.
            if (used < 6) wanted = 6 - used;
#endif
            if (!PeekNamedPipe(pipe, NULL, 0, NULL, &available, NULL) ||
                (!available && exited) ||
                (available && !ReadFile(pipe, reply + used, wanted, &received, NULL)))
            {
                error(L"Editor connection lost. No output was requested.");
                return;
            }
            used += received;
            if (!ready && used >= 5)
            {
                if (memcmp(reply, image.version, 4) || reply[4] != 'R') { error(L"Incompatible editor protocol."); return; }
                ready = true;
                SetDlgItemTextW(image.owner, ID_HINT, L"Editor connected. Cancel here or in Curve Warp.");
            }
#ifdef RGB_APPLY
            if (used >= 6)
            {
                if (reply[5] == 'B')
                {
                    if (++attempts == 0) { error(L"Invalid Apply revision."); return; }
                    output.target.revision = attempts;
                    used = 5;
                    return;
                }
                if (!finishing) finishing = now;
                if (reply[5] == 'C') complete = true;
                else if (reply[5] != 'P' || !attempts ||
                         (used == sizeof(reply) && memcmp(reply+6,&output.target,sizeof(Target))))
                {
                    error(L"Invalid photographic output descriptor.");
                    return;
                }
                else if (used == sizeof(reply))
                {
                    memcpy(output.digest,reply+6+sizeof(Target),sizeof(output.digest));
                    complete = true;
                }
            }
#elif defined(RGB_OUTPUT)
            if (used >= 6)
            {
                if (!finishing) finishing = now;
                if (reply[5] == 'C' && used == 6) complete = true;
                else if (reply[5] < 1 || reply[5] > 4 ||
                         (used == sizeof(reply) && memcmp(reply+6, &output.target, sizeof(Target))))
                {
                    error(L"Invalid diagnostic output descriptor.");
                    return;
                }
                else complete = used == sizeof(reply);
            }
#else
            if (used == sizeof(reply))
            {
                if (reply[5] != 'C') { error(L"Invalid editor response."); return; }
                complete = true;
                if (!stopping) stopping = now;
            }
#endif
        }
#ifdef RGB_OUTPUT
        if (finishing && now - finishing > 5000) { error(L"Editor completion timed out."); return; }
#endif
        if (exited && complete)
        {
            DWORD code;
            if (GetExitCodeProcess(process, &code) && code == 0)
            {
#ifdef RGB_OUTPUT
                DWORD extra = 0;
                if (PeekNamedPipe(pipe, NULL, 0, NULL, &extra, NULL) && extra)
                    error(L"Invalid editor output length.");
                else if (!stopping && reply[5] != 'C') EndDialog(image.owner, IDOK);
                else
#endif
                    EndDialog(image.owner, IDCANCEL);
            }
            else error(L"Editor exited unexpectedly.");
        }
    }
};

static INT_PTR CALLBACK dialog(HWND window, UINT msg, WPARAM wp, LPARAM lp)
{
    Bridge* b = reinterpret_cast<Bridge*>(GetWindowLongPtrW(window, DWLP_USER));
    if (msg == WM_INITDIALOG)
    {
        b = reinterpret_cast<Bridge*>(lp);
        SetWindowLongPtrW(window, DWLP_USER, lp);
        b->image.owner = window;
        const wchar_t* failure = b->launch();
        if (failure) b->error(failure);
        else if (!SetTimer(window, 1, 40, NULL)) b->error(L"Cannot monitor the editor.");
        return TRUE;
    }
    if (!b) return FALSE;
    if (msg == WM_TIMER && wp == 1 && !b->polling && !b->failed)
    {
        b->polling = true;
        b->poll();
        b->polling = false;
        return TRUE;
    }
    if (msg == WM_CLOSE || (msg == WM_COMMAND && LOWORD(wp) == IDCANCEL))
    {
        b->cancel();
        return TRUE;
    }
    return FALSE;
}

#if defined(RGB_OUTPUT) && !defined(RGB_APPLY)
static INT_PTR CALLBACK checkpoint(HWND window, UINT msg, WPARAM wp, LPARAM lp)
{
    if (msg == WM_INITDIALOG)
    {
        SetWindowTextW(window, L"Curve Warp - M6d.2 checkpoint");
        SetDlgItemTextW(window, ID_HINT, reinterpret_cast<const wchar_t*>(lp));
        SetDlgItemTextW(window, IDCANCEL, L"Close");
        return TRUE;
    }
    if (msg == WM_CLOSE || (msg == WM_COMMAND && LOWORD(wp) == IDCANCEL))
        return EndDialog(window, IDCANCEL);
    return FALSE;
}
#endif

// FR-HOST-013. Only validated output can return success.
extern "C" __declspec(dllexport) void PluginMain(int16 selector, FilterRecordPtr r, intptr_t*, int16* result)
{
    if (!result) return;
    *result = paramErr;
    if (selector == filterSelectorAbout || selector == filterSelectorParameters ||
        selector == filterSelectorPrepare || selector == filterSelectorFinish)
    {
        *result = noErr;
        return;
    }
    if (selector != filterSelectorStart || !r) return;
    const BigDocumentStruct* big = r->bigDocumentData;
    int width = big ? big->imageSize32.h : r->imageSize.h;
    int height = big ? big->imageSize32.v : r->imageSize.v;
    if (width <= 0 || height <= 0 || r->planes <= 0 || (r->depth != 8 && r->depth != 16)) return;
    const PlatformData* platform = static_cast<const PlatformData*>(r->platformData);
    HWND owner = platform ? reinterpret_cast<HWND>(platform->hwnd) : NULL;
    Bridge b = {};
    Metadata packet = { {'C','W','0','1'}, width, height, r->planes, r->depth, GetCurrentProcessId(), NULL };
    b.image = packet;
#ifdef RGB_CAPTURE
#ifdef RGB_APPLY
#ifdef ACTIVE_LAYER
    b.image.version[3] = '6';
#elif defined(RGB16_APPLY)
    b.image.version[3] = '5';
#else
    b.image.version[3] = '4';
#endif
#elif defined(RGB_OUTPUT)
    b.image.version[3] = '3';
#else
    b.image.version[3] = '2';
#endif
    const wchar_t* reason = NULL;
#ifdef ACTIVE_LAYER
    if (!big) return;
    const VRect bounds = big->filterRect32;
#endif
    *result = b.capture.read(*r, reason);
    if (*result)
    {
        if (reason && *result != userCanceledErr)
        {
            MessageBoxW(owner, reason, L"Curve Warp - RGB inspection", MB_OK | MB_ICONINFORMATION);
            *result = userCanceledErr;
        }
        return;
    }
#ifdef ACTIVE_LAYER
    b.image.width = bounds.right-bounds.left;
    b.image.height = bounds.bottom-bounds.top;
    b.image.planes = captureChannels(*r);
#endif
    *result = paramErr;
#endif
    b.abort = r->abortProc;
    INT_PTR action = DialogBoxParamW(reinterpret_cast<HINSTANCE>(&__ImageBase), MAKEINTRESOURCEW(ID_PROBE),
        owner, dialog, reinterpret_cast<LPARAM>(&b));
    if (action == IDCANCEL) *result = userCanceledErr;
#ifdef RGB_OUTPUT
    if (action == IDOK)
    {
#ifdef ACTIVE_LAYER
        // Output::publish revalidates the target, including the current layer locks.
        if (!r->bigDocumentData || memcmp(&bounds,&r->bigDocumentData->filterRect32,sizeof(bounds)) ||
            b.image.planes!=captureChannels(*r) || b.image.depth!=r->depth) return;
#endif
        *result = b.output.publish(*r, b.capture.mapping, b.reply[5]);
#ifndef RGB_APPLY
        if (b.output.interrupted)
        {
            int total = ((width+255)/256)*((height+255)/256);
            wchar_t message[160];
            swprintf_s(message, L"Wrote %d of %d RGB tiles. Returning %d. Check rollback without Undo.",
                       (total+1)/2, total, int(*result));
            DialogBoxParamW(reinterpret_cast<HINSTANCE>(&__ImageBase), MAKEINTRESOURCEW(ID_PROBE),
                owner, checkpoint, reinterpret_cast<LPARAM>(message));
        }
#endif
    }
#endif
}
