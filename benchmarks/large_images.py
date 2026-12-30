"""Repeat M5d export with cached inspection and compare to preserved M5c.3."""
import os
from pathlib import Path
import subprocess
import tempfile

import cv2
import numpy as np
from PIL import Image, ImageCms
from skimage.data import astronaut
import tifffile as tif

fixtures = tempfile.TemporaryDirectory(prefix="large-", dir="build")
folder = Path(fixtures.name)
print(folder, flush=True)
root = Path("managed/EditorTests/bin")
dll = Path("Release/net10.0-windows/CurveWarp.EditorTests.dll")
current = root / os.environ.get("CURVE_WARP_OUTPUT", "") / dll
baseline = root / "Color/Release/net9.0-windows/CurveWarp.EditorTests.dll"
icc = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()

for alpha in (False, True):
    name = "rgba" if alpha else "rgb"
    path = folder / (name + ".tif")
    rgb = cv2.resize(astronaut().astype(np.uint16) * 257, (8192, 5464), interpolation=cv2.INTER_CUBIC)
    if alpha:
        a = np.broadcast_to(np.linspace(0, 65535, rgb.shape[1], dtype=np.uint16), rgb.shape[:2])
        rgb = np.dstack((rgb, a))
    tif.imwrite(path, rgb, photometric="rgb", extrasamples="unassalpha" if alpha else None,
                resolution=(300, 240), metadata=None, iccprofile=icc)
    del rgb
    if baseline.exists():
        print("M5c.3 uncached", flush=True)
        subprocess.run(["dotnet", baseline, "--full", path], check=True)
    print("M5d uncached", flush=True)
    test = folder / (name + "-current.tif")
    # All fixtures are local to this disposable directory.
    os.link(path, test)
    subprocess.run(["dotnet", current, "--full", test], check=True, timeout=360)
    print("M5d cached after cancellation and simulated failure", flush=True)
    subprocess.run(["dotnet", current, "--large", path], check=True)
    assert not list(folder.glob("*.tmp"))
    reference = tif.memmap(str(test) + ".tif", mode="r")
    roi = reference[2103:3183, 3011:4931]
    assert roi.tobytes() == Path(str(path) + ".roi").read_bytes()
    for suffix in [".first.tif", ".second.tif"] + ([".tif"] if baseline.exists() else []):
        with tif.TiffFile(str(path) + suffix) as file:
            page = file.pages[0]
            assert page.tags[34675].value == icc and page.resolution == (300, 240)
            assert page.shape == reference.shape
            if suffix != ".tif":
                assert len(page.dataoffsets) > 1 and max(page.databytecounts) <= 16 * 1024**2
            other = page.asarray(out="memmap")
            for y in range(0, len(reference), 128):
                assert np.array_equal(other[y:y+128], reference[y:y+128])
    with Image.open(str(path) + ".jpg") as image:
        assert image.size == (8192, 5464) and image.info["icc_profile"] == icc
        assert all(q == 1 for table in image.quantization.values() for q in table)
        image.load()
    del reference, other, roi
    print(name, "full sample, ROI, profile, JPEG and retry checks passed", flush=True)

fixtures.cleanup()
