"""Independent RGBA8/16 codec, associated-color filtering and display tests."""
import os
from pathlib import Path
import struct
import subprocess
import tempfile
import zlib

import cv2
import numpy as np
from PIL import Image, ImageCms
from skimage import data_dir
import tifffile as tif
from interpolation_reference import check_samples

folder = Path(tempfile.mkdtemp(prefix="alpha-", dir="build"))
dll = Path("managed/EditorTests/bin") / os.getenv("CURVE_WARP_OUTPUT", "") / "Release/net10.0-windows/CurveWarp.EditorTests.dll"
print(folder, flush=True)
icc = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()


def png(path, rgba, profile):
    ok, encoded = cv2.imencode(".png", rgba[..., [2, 1, 0, 3]])
    assert ok
    data = encoded.tobytes()
    if profile:
        chunk = b"iCCPtest\0\0" + zlib.compress(profile)
        data = (data[:33] + struct.pack(">I", len(chunk)-4) + chunk +
                struct.pack(">I", zlib.crc32(chunk)) + data[33:])
    path.write_bytes(data)


def read(path, profile):
    if path.endswith(".png"):
        with Image.open(path) as image:
            assert image.info.get("icc_profile") == profile
        data = cv2.imread(path, cv2.IMREAD_UNCHANGED)
        assert data.shape[2] == 4
        return data[..., [2, 1, 0, 3]]
    with tif.TiffFile(path) as image:
        page = image.pages[0]
        assert len(image.pages) == 1 and page.extrasamples == (2,)
        assert page.tags.valueof(34675) == profile and page.samplesperpixel == 4
        return page.asarray()


def native(rgba):
    return rgba[..., [2, 1, 0, 3]] if rgba.dtype == np.uint8 else rgba


def trial(path, rgba, profile=None):
    tiff = path.suffix == ".tif"
    if tiff:
        tif.imwrite(path, rgba, metadata=None, extrasamples="unassalpha", iccprofile=profile,
                    compression=8, rowsperstrip=23)
    else:
        png(path, rgba, profile)
    subprocess.run(["dotnet", dll, "--full", path], check=True)
    assert not list(folder.glob("*.tmp"))
    base = str(path)
    if rgba.shape[1] >= 2000:
        out = read(base+path.suffix, profile)
        assert out.dtype == rgba.dtype and out.shape == rgba.shape and not np.array_equal(rgba, out)
        return
    identity = read(base+".identity"+path.suffix, profile)
    assert identity.dtype == rgba.dtype and np.array_equal(identity, rgba)
    assert native(rgba).tobytes() == Path(base+".rgb").read_bytes()
    out = read(base+".render"+path.suffix, profile)
    cross = read(base+(".cross.png" if tiff else ".cross.tiff"), profile)
    assert out.dtype == cross.dtype == rgba.dtype and np.array_equal(out, cross)
    assert not np.array_equal(out, rgba)
    check_samples(path, native(rgba), native(out))
    with Image.open(base+".render.jpg") as jpeg:
        assert jpeg.info.get("icc_profile") == profile and jpeg.mode == "RGB"
        assert all(q == 1 for table in jpeg.quantization.values() for q in table)
        a = out[..., 3:] / np.iinfo(rgba.dtype).max
        white = 255*(1-a) + a*out[..., :3]*(255/np.iinfo(rgba.dtype).max)
        matte = np.fromfile(base+".white", np.uint8).reshape(white.shape)
        assert np.max(np.abs(matte-white)) <= .50001
        error = np.abs(np.asarray(jpeg)-white)
        print(path.name, "JPEG vs white composite MAE", error.mean(), flush=True)
        # WIC quality 100 still subsamples chroma 4:2:0. Spatially random
        # colors are a stress case for that codec even at unit quantization.
        luma = (np.asarray(jpeg)-white) @ [.299, .587, .114]
        assert np.abs(luma).mean() < 1
        if not path.name.startswith("noise"):
            assert error.mean() < 1.5
    return out


