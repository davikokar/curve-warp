"""Independent RGB8 Catmull-Rom comparison and isolated full-size export timings."""
import subprocess
import tempfile
from pathlib import Path

import numpy as np
from PIL import Image, ImageCms
from skimage import data_dir

folder = Path(tempfile.mkdtemp(prefix="full-", dir="build"))
print(folder, flush=True)
photo = Image.open(Path(data_dir) / "astronaut.png").convert("RGB")


def trial(path):
    subprocess.run(["dotnet", "managed/EditorTests/bin/Release/net9.0-windows/CurveWarp.EditorTests.dll",
                    "--full", path], check=True)
    assert not list(folder.glob("*.tmp"))


def weights(distance):
    d = np.abs(distance)
    return np.where(d < 1, 1.5*d**3 - 2.5*d**2 + 1, -.5*d**3 + 2.5*d**2 - 4*d + 2)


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
    probes = np.fromfile(str(path)+".samples", dtype="i4,i4,f8,f8")
    x, y = np.clip(probes["f2"], 0, w-1), np.clip(probes["f3"], 0, h-1)
    expected = np.zeros((len(x), 3))
    for dy in range(-1, 3):
        for dx in range(-1, 3):
            i, j = x.astype(int)+dx, y.astype(int)+dy
            expected += (weights(x-i)*weights(y-j))[:, None]*rgb[j.clip(0,h-1), i.clip(0,w-1)]
    delta = np.abs(out[probes["f1"], probes["f0"]]-expected.clip(0,255))
    print(path.name, len(probes), "probes, maximum channel error", delta.max(), flush=True)
    assert delta.max() <= .50001


noise = folder / "noise.png"
Image.fromarray(np.random.default_rng(123).integers(256, size=(479,641,3), dtype=np.uint8)).save(noise)
compare(noise)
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
