"""Independent RGB8 interpolation comparisons and isolated full-size export timings."""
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


def weights(distance, method):
    d = np.abs(distance)
    if method == "Bilinear":
        return np.maximum(0, 1-d)
    if method == "Lanczos3":
        return np.sinc(d)*np.sinc(d/3)
    if method == "Mitchell":
        b = c = 1/3
        return np.where(d < 1,
                        (12-9*b-6*c)*d**3 + (-18+12*b+6*c)*d**2 + 6-2*b,
                        (-b-6*c)*d**3 + (6*b+30*c)*d**2 - (12*b+48*c)*d + 8*b+24*c)/6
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
    for method, radius in [("CatmullRom",2),("Bilinear",1),("Mitchell",2),("Lanczos3",3)]:
        if method != "CatmullRom":
            out = np.fromfile(str(path)+"."+method, np.uint8).reshape(rgb.shape)
        offsets = np.arange(1-radius, radius+1)
        i, j = x.astype(int)[:,None]+offsets, y.astype(int)[:,None]+offsets
        wx, wy = weights(x[:,None]-i,method), weights(y[:,None]-j,method)
        wx /= wx.sum(axis=1,keepdims=True)
        wy /= wy.sum(axis=1,keepdims=True)
        samples = rgb[j.clip(0,h-1)[:,:,None], i.clip(0,w-1)[:,None,:]]
        expected = np.einsum("ni,nj,nijc->nc", wy, wx, samples)
        # Test displacement before extending edge samples. A moving pixel
        # can clamp back onto its own center and still needs Mitchell filtering.
        fixed = (abs(probes["f2"]-probes["f0"])<1e-9) & (abs(probes["f3"]-probes["f1"])<1e-9)
        expected[fixed] = rgb[probes["f1"][fixed], probes["f0"][fixed]]
        delta = np.abs(out[probes["f1"], probes["f0"]]-expected.clip(0,255))
        print(path.name, method, len(probes), "probes, maximum channel error", delta.max(), flush=True)
        assert delta.max() <= .50001
        if path.name == "edge.png":
            print(method, "step undershoot / overshoot", 32-int(out.min()), int(out.max())-224)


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
