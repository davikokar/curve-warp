"""Bridge failure injection in an isolated copy. Never launch Photoshop."""
import os
from pathlib import Path
import ctypes as ct
from ctypes import wintypes
import shutil
import subprocess
import tempfile
import time

release = (Path("build") / os.getenv("CURVE_WARP_BRIDGE", "M6b1") / "x64").resolve()
harness = release / "BridgeTest.exe"
with tempfile.TemporaryDirectory(prefix="bridge trial ", dir="build") as folder:
    root = Path(folder).resolve()
    shutil.copy2(release / "CurveWarp.8bf", root)
    shutil.copy2(harness, root)

    def check(fault):
        subprocess.run([root / harness.name, fault], cwd=root, timeout=28, check=True)

    check("missing")
    desktop = root / "Desktop"
    desktop.mkdir()
    shutil.copy2(harness, desktop / "CurveWarp.Desktop.exe")
    for scenario in ("wrong", "disconnect", "timeout"):
        check(scenario)
    if release.parent.name in ("M6d3", "M6d4", "M6e"):
        for scenario in ("nobegin", "stale", "latecancel"):
            check(scenario)
        print("PASS missing render start, superseded revision and cancellation after completion.")
    if release.parent.name in ("M6d2", "M6d3", "M6d4", "M6e"):
        for scenario in ("session", "revision", "stride", "length", "width", "truncated", "corrupt", "latecrash"):
            check(scenario)
        print("PASS stale session/revision, bad layout, truncated reply, corrupt pixels and late crash.")

    if release.parent.name in ("M6d4", "M6e"):
        for scenario in ("session", "revision", "stride", "length", "width", "bits", "range",
                         "truncated", "corrupt", "latecrash", "nobegin", "stale", "latecancel"):
            check("16-" + scenario)
        print("PASS RGB16 layout, sample range, integrity and interrupted transfer checks.")

    if release.parent.name == "M6e":
        for prefix in ("layer-", "layer-16-"):
            for scenario in ("session", "bits", "stride", "length", "revision", "latecancel",
                             "latecrash", "truncated", "corrupt", "disconnect"):
                check(prefix + scenario)
        check("layer-16-range")
        print("PASS malformed RGBA transfers, invalid alpha, interrupted writes and late failures.")

editor = release / "Desktop/CurveWarp.Desktop.exe"
invalid = subprocess.run([editor, "--photoshop", "invalid", "0"], timeout=8)
assert invalid.returncode != 0
print("PASS missing executable, incompatible protocol, disconnect, startup deadline and invalid launch.")

# Check the ordinary app entry point independently of the WPF component tests.
user = ct.WinDLL("user32")
with subprocess.Popen([editor]) as standalone:
    found = False

    @ct.WINFUNCTYPE(wintypes.BOOL, wintypes.HWND, wintypes.LPARAM)
    def close_own_window(handle, _):
        global found
        pid = wintypes.DWORD()
        hwnd = wintypes.HWND(handle)
        user.GetWindowThreadProcessId(hwnd, ct.byref(pid))
        if pid.value == standalone.pid and user.IsWindowVisible(hwnd):
            title = ct.create_unicode_buffer(128)
            user.GetWindowTextW(hwnd, title, len(title))
            if title.value == "Curve Warp":
                found = bool(user.PostMessageW(hwnd, 0x0010, 0, 0))  # WM_CLOSE
                return False
        return True

    try:
        for _ in range(150):
            user.EnumWindows(close_own_window, 0)
            if found or standalone.poll() is not None:
                break
            time.sleep(.1)
        assert found and standalone.wait(timeout=5) == 0
    finally:
        if standalone.poll() is None:
            standalone.kill()
print("PASS standalone startup and close.")
