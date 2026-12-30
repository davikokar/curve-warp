"""Exercise local WPF decoding, editing, bitmap creation and RGB8 recovery."""
from pathlib import Path
import os
import subprocess
import tempfile
import numpy as np
from PIL import Image, ImageCms
from skimage import data_dir
from photo_trial import distort, report

folder = Path(tempfile.mkdtemp(prefix="editor-", dir="build"))
photo = Image.open(Path(data_dir) / "astronaut.png").convert("RGB")
reference = np.asarray(photo)
image = distort(reference)
Image.fromarray(image).save(folder / "input.png")
profile = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()
exif = Image.Exif()
exif[274] = 1
exif[34665] = {40961: 1}  # EXIF sRGB alongside an embedded ICC profile
photo.resize((1537, 1023)).save(folder / "large.jpg", icc_profile=profile, exif=exif)
result = folder / "preview.rgb"
print(folder, flush=True)
tests = Path("managed/EditorTests/bin") / os.getenv("CURVE_WARP_OUTPUT", "") / "Release/net10.0-windows/CurveWarp.EditorTests.dll"
subprocess.run(["dotnet", tests,
                folder / "input.png", result, folder / "large.jpg"], check=True)
for suffix in ("bend-full", "full", "reopened"):
    with Image.open(folder / f"preview.{suffix}.png") as saved:
        assert saved.size == (1537, 1023) and saved.info.get("icc_profile") == profile
        saved.verify()
with Image.open(folder / "preview.bend-full.JPEG") as jpg:
    assert jpg.format == "JPEG" and jpg.size == (1537, 1023) and jpg.info.get("icc_profile") == profile
    # At quality 100 the Windows JPEG encoder uses unit quantization steps.
    assert jpg.quantization and all(set(table) == {1} for table in jpg.quantization.values())
    ref = np.asarray(Image.open(folder / "preview.bend-full.png"))
    error, similarity = report("JPEG vs lossless export", ref, np.asarray(jpg))
    assert error < 4 and similarity > .95
corrected = np.fromfile(result, dtype=np.uint8).reshape(reference.shape)
for method in ("Bilinear", "CatmullRom", "Mitchell", "Lanczos3"):
    rendered = np.fromfile(str(result)+"."+method, dtype=np.uint8).reshape(reference.shape)
    error, similarity = report(method, reference, rendered)
    assert similarity > .95 and error < 4
    if method == "Bilinear":
        assert np.array_equal(rendered, corrected)
before, baseline = report("input", reference, image)
after, score = report("editor", reference, corrected)
if after >= before or score <= baseline:
    raise AssertionError("Photographic recovery regressed")
Image.fromarray(np.concatenate([image, corrected, reference], axis=1)).save(folder / "comparison.png")
