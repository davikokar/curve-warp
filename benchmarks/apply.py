"""Drive the real PhotoshopSession and editor via EditorTests in a simulated CS6 host."""
from pathlib import Path
import argparse
import hashlib
import os
import shutil
import struct
import zlib
import subprocess
import tempfile
import time

import cv2
import numpy as np
from PIL import Image, ImageCms
from skimage import data_dir

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--layers", action="store_true", help="Exercise editable transparency on an offset layer")
parser.add_argument("--large", action="store_true")
parser.add_argument("--reapply16", action="store_true",
                    help="Run only 45 MP RGB16 twice in one simulated host with the original restored")
parser.add_argument("--tests", type=Path)
parser.add_argument("--compare-tests", type=Path,
                    help="Also run a prior editor test build and require identical returned samples")
parser.add_argument("--compare-filter", type=Path,
                    help="Repeat with a prior .8bf using the same test host and compare all samples")
parser.add_argument("--depth", type=int, choices=[8, 16])
parser.add_argument("--build", default=os.getenv("CURVE_WARP_BRIDGE", "M6d3"))
args = parser.parse_args()
if args.compare_tests and args.compare_filter:
    parser.error("Compare only one of the editor or filter at a time")
if args.reapply16 and (args.depth == 8 or args.large or args.layers):
    parser.error("--reapply16 is a separate RGB16 trial")
build = Path("build") / args.build / "x64"
tests = args.tests or Path("managed/EditorTests/bin") / args.build / "Release/net10.0-windows"
depths = [args.depth] if args.depth else ([8, 16] if args.build in ("M6d4", "M6e") else [8])
sizes = [(641, 479), (1537, 1023)]
if args.large:
    sizes.extend([(6000, 4000), (8192, 5464)])
if args.reapply16:
    depths, sizes = [16], [(8192, 5464)]
with Image.open(Path(data_dir) / "astronaut.png") as original:
    source = np.asarray(original.convert("RGB"))
icc = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()

def with_alpha(rgb, maximum):
    h, w = rgb.shape[:2]
    rgba = np.empty((h, w, 4), dtype=rgb.dtype)
    rgba[:, :, :3] = rgb
    # Hidden RGB, straight fractional coverage and opaque regions across tile boundaries.
    y, x = np.ogrid[:h, :w]
    rgba[:, :, 3] = (np.clip((x + 3*y) % 181 - 48, 0, 80) * maximum + 40) // 80
    return rgba


def swap_rb(image):
    if image.shape[2] == 3:
        return image[:, :, ::-1]
    return cv2.cvtColor(image, cv2.COLOR_RGBA2BGRA)


