"""RGB16 PNG round trips and native-depth sampling. Uses local OpenCV only for testing."""
import struct
import subprocess
import tempfile
import zlib
import os
from pathlib import Path

import tifffile
import cv2
import numpy as np
from PIL import Image, ImageCms
from skimage import data_dir
from interpolation_reference import check_samples

folder = Path(tempfile.mkdtemp(prefix="rgb16-", dir="build"))
print(folder, flush=True)
dll = Path("managed/EditorTests/bin") / os.getenv("CURVE_WARP_OUTPUT", "") / "Release/net10.0-windows/CurveWarp.EditorTests.dll"
profile = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()


def insert(png, name, payload):
    chunk = name + payload
    return png[:33] + struct.pack(">I", len(payload)) + chunk + struct.pack(">I", zlib.crc32(chunk)) + png[33:]


def read(path):
    with open(path, "rb") as stream:
        assert stream.read(26)[24:] == bytes([16, 2])
    data = cv2.imread(str(path), cv2.IMREAD_UNCHANGED)
    assert data.dtype == np.uint16
    return data[:, :, ::-1]


def trial(name, rgb, tagged=False):
    path = folder / name
    ok, buf = cv2.imencode(".png", rgb[:, :, ::-1])
    assert ok
    png = buf.tobytes()
    if tagged:
        png = insert(png, b"iCCP", b"sRGB\0\0" + zlib.compress(profile))
    path.write_bytes(png)
    # Keep the reference pixels, but release both encoded buffers before
    # the editor measures available memory for the 45 MP export.
    del buf, png
    subprocess.run(["dotnet", dll, "--full", path], check=True, timeout=360)
    assert not list(folder.glob("*.tmp"))
    if rgb.shape[1] >= 2000:
        image = read(str(path)+".png")
        assert image.shape == rgb.shape and not np.array_equal(image, rgb)
        if rgb.shape[1] == 8192:
            assert image[2103:3183,3011:4931].tobytes() == Path(str(path)+".region").read_bytes()
        return
    assert np.array_equal(rgb, read(str(path)+".identity.png"))
    assert rgb.tobytes() == Path(str(path)+".rgb").read_bytes()
    for suffix in [".identity.png", ".render.png", ".render.jpg"]:
        with Image.open(str(path)+suffix) as result:
            assert result.info.get("icc_profile") == (profile if tagged else None)
            if suffix.endswith("jpg"):
                assert all(q == 1 for table in result.quantization.values() for q in table)
    out = read(str(path)+".render.png")
    assert not np.array_equal(out, rgb)
    with tifffile.TiffFile(str(path)+".cross.tiff") as cross:
        assert np.array_equal(out, cross.asarray())
        assert cross.pages[0].tags.valueof(34675) == (profile if tagged else None)
    check_samples(path, rgb, out)


ramp = np.arange(257*257*3, dtype=np.uint16).reshape(257, 257, 3)
trial("ramp.png", ramp)
trial("noise.png", np.random.default_rng(16).integers(65536, size=(479, 641, 3), dtype=np.uint16))
# A photographic proxy with smooth sub-byte transitions, not a native camera capture.
photo = np.asarray(Image.open(Path(data_dir)/"astronaut.png").convert("RGB"), dtype=np.uint16)*257
trial("photo.png", cv2.resize(photo, (1537, 1023), interpolation=cv2.INTER_CUBIC), True)
subprocess.run(["dotnet", dll, "--rgb16-window", folder/"photo.png", folder/"window.png"], check=True)
png = (folder/"ramp.png").read_bytes()
for index, invalid in enumerate([png[:-12], insert(png, b"iCCP", b"broken"),
                                 insert(png, b"iCCP", b"Lab\0\0" + zlib.compress(
                                     ImageCms.ImageCmsProfile(ImageCms.createProfile("LAB")).tobytes())),
                                 insert(png, b"tRNS", bytes(6)),
                                 cv2.imencode(".png", np.zeros((257, 257), np.uint16))[1].tobytes()]):
    path = folder / f"invalid-{index}.png"
    path.write_bytes(invalid)
    subprocess.run(["dotnet", dll, "--reject16", path], check=True)
for size in [(6000, 4000), (8192, 5464)]:
    trial(str(size[0])+".png", cv2.resize(photo, size, interpolation=cv2.INTER_CUBIC))
