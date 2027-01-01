"""M8.1: exercise the Desktop session controls across a process restart."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
from trial_workspace import trial_folder
import zipfile

import numpy as np
from PIL import Image, ImageCms
from skimage import data_dir

runner = (Path("managed/EditorTests/bin") / os.getenv("CURVE_WARP_OUTPUT", "") /
          "Release/net10.0-windows/CurveWarp.EditorTests.dll")
root = trial_folder("sampling-")
print(root, flush=True)
profile = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()
with Image.open(Path(data_dir) / "astronaut.png") as image:
    photo = image.convert("RGB").resize((641, 479))
    photo.save(root / "photo.png", icc_profile=profile)
    photo.save(root / "source.JPEG")
    photo.save(root / "source.bmp")
    photo.convert("RGBA").save(root / "source.tiff", compression="raw")
subprocess.run(["dotnet", runner, "--sampling-save", root], check=True)

with zipfile.ZipFile(root / "Lanczos3-False.curvewarp") as z:
    manifest = json.loads(z.read("manifest.json"))
    payload = json.loads(z.read("curves.json"))
assert manifest["Version"] == 2 and payload["Interpolation"] == "lanczos3" and payload["AntiAlias"] is False


def fixture(name, version, fields):
    data = json.dumps(fields, allow_nan=False).encode()
    header = dict(manifest, Version=version, DataHash=hashlib.sha256(data).hexdigest().upper())
    with zipfile.ZipFile(root / (name + ".curvewarp"), "x") as z:
        z.writestr("manifest.json", json.dumps(header))
        z.writestr("curves.json", data)


fixture("legacy", 1, payload["Editor"])
for key in ("Interpolation", "AntiAlias"):
    fixture("bad-missing-" + key, 2, {k: v for k, v in payload.items() if k != key})
for key, value in (("Interpolation", "other"), ("Interpolation", 0), ("AntiAlias", "true")):
    fixture(f"bad-{key}-{value}", 2, {**payload, key: value})
fixture("bad-downgrade", 1, payload)
fixture("bad-upgrade", 2, payload["Editor"])
subprocess.run(["dotnet", runner, "--sampling-open", root], check=True)
with zipfile.ZipFile(root / "migrated.curvewarp") as z:
    assert json.loads(z.read("manifest.json"))["Version"] == 2
    migrated = json.loads(z.read("curves.json"))
    assert migrated["AntiAlias"] is True and migrated["Interpolation"] == "catmull-rom"
outputs = sorted(root.glob("*-before.png"))
assert len(outputs) == 8
for path in outputs:
    with Image.open(path) as a, Image.open(path.with_name(path.name.replace("-before", "-after"))) as b:
        assert a.info["icc_profile"] == b.info["icc_profile"] == profile
        assert np.array_equal(np.asarray(a), np.asarray(b)), path
print("PASS 8 cross-process export and ICC comparisons, 7 malformed files, v1 migration.")
