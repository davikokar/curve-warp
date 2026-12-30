"""Compare alias suppression, transverse detail and photographic area averages."""
import os
from pathlib import Path
import subprocess
import tempfile

import numpy as np
from PIL import Image
from skimage import data_dir
from photo_trial import report

folder = Path(tempfile.mkdtemp(prefix="anti-alias-", dir="build"))
print(folder, flush=True)
y, x = np.indices((512, 512))
stripes = np.rint(128 + 100*np.sin(2*np.pi*np.stack(
    [.32*x, .32*y, .22*(x+y)], axis=-1))).astype(np.uint8)
photo = np.asarray(Image.open(Path(data_dir) / "astronaut.png").convert("RGB"))
photo.tofile(folder / "photo.rgb")
stripes.tofile(folder / "stripes.rgb")
subprocess.run(["dotnet", Path("managed/Trials/bin") / os.getenv("CURVE_WARP_OUTPUT", "") / "Release/net10.0/CurveWarp.Trials.dll",
                "antialias", folder], check=True)

# The central square is mapped by an exact 4:1 affine scale.
roi = np.s_[236:276, 236:276]
area = np.rint(photo.reshape(128,4,128,4,3).mean(axis=(1,3))).astype(np.uint8)[44:84,44:84]
for mode in ("CatmullRom", "Bilinear", "Mitchell", "Lanczos3"):
    def read(name, enabled):
        file = folder / f"{name}-{mode}-{enabled}.rgb"
        return np.fromfile(file, dtype=np.uint8).reshape(512,512,3)

    for name, channel in [("stripes",0), ("diagonal",2)]:
        off, on = (read(name, setting)[roi] for setting in ("off","on"))
        # Both input frequencies are above the compressed Nyquist limit.
        def residual(data):
            return np.sqrt(np.mean((data[:,:,channel].astype(float)-128)**2))
        before, after = residual(off), residual(on)
        print(f"{mode} {name} alias RMS {before:.3f} -> {after:.3f}")
        assert before > 30 and after < before*.2
        if name == "stripes" and mode != "Mitchell":
            assert np.array_equal(on[:,:,1], stripes[roi][:,:,1])
        if mode == "CatmullRom":
            panel = np.concatenate([read(name,s)[216:296,120:392,channel] for s in ("off","on")])
            Image.fromarray(panel).resize((816,480), Image.Resampling.NEAREST).save(folder / (name+".png"))
    raw, filtered = (read("photo", setting)[roi] for setting in ("off","on"))
    error, score = report(mode+" off", area, raw)
    improved, similarity = report(mode+" on", area, filtered)
    assert improved < error and similarity > score
    strip = np.concatenate([raw, filtered, area], axis=1)
    Image.fromarray(strip).resize((960,320), Image.Resampling.NEAREST).save(folder / (mode+".png"))
