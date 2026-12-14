"""Matched cubic constraints and additional binding trials on local RGB8 fixtures."""
import json
import os
from pathlib import Path
import subprocess
import tempfile

import numpy as np
from scipy.ndimage import map_coordinates
from PIL import Image
from skimage import data_dir

from compare_deformation import DLL, PHOTOS, panel, scores
from photo_trial import distort


def single_pass(image, xy):
    # Use the public point inverse, independently of the renderer's raster walk.
    coords = [xy[..., 1]-.5, xy[..., 0]-.5]
    return np.stack([map_coordinates(plane.astype(float), coords, order=1, mode="nearest")
                     for plane in image.transpose(2, 0, 1)], axis=-1)


def main():
    Path("build").mkdir(exist_ok=True)
    folder = Path(tempfile.mkdtemp(dir="build", prefix="bezier-"))
    print(folder, flush=True)
    command = ["dotnet", DLL, "bezier"]
    env = dict(os.environ, DOTNET_TieredCompilation="0")
    subprocess.run([*command, "test"], env=env, check=True)
    photos = {}
    for name in PHOTOS:
        reference = np.asarray(Image.open(Path(data_dir)/(name+".png")).convert("RGB"))
        image = distort(reference)
        image.tofile(folder/(name+".input"))
        photos[name] = reference, image

    results, images, errors, coordinates = [], [], [], {}
    for mode in ("joint", "original", "preview"):
        output = subprocess.check_output([*command, mode, folder], env=env, text=True)
        row = json.loads(output)
        xy = np.fromfile(folder/(mode+".xy"), "<f8").reshape(512, 512, 2)
        coordinates[mode] = xy
        if row["rebuilds"] or row["max"] > .05 or row["protection"] > .002:
            raise AssertionError("Unexpected factor rebuild or geometry residual")
        row["photos"] = {}
        for name, (reference, image) in photos.items():
            rendered = np.fromfile(folder/(name+".input."+mode), np.uint8).reshape(image.shape)
            expected = single_pass(image, xy)
            deviation = np.abs(rendered-expected)
            if not deviation.max() <= .500001:
                raise AssertionError("Not a single bilinear sample at the inverse position")
            metrics = scores(reference, rendered)
            metrics["differentRoundedSamples"] = int(np.count_nonzero(rendered != np.rint(expected)))
            row["photos"][name] = metrics
            if name == "astronaut":
                images.append((f"{mode} | {metrics['psnr']:.2f} dB", rendered))
                error = np.abs(rendered.astype(float)-reference).mean(axis=2)
                errors.append((mode+" | absolute RGB error x 6", np.clip(6*error,0,255).astype(np.uint8)))
        results.append(row)
        print(json.dumps(row, allow_nan=False), flush=True)
    differences = {}
    for mode in ("joint", "preview"):
        diff = np.linalg.norm(coordinates[mode]-coordinates["original"], axis=-1)
        differences[mode] = dict(mean=diff.mean(), maximum=diff.max())
    print("Inverse differences against original-view binding", differences)
    if differences["joint"]["maximum"] != 0:
        raise AssertionError("Equivalent binding histories produced different coordinates")
    for name in PHOTOS:
        if (folder/(name+".input.joint")).read_bytes() != (folder/(name+".input.original")).read_bytes():
            raise AssertionError("Equivalent binding histories produced different pixels")
    panel(folder/"quality.png", [images, errors])
    (folder/"results.json").write_text(json.dumps(dict(trials=results, inverseDifferences=differences),
                                                 indent=2, allow_nan=False), encoding="utf8")


if __name__ == "__main__":
    main()
