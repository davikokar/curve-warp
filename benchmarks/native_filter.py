"""Compare x64 filter metadata and resources without invoking either plug-in."""
import argparse
import ctypes as ct
import hashlib
from pathlib import Path
import re
import struct
import subprocess


def resources(path):
    kernel = ct.WinDLL("kernel32", use_last_error=True)
    ptr = ct.c_void_p
    kernel.LoadLibraryExW.argtypes = [ct.c_wchar_p, ptr, ct.c_ulong]
    kernel.LoadLibraryExW.restype = ptr
    kernel.FindResourceW.argtypes = [ptr, ptr, ptr]
    kernel.FindResourceW.restype = ptr
    kernel.SizeofResource.argtypes = [ptr, ptr]
    kernel.LoadResource.argtypes = [ptr, ptr]
    kernel.LoadResource.restype = ptr
    kernel.LockResource.argtypes = [ptr]
    kernel.LockResource.restype = ptr
    kernel.FreeLibrary.argtypes = [ptr]
    module = kernel.LoadLibraryExW(str(path.resolve()), None, 2)  # LOAD_LIBRARY_AS_DATAFILE
    if not module:
        raise ct.WinError(ct.get_last_error())
    try:
        result = {}
        for label, number, kind in (("PiPL", 16000, ct.c_wchar_p("PIPL")), ("dialog", 101, 5)):
            item = kernel.FindResourceW(module, number, kind)
            if not item:
                raise ct.WinError(ct.get_last_error())
            size = kernel.SizeofResource(module, item)
            handle = kernel.LoadResource(module, item)
            address = kernel.LockResource(handle) if handle else None
            if not address or size <= 0:
                raise ct.WinError(ct.get_last_error())
            result[label] = ct.string_at(address, size)
        return result
    finally:
        kernel.FreeLibrary(module)


def inspect(path, dumpbin):
    data = path.read_bytes()
    offset, = struct.unpack_from("<I", data, 60)
    if data[offset:offset + 6] != b"PE\0\0\x64\x86":
        raise ValueError(f"Expected AMD64 PE at {path}")
    text = subprocess.check_output([dumpbin, "/exports", "/dependents", path], text=True)
    symbols = re.findall(r"(?m)^\s*\d+\s+[\dA-F]+\s+[\dA-F]{8}\s+(\S+)", text)
    if symbols != ["PluginMain"]:
        raise ValueError(f"Unexpected exports {symbols}")
    libraries = sorted(set(re.findall(r"(?im)^\s*([\w.\-]+\.dll)\s*$", text.lower())))
    if not libraries:
        raise ValueError("Missing dependency list")
    print(path, hashlib.sha256(data).hexdigest(), symbols, libraries)
    return resources(path), libraries


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("--dumpbin", default="dumpbin.exe")
    args = parser.parse_args()
    expected, libraries = inspect(args.baseline, args.dumpbin)
    actual, current = inspect(args.candidate, args.dumpbin)
    for label, value in expected.items():
        if value != actual[label]:
            raise ValueError(f"{label} differs")
        print("PASS", label, len(value), "bytes identical")
    if libraries != current:
        raise ValueError("Review changed dependencies")
    print("PASS AMD64, PluginMain and direct dependencies")