def write16(path, raw, profile):
    # Reference starts from the same CS6 samples, expanded to the file range.
    lut = ((np.arange(32769, dtype=np.uint32)*65535 + 16384)//32768).astype(np.uint16)
    full = lut[raw]
    ok, encoded = cv2.imencode(".png", swap_rb(full))
    assert ok
    with path.open("xb") as f:
        f.write(encoded[:33])
        if profile:
            data = b"sRGB\0\0" + zlib.compress(profile)
            f.write(struct.pack(">I", len(data)) + b"iCCP" + data +
                    struct.pack(">I", zlib.crc32(b"iCCP" + data)))
        f.write(encoded[33:])


def trial(width, height, depth, runner, plugin):
    with tempfile.TemporaryDirectory(dir=build.parent, prefix="apply-") as work:
        root = Path(work).resolve()
        shutil.copy2(plugin, root / "CurveWarp.8bf")
        shutil.copy2(build / "BridgeTest.exe", root)
        desktop = root / "Desktop"
        shutil.copytree(runner, desktop)
        # Only the temporary test apphost drives WPF. No automation switch ships.
        shutil.copy2(desktop / "CurveWarp.EditorTests.exe", desktop / "CurveWarp.Desktop.exe")
        profile = icc if width != 641 else None
        if depth == 16:
            pixels = cv2.resize(source.astype(np.uint16)*257, (width, height), interpolation=cv2.INTER_CUBIC)
            lut = ((np.arange(65536, dtype=np.uint32)*32768 + 32767)//65535).astype(np.uint16)
            for y in range(0, height, 128):
                pixels[y:y+128] = lut[pixels[y:y+128]]
            pixels.reshape(-1)[:32769] = np.arange(32769, dtype=np.uint16)
            pixels[-1, -1] = (1, 16384, 32768)
            if args.layers:
                pixels = with_alpha(pixels, 32768)
            write16(root / "original.png", pixels, profile)
        else:
            pixels = cv2.resize(source, (width, height), interpolation=cv2.INTER_CUBIC)
            if args.layers:
                pixels = with_alpha(pixels, 255)
            Image.fromarray(pixels).save(root / "original.png", icc_profile=profile)
        with (root / "source.raw").open("xb") as file:
            pixels.tofile(file)
            file.write(profile or b"")
        del pixels
        start = time.monotonic()
        command = "--apply-photo16" if depth == 16 else "--apply-photo"
        if args.layers:
            command = f"--layer{depth}"
        env = os.environ.copy()
        if args.reapply16:
            command = "--reapply-photo16"
            env["CURVE_WARP_TEST_REAPPLY"] = "1"
        subprocess.run([root / "BridgeTest.exe", command, str(width), str(height), root / "source.raw"],
                       cwd=root, env=env, check=True, timeout=360 if args.reapply16 else 180)
        if args.reapply16:
            subprocess.run([desktop / "CurveWarp.EditorTests.exe", "--apply-reference"],
                           cwd=root, check=True, timeout=180)
        shape = (height, width, 4 if args.layers else 3)
        dtype = np.uint16 if depth == 16 else np.uint8
        pixels = np.memmap(root / "source.raw", dtype, "r", shape=shape)
        returned = np.memmap(root / "returned.rgb", dtype, "r", shape=shape)
        assert returned.nbytes == (root / "returned.rgb").stat().st_size
        with Image.open(root / "reference.png") as image:
            assert image.info.get("icc_profile") == profile
        reference = swap_rb(cv2.imread(str(root / "reference.png"), cv2.IMREAD_UNCHANGED))
        assert reference.dtype == dtype and reference.shape == shape
        changed = unchanged = False
        for y in range(0, height, 128):
            expected = reference[y:y+128]
            if depth == 16:
                expected = lut[expected]
            np.testing.assert_array_equal(returned[y:y+128], expected)
            changed |= np.any(pixels[y:y+128] != expected)
            unchanged |= np.any(np.all(pixels[y:y+128] == expected, axis=2))
        assert changed and unchanged
        if args.layers:
            alpha = returned[:, :, 3].copy()
            assert np.any(alpha != pixels[:, :, 3]) and np.any(alpha == 0)
            assert np.any((alpha > 0) & (alpha < (255 if depth == 8 else 32768)))
            print("PASS offset layer, straight alpha and hidden colors", flush=True)
        print(f"PASS RGB{depth} {width} x {height}, {returned.size} samples match Desktop, "
              f"{time.monotonic()-start:.2f} s including reference export.", flush=True)
        fingerprint = hashlib.sha256(returned).hexdigest() if args.compare_tests or args.compare_filter else None
        del returned, pixels
        return fingerprint


for depth in depths:
    for size in sizes:
        actual = trial(*size, depth, tests, build / "CurveWarp.8bf")
        if args.compare_tests or args.compare_filter:
            prior = trial(*size, depth, args.compare_tests or tests, args.compare_filter or build / "CurveWarp.8bf")
            if actual != prior:
                raise AssertionError(f"Different host samples: {actual} vs {prior}")
            print(f"PASS prior build comparison RGB{depth} {size}, SHA-256 {actual}", flush=True)
