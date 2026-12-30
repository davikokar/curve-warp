"""RGB8 and RGB16 read-only WPF and simulated filter trials. No Photoshop or deployment."""
from pathlib import Path
import argparse
import os
import subprocess
import tempfile

import cv2
import numpy as np
from PIL import Image, ImageCms
from skimage import data_dir

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--managed-only", action="store_true", help="Skip the interactive native bridge")
args = parser.parse_args()
milestone = os.getenv("CURVE_WARP_BRIDGE", "M6c1")
build = (Path("build") / milestone / "x64").resolve()
test = Path("managed/EditorTests/bin") / os.getenv("CURVE_WARP_OUTPUT", milestone) / "Release/net10.0-windows/CurveWarp.EditorTests.dll"
icc = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()
with Image.open(Path(data_dir) / "astronaut.png") as source:
    photo = np.asarray(source.convert("RGB"))

with tempfile.TemporaryDirectory(dir=build.parent, prefix="capture-") as folder:
    for w, h in [(641, 479), (1537, 1023), (6000, 4000), (8192, 5464), (33000, 1025)]:
        print(f"RGB8 {w} x {h}", flush=True)
        pixels = cv2.resize(photo, (w, h), interpolation=cv2.INTER_CUBIC)
        # Mark the seam and partial edge tiles with asymmetric RGB values.
        pixels[::256, ::256] = (235, 17, 86)
        pixels[-1, -1] = (0, 128, 255)
        path = Path(folder).resolve() / f"{w}.raw"
        with path.open("xb") as stream:
            pixels.tofile(stream)
            if w != 33000:
                stream.write(icc)
        subprocess.run(["dotnet", test, "--capture", str(w), str(h), path], check=True, timeout=90)
        scale = min(1, 1024/w)
        rw, rh = round(w*scale), round(h*scale)
        preview = np.fromfile(str(path)+".preview", np.uint8).reshape(rh, rw, 3)
        reference = cv2.resize(pixels, (rw, rh), interpolation=cv2.INTER_AREA)
        error = cv2.absdiff(reference, preview)
        print(f"Independent area reduction: max {error.max()}, mean {error.mean():.6f}", flush=True)
        assert error.max() <= (0 if scale == 1 else 1)
        if milestone in ("M6d4", "M6e") and w < 2000:
            raw = pixels.astype(np.uint16) * 128
            raw.reshape(-1)[:32769] = np.arange(32769, dtype=np.uint16)
            path16 = path.with_suffix(".raw16")
            path16.write_bytes(raw.tobytes() + icc)
            subprocess.run(["dotnet", test, "--capture16", str(w), str(h), path16], check=True, timeout=90)
            high = ((raw.astype(np.uint32)*65535 + 16384)//32768).astype(np.uint16)
            reduced = cv2.resize(high, (rw, rh), interpolation=cv2.INTER_AREA)
            preview = np.fromfile(str(path16)+".preview", np.uint8).reshape(rh, rw, 3)
            assert cv2.absdiff(((reduced.astype(np.uint32)+128)//257).astype(np.uint8), preview).max() <= 1
        del pixels
        if not args.managed_only:
            subprocess.run([build/"BridgeTest.exe", "--photo", str(w), str(h), path],
                           cwd=build, check=True, timeout=90)
