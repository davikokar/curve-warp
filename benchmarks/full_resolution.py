"""Independent RGB8 interpolation comparisons and isolated full-size export timings."""
import os
import subprocess
import tempfile
from pathlib import Path

import numpy as np
from PIL import Image, ImageCms
from skimage import data_dir
from interpolation_reference import check_samples

folder = Path(tempfile.mkdtemp(prefix="full-", dir="build"))
print(folder, flush=True)
photo = Image.open(Path(data_dir) / "astronaut.png").convert("RGB")


def trial(path):
    tests = Path("managed/EditorTests/bin") / os.getenv("CURVE_WARP_OUTPUT", "") / "Release/net10.0-windows/CurveWarp.EditorTests.dll"
    subprocess.run(["dotnet", tests,
                    "--full", path], check=True)
    assert not list(folder.glob("*.tmp"))


def compare(path):
    trial(path)
    w, h = Image.open(path).size
    rgb = np.fromfile(str(path)+".rgb", np.uint8).reshape(h, w, 3)
    assert np.array_equal(rgb, np.asarray(Image.open(str(path)+".identity.png")))
    if path.suffix == ".png":
        assert np.array_equal(rgb, np.asarray(Image.open(path)))
    image = Image.open(str(path)+".render.png")
    assert image.mode == "RGB"
    expected_info = {"icc_profile": profile} if path.name.startswith("icc.") else {}
    assert image.info == expected_info
    assert Image.open(str(path)+".identity.png").info == expected_info
    with Image.open(str(path)+".render.jpg") as jpeg:
        assert jpeg.format == "JPEG" and jpeg.size == (w, h)
        assert jpeg.info.get("icc_profile") == expected_info.get("icc_profile")
        jpeg.load()
    out = np.asarray(image)
    assert out.shape == rgb.shape and not np.array_equal(out, rgb)
    check_samples(path, rgb, out)


noise = folder / "noise.png"
Image.fromarray(np.random.default_rng(123).integers(256, size=(479,641,3), dtype=np.uint8)).save(noise)
compare(noise)
edge = folder / "edge.png"
step = np.full((479,641,3), 32, dtype=np.uint8)
step[240:] = 224
Image.fromarray(step).save(edge)
compare(edge)
jpeg = folder / "photo.jpg"
photo.resize((1537,1023)).save(jpeg)
compare(jpeg)
profile = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()
for ext in ["png", "jpg"]:
    tagged = folder / ("icc."+ext)
    photo.save(tagged, icc_profile=profile)
    compare(tagged)
rotated = folder / "orientation.reject.jpg"
exif = Image.Exif()
exif[274] = 6
photo.save(rotated, exif=exif)
trial(rotated)
for w,h in [(6000,4000), (8192,5464), (33000,2200)]:
    large = folder / f"{w}.jpg"
    photo.resize((w,h)).save(large)
    trial(large)
    assert Image.open(str(large)+".png").size == (w,h)
    if w == 8192:
        with Image.open(str(large)+".png") as saved:
            assert saved.crop((3011,2103,4931,3183)).tobytes() == Path(str(large)+".region").read_bytes()