def constant_edge(dtype):
    m = np.iinfo(dtype).max
    y, x = np.indices((513, 1107))
    # Soft red edge with saturated blue RGB stored under zero coverage.
    a = np.rint(m*np.clip((y-202+29*np.sin(x/30))/27, 0, 1)).astype(dtype)
    a[213:228, 60:100] = 1
    rgba = np.zeros((*a.shape, 4), dtype)
    rgba[a == 0, 2] = m
    rgba[a != 0, :3] = [m, m//3, 0]
    rgba[..., 3] = a
    path = folder/f"edge{m}.png"
    out = trial(path, rgba)
    size = (1024, round(a.shape[0]*1024/a.shape[1]))
    # Difference of integrals at exact fractional bin boundaries. OpenCV's
    # INTER_AREA can discard small overlaps at this particular scale.
    def average_axis(samples, count):
        n = len(samples)
        integral = np.vstack((np.zeros((1, samples.shape[1])), samples.cumsum(axis=0, dtype=float)))
        index, remainder = np.divmod(np.arange(count+1)*n, count)
        edges = integral[index] + samples[index.clip(max=n-1)]*(remainder[:, None]/count)
        return np.diff(edges, axis=0)*(count/n)
    reference = average_axis(average_axis(a, size[1]).T, size[0]).T*255/m
    preview = np.fromfile(str(path)+".preview", np.uint8).reshape(size[1], size[0], 4)
    assert np.max(np.abs(preview[..., 3]-reference)) < .501
    for suffix in ["preview", "edited"]:
        bgra = np.fromfile(str(path)+"."+suffix, np.uint8).reshape(-1, 4)
        assert np.all(bgra[bgra[:, 3] > 0, :3] == [0, 85, 255])
    assert np.all(out[out[..., 3] > 0, :3] == [m, m//3, 0])
    opacity = out[..., 3:] / m
    for background in [0, 1, [0.2, 0.8, 0.4], ((x//12+y//12)%2)[..., None]]:
        actual = opacity*(out[..., :3]/m)+(1-opacity)*background
        ideal = opacity*[1, 1/3, 0]+(1-opacity)*background
        assert np.max(np.abs(actual-ideal)) < 1e-12


photo = np.asarray(Image.open(Path(data_dir)/"astronaut.png").convert("RGB"), dtype=np.uint16)*257
rng = np.random.default_rng(189)
for dtype in [np.uint8, np.uint16]:
    m = np.iinfo(dtype).max
    constant_edge(dtype)
    data = rng.integers(m+1, size=(257, 257, 4), dtype=dtype)
    data[..., 3] = np.arange(257*257, dtype=dtype).reshape(257, 257)
    data[::11, :, 3] = 0
    trial(folder/f"noise{m}.tif", data, icc)
    rgb = cv2.resize(photo, (1537, 1023), interpolation=cv2.INTER_CUBIC)
    y, x = np.indices(rgb.shape[:2])
    opacity = np.clip((700-np.hypot(x-768, y-512))/280, 0, 1)
    rgba = np.dstack((rgb if m > 255 else rgb//257, np.rint(opacity*m))).astype(dtype)
    path = folder/("photo16.png" if m > 255 else "photo8.tif")
    trial(path, rgba, icc)
    output = folder/f"window{m}.png"
    subprocess.run(["dotnet", dll, "--rgb16-window", path, output], check=True)
    preview = cv2.imread(str(output.with_suffix(".bend-preview.png")), -1)
    assert preview.shape[2] == 4 and 0 == preview[..., 3].min() < preview[..., 3].max() == 255
    read(str(output.with_suffix(".bend-full.tiff" if m == 255 else ".bend-full.png")), icc)

for extra in ["assocalpha", "unspecified"]:
    path = folder/(extra+".tif")
    tif.imwrite(path, data, metadata=None, extrasamples=extra)
    subprocess.run(["dotnet", dll, "--reject16", path], check=True)
trial(folder/"large.tif", cv2.resize(rgba, (6000, 4000), interpolation=cv2.INTER_NEAREST), icc)
