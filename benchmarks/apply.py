"""Drive the real PhotoshopSession and editor via EditorTests in a simulated CS6 host."""
from pathlib import Path
import argparse
import os
import shutil
import subprocess
import tempfile
import time

import cv2
import numpy as np
from PIL import Image, ImageCms
from skimage import data_dir

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--large", action="store_true")
parser.add_argument("--tests", type=Path, default=Path("managed/EditorTests/bin/M6d3/Release/net9.0-windows"))
args = parser.parse_args()
build = Path("build/M6d3/x64")
sizes = [(641, 479), (1537, 1023)]
if args.large:
    sizes.extend([(6000, 4000), (8192, 5464)])
with Image.open(Path(data_dir) / "astronaut.png") as original:
    source = np.asarray(original.convert("RGB"))
icc = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()

for width, height in sizes:
    with tempfile.TemporaryDirectory(dir=build.parent, prefix="apply-") as work:
        root = Path(work).resolve()
        for name in ("CurveWarp.8bf", "BridgeTest.exe"):
            shutil.copy2(build / name, root)
        desktop = root / "Desktop"
        shutil.copytree(args.tests, desktop)
        # Only the temporary test apphost drives WPF. No automation switch ships.
        shutil.copy2(desktop / "CurveWarp.EditorTests.exe", desktop / "CurveWarp.Desktop.exe")
        pixels = cv2.resize(source, (width, height), interpolation=cv2.INTER_CUBIC)
        profile = icc if width != 641 else None
        Image.fromarray(pixels).save(root / "original.png", icc_profile=profile)
        with (root / "source.raw").open("xb") as file:
            pixels.tofile(file)
            file.write(profile or b"")
        start = time.monotonic()
        subprocess.run([root / "BridgeTest.exe", "--apply-photo", str(width), str(height), root / "source.raw"],
                       cwd=root, check=True, timeout=180)
        returned = np.fromfile(root / "returned.rgb", np.uint8).reshape(pixels.shape)
        with Image.open(root / "reference.png") as image:
            assert image.info.get("icc_profile") == profile
            reference = np.asarray(image)
        assert np.any(pixels != returned) and np.any(np.all(pixels == returned, axis=2))
        np.testing.assert_array_equal(returned, reference)
        print(f"PASS {width} x {height}, {returned.size} samples match Desktop, "
              f"{time.monotonic()-start:.2f} s including reference export.", flush=True)
