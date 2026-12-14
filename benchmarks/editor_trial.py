"""Exercise local WPF decoding, editing, bitmap creation and RGB8 recovery."""
from pathlib import Path
import subprocess
import tempfile
import numpy as np
from PIL import Image
from skimage import data_dir
from photo_trial import distort, report

folder = Path(tempfile.mkdtemp(prefix="editor-", dir="build"))
photo = Image.open(Path(data_dir) / "astronaut.png").convert("RGB")
reference = np.asarray(photo)
image = distort(reference)
Image.fromarray(image).save(folder / "input.png")
photo.resize((1537, 1023)).save(folder / "large.jpg")
result = folder / "preview.rgb"
print(folder, flush=True)
subprocess.run(["dotnet", "managed/EditorTests/bin/Release/net9.0-windows/CurveWarp.EditorTests.dll",
                folder / "input.png", result, folder / "large.jpg"], check=True)
corrected = np.fromfile(result, dtype=np.uint8).reshape(reference.shape)
before, baseline = report("input", reference, image)
after, score = report("editor", reference, corrected)
if after >= before or score <= baseline:
    raise AssertionError("Photographic recovery regressed")
Image.fromarray(np.concatenate([image, corrected, reference], axis=1)).save(folder / "comparison.png")
