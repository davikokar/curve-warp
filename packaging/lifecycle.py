"""Windows-only internal lifecycle exercise. No real deployment path is accepted."""
import argparse
import ctypes
from ctypes import wintypes
import json
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
from zipfile import ZipFile

from portable import (BUILD, DESKTOP, PLUGIN, FOLDERS, digest, manifest, package,
                      provenance, require, scratch, sha, source)


def snapshot(folder):
    return {p.relative_to(folder).as_posix(): sha(p)
            for p in folder.rglob("*") if p.is_file()}


class Interrupted(Exception):
    pass


def trial(previous, candidate):
    native_only = candidate == "M9.3.3"
    desktop_version = previous if native_only else candidate
    root = scratch(candidate)
    print("Disposable root", root, flush=True)
    kits = {}
    for version in (previous, candidate):
        origins = provenance(version)
        for product in ([PLUGIN] if native_only and version == candidate else FOLDERS):
            kits[version, product] = package(root, version, product, origins)
    work = root / "Saved work"
    work.mkdir()
    targets = {DESKTOP: root / "Programs/Curve Warp Desktop",
               PLUGIN: root / "Plug-ins/Davico"}
    for folder in targets.values():
        folder.parent.mkdir()
    sibling = root / "Plug-ins/Other filter.txt"
    sibling.write_bytes(b"Unrelated file")
    current = {}
    saved = {}

    def verify():
        for product, folder in targets.items():
            if product in current:
                require(snapshot(folder) == manifest(current[product], product), folder)
            else:
                require(not folder.exists(), folder)
        require(snapshot(work) == saved, "User data changed")
        require(sibling.read_bytes() == b"Unrelated file", "Sibling changed")

    def change(product, version, fault=None):
        verify()
        target = targets[product]
        parent = Path(tempfile.mkdtemp(dir=root))
        incoming, old = parent / "incoming", parent / "prior"
        if version:
            expected = manifest(version, product)
            with ZipFile(kits[version, product]) as archive:
                for name, pin in expected.items():
                    # Names come only from the pinned manifest, never ZIP metadata.
                    path = incoming / name
                    require(path.resolve().is_relative_to(incoming), path)
                    path.parent.mkdir(parents=True, exist_ok=True)
                    data = archive.read("payload/" + name)
                    require(digest(data) == pin, name)
                    path.write_bytes(data)
                    if fault == "partial":
                        raise Interrupted(fault)
            if fault == "damage":
                path.write_bytes(b"short write")
            require(snapshot(incoming) == expected, "Damaged staging area")
        if target.exists():
            target.rename(old)
        try:
            if fault == "gap":
                raise Interrupted(fault)
            if version:
                incoming.rename(target)
                if fault == "published":
                    raise Interrupted(fault)
                require(snapshot(target) == expected, "Publication mismatch")
        except Exception:
            if target.exists():
                target.rename(parent / "rejected")
            if old.exists():
                old.rename(target)
            raise
        if version:
            current[product] = version
        else:
            # Remove only manifest-owned files from the isolated retired copy.
            files = manifest(current.pop(product), product)
            require(old.resolve().parent == parent and snapshot(old) == files, old)
            for name in files:
                (old / name).unlink()
            for directory in sorted(old.rglob("*"), reverse=True):
                directory.rmdir()
            old.rmdir()
        verify()
        print("PASS", product, version or "removal", flush=True)

    def refuse(product, version, fault, reason):
        try:
            change(product, version, fault)
        except (Interrupted, ValueError) as exc:
            require(str(exc) == str(reason), exc)
        else:
            raise RuntimeError("Expected refusal: " + fault)
        print("PASS", product, fault, flush=True)

    def locked_upgrade(product):
        # Deny delete sharing on the actual disposable directory. Windows
        # must refuse the rename even though staging is complete.
        lib = ctypes.WinDLL("kernel32", use_last_error=True)
        create = lib.CreateFileW
        create.argtypes = [wintypes.LPCWSTR, wintypes.DWORD, wintypes.DWORD, ctypes.c_void_p,
                           wintypes.DWORD, wintypes.DWORD, wintypes.HANDLE]
        create.restype = wintypes.HANDLE
        lib.CloseHandle.argtypes = [wintypes.HANDLE]
        # A metadata-only handle (access 0) does not enforce this lock.
        list_directory, share_read_write, open_existing, backup_semantics = 1, 3, 3, 0x02000000
        handle = create(str(targets[product]), list_directory, share_read_write,
                        None, open_existing, backup_semantics, None)
        if handle == wintypes.HANDLE(-1).value:
            raise ctypes.WinError(ctypes.get_last_error())
        try:
            change(product, candidate)
        except PermissionError as error:
            require(error.winerror in (5, 32) and Path(error.filename) == targets[product], error)
        else:
            raise RuntimeError("Locked upgrade succeeded")
        finally:
            lib.CloseHandle(handle)
        verify()
        print("PASS", product, "locked directory, original intact", flush=True)

    def desktop(action):
        # The acceptance runner is a separate executable. Use the installed
        # private runtime in a throwaway copy, like TestDesktop.ps1.
        verify()
        runner = Path(tempfile.mkdtemp(dir=root)) / "Runtime"
        shutil.copytree(targets[DESKTOP], runner)
        require(snapshot(runner) == manifest(current[DESKTOP], DESKTOP), "Runtime copy")
        for f in (source(current[DESKTOP]) / "Acceptance").glob("CurveWarp.EditorTests.*"):
            shutil.copyfile(f, runner / f.name)
        local = dict(os.environ, PATH=os.environ["SystemRoot"] + r"\System32",
                     DOTNET_ROOT=str(root / "no-shared-runtime"))
        out = work if action == "--sampling-save" else runner.parent / "Trial"
        if action == "--sampling-open":
            shutil.copytree(work, out)
        subprocess.run([runner / "CurveWarp.EditorTests.exe", action, out],
                       cwd=runner, check=True, timeout=180, env=local)
        if action == "--sampling-open":
            files = list(out.glob("*-before.png"))
            require(len(files) == 8, "Missing session exports")
            for f in files:
                require(sha(f) == sha(f.with_name(f.name.replace("-before", "-after"))), f)
            print("PASS eight cross-version PNG replays", current[DESKTOP], flush=True)
        return out

    def bridge():
        verify()
        exe = BUILD / "M6e/x64/BridgeTest.exe"
        require(sha(exe) == "18ED0582C34FC60671AF2B2439594CCAB3DC9B93781EFAEDEA7A19ACF4062362", exe)
        subprocess.run([exe], cwd=targets[PLUGIN], check=True, timeout=180)
        verify()
        print("PASS simulated host", current[PLUGIN], flush=True)

    for p in FOLDERS:
        refuse(p, previous, "partial", "partial")
        change(p, previous)
    grid = desktop("--desktop-package") / "grid.png"
    shutil.copyfile(grid, work / "photo.png")
    saved.update(snapshot(work))
    desktop("--sampling-save")
    with ZipFile(work / "Lanczos3-False.curvewarp") as session:
        header = json.loads(session.read("manifest.json"))
        body = json.dumps(json.loads(session.read("curves.json"))["Editor"]).encode()
    with ZipFile(work / "legacy.curvewarp", "x") as legacy:
        header.update(Version=1, DataHash=digest(body))
        legacy.writestr("manifest.json", json.dumps(header))
        legacy.writestr("curves.json", body)
    saved.update(snapshot(work))
    bridge()
    for p in ([PLUGIN] if native_only else FOLDERS):
        locked_upgrade(p)
        for fault in ("partial", "damage", "gap", "published"):
            refuse(p, candidate, fault, "Damaged staging area" if fault == "damage" else fault)
            verify()
        if p == DESKTOP:
            desktop("--sampling-open")
        else:
            bridge()
        change(p, candidate)
        change(p, previous)
        change(p, candidate)
        unknown = targets[p] / "unexpected.curvewarp"
        unknown.write_bytes(b"unowned")
        refuse(p, None, "unowned removal", targets[p])
        require(unknown.read_bytes() == b"unowned", unknown)
        unknown.rename(root / (p + "-unowned.curvewarp"))
        refuse(p, None, "gap", "gap")
        verify()
    desktop("--sampling-open")
    bridge()
    change(DESKTOP, None)
    bridge()
    change(DESKTOP, desktop_version)
    change(PLUGIN, None)
    desktop("--sampling-open")
    change(DESKTOP, None)
    print("PASS both removed, saved files intact:", len(saved), flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--migration", action="store_true", help="Upgrade M9.2 to the .NET 10 candidate")
    mode.add_argument("--native", action="store_true", help="Upgrade only the M9.3.1 Photoshop filter to M9.3.3")
    args = parser.parse_args()
    if args.native:
        trial("M9.3.1", "M9.3.3")
    elif args.migration:
        trial("M9.2", "M9.3.1")
    else:
        trial("M9.1", "M9.2")
