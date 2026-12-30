"""Flattened RGB16 TIFF integration, cross-format and independent sample checks."""
import subprocess
import tempfile
import os
from pathlib import Path

import cv2
import numpy as np
from PIL import Image, ImageCms
from skimage import data_dir
import tifffile as tif
from interpolation_reference import check_samples

folder = Path(tempfile.mkdtemp(prefix="tiff16-", dir="build"))
print(folder, flush=True)
dll = Path("managed/EditorTests/bin") / os.getenv("CURVE_WARP_OUTPUT", "") / "Release/net10.0-windows/CurveWarp.EditorTests.dll"
icc = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()
ramp = np.arange(257*257*3, dtype=np.uint16).reshape(257, 257, 3)


def read(path, profile, resolution=None):
    with tif.TiffFile(path) as file:
        assert len(file.pages) == 1
        page = file.pages[0]
        assert page.dtype == np.uint16 and page.bitspersample == 16
        assert page.samplesperpixel == 3 and page.photometric == 2 and page.planarconfig == 1
        assert page.compression == 1 and not page.extrasamples
        assert page.tags.valueof(34675) == profile
        if resolution or profile:
            assert page.resolution == (resolution or (300, 240))
        return page.asarray()


def trial(name, rgb, tagged=False, **options):
    path = folder / name
    profile = icc if tagged else None
    if name == "lzw.tif":
        assert cv2.imwrite(str(path), rgb[:, :, ::-1], [cv2.IMWRITE_TIFF_COMPRESSION, 5])
        with tif.TiffFile(path) as file:
            assert file.pages[0].compression == 5 and file.pages[0].predictor == 2
    else:
        tif.imwrite(path, rgb, metadata=None, iccprofile=profile, resolution=(300, 240), **options)
    subprocess.run(["dotnet", dll, "--full", path], check=True, timeout=360)
    assert not list(folder.glob("*.tmp"))
    if rgb.shape[1] >= 2000:
        image = read(str(path)+".tif", profile)
        assert image.shape == rgb.shape and not np.array_equal(rgb, image)
        if rgb.shape[1] == 8192:
            assert image[2103:3183, 3011:4931].tobytes() == Path(str(path)+".region").read_bytes()
        return
    assert np.array_equal(rgb, read(str(path)+".identity.tif", profile))
    assert rgb.tobytes() == Path(str(path)+".rgb").read_bytes()
    out = read(str(path)+".render.tif", profile)
    assert not np.array_equal(rgb, out)
    assert np.array_equal(out, cv2.imread(str(path)+".cross.png", -1)[:, :, ::-1])
    for suffix in [".cross.png", ".render.jpg"]:
        with Image.open(str(path)+suffix) as image:
            assert image.info.get("icc_profile") == profile
    check_samples(path, rgb, out)


trial("ramp.tif", ramp, rowsperstrip=9)
trial("motorola.TIFF", ramp, True, byteorder=">")
trial("tiles.tif", ramp, tile=(64, 64))
trial("lzw.tif", ramp)
trial("zip.tif", ramp, compression=32946)
trial("noise.tif", np.random.default_rng(17).integers(65536, size=(479, 641, 3), dtype=np.uint16), compression=8)
photo = np.asarray(Image.open(Path(data_dir)/"astronaut.png").convert("RGB"), dtype=np.uint16)*257
trial("photo.tiff", cv2.resize(photo, (1537, 1023), interpolation=cv2.INTER_CUBIC), True, compression=8)
subprocess.run(["dotnet", dll, "--rgb16-window", folder/"photo.tiff", folder/"window.png"], check=True)
read(folder/"window.bend-full.tiff", icc)

# Use a disposable copy of the prior CS6 PoC export when available.
fixture = Path("build/fixtures/before16.tif")
if fixture.is_file():
    copy = folder/"prior-cs6.tif"
    copy.write_bytes(fixture.read_bytes())
    subprocess.run(["dotnet", dll, "--full", copy], check=True)
    with tif.TiffFile(fixture) as source:
        original = source.asarray()
        page = source.pages[0]
        identity = str(copy)+".identity.tif"
        assert np.array_equal(original, read(identity, page.tags.valueof(34675), page.resolution))
        assert np.array_equal(read(str(copy)+".render.tif", page.tags.valueof(34675), page.resolution),
                              cv2.imread(str(copy)+".cross.png", -1)[:, :, ::-1])
        print("Prior CS6 fixture matched", original.size, "channel samples", flush=True)

invalid = folder/"invalid.tif"
for data, options in [
        (ramp.astype(np.uint8), {}),
        (ramp.astype(np.int16), {}),
        (ramp[:, :, 0], {}),
        (np.dstack([ramp, ramp[:, :, 0]]), {"extrasamples": "assocalpha"}),
        (np.stack([ramp, ramp]), {"photometric": "rgb"}),
        (ramp.transpose(2, 0, 1), {"planarconfig": "separate", "photometric": "rgb"}),
        (ramp, {"bigtiff": True}),
        (ramp, {"iccprofile": b"broken"}),
        (ramp, {"iccprofile": ImageCms.ImageCmsProfile(ImageCms.createProfile("LAB")).tobytes()}),
        (ramp, {"extratags": [(274, "H", 1, 6, False)]}),
        (ramp, {"extratags": [(37724, 7, 8, b"LayerTag", False)]})]:
    tif.imwrite(invalid, data, metadata=None, **options)
    subprocess.run(["dotnet", dll, "--reject16", invalid], check=True)
raw = (folder/"ramp.tif").read_bytes()
with tif.TiffFile(folder/"ramp.tif") as file:
    tags = file.pages[0].tags
    offsets = tags[273].valueoffset
    compression = tags[259].offset+8
    width_tag = tags[256].offset
for damaged in [raw[:offsets]+bytes([255])*4+raw[offsets+4:],
                raw[:compression]+bytes([7, 0])+raw[compression+2:],
                raw[:width_tag]+bytes([74, 1])+raw[width_tag+2:],
                raw[:-1], raw[:4]+bytes([255])*4+raw[8:], raw[:9]]:
    invalid.write_bytes(damaged)
    subprocess.run(["dotnet", dll, "--reject16", invalid], check=True)
for size in [(6000, 4000), (8192, 5464)]:
    trial(str(size[0])+".tif", cv2.resize(photo, size, interpolation=cv2.INTER_CUBIC), True)
