"""Known distortion of a local scikit-image photograph. No network or private inputs."""
import os
from pathlib import Path
import subprocess
import tempfile

import numpy as np
from PIL import Image
from scipy.ndimage import map_coordinates
from skimage import data_dir
from skimage.metrics import structural_similarity


def distort(image):
    # Ideal -> distorted y is monotone. Invert at each distorted pixel center.
    y, x = np.indices((512, 512), dtype=float) + .5
    amplitude = 12 * np.sin(np.pi * x / 512)
    ideal = y.copy()
    for _ in range(18):
        ideal = y - amplitude * np.sin(2 * np.pi * ideal / 512)
    return np.stack([map_coordinates(channel, [ideal-.5, x-.5], order=3, mode="reflect")
                     for channel in image.transpose(2, 0, 1)], axis=-1)


def report(name, expected, actual):
    delta = expected.astype(float) - actual
    mae = np.abs(delta).mean()
    psnr = 10 * np.log10(255**2 / np.mean(delta**2))
    ssim = structural_similarity(expected, actual, channel_axis=2, data_range=255)
    print(f"{name}: MAE {mae:.3f}, PSNR {psnr:.2f} dB, SSIM {ssim:.5f}")
    return mae, ssim


def main():
    output = Path("build")
    output.mkdir(exist_ok=True)
    directory = Path(tempfile.mkdtemp(dir=output, prefix="poc-b-"))
    print(directory, flush=True)
    photo = np.asarray(Image.open(Path(data_dir) / "astronaut.png").convert("RGB"))
    distorted = distort(photo)
    distorted.tofile(directory / "distorted.rgb")
    subprocess.run(["dotnet", Path("managed/Trials/bin") / os.getenv("CURVE_WARP_OUTPUT", "") / "Release/net10.0/CurveWarp.Trials.dll",
                    "test", directory], check=True)

    def read(name):
        return np.fromfile(directory / (name + ".rgb"), np.uint8).reshape(photo.shape)

    def save(name, images):
        Image.fromarray(np.concatenate(images, axis=1)).save(directory / (name + ".png"))

    save("grid", [read(name) for name in ("original", "horizon", "corrected")])
    save("photo", [photo, distorted, read("bilinear")])
    before, baseline = report("distorted", photo, distorted)
    y, x = np.indices((512, 512), dtype=float) + .5
    source_y = y + 12*np.sin(np.pi*x/512)*np.sin(2*np.pi*y/512)
    analytic = np.stack([map_coordinates(channel, [source_y-.5, x-.5], order=1, mode="nearest")
                         for channel in distorted.transpose(2, 0, 1)], axis=-1)
    report("analytic bilinear", photo, analytic)
    report("mesh vs analytic bilinear", analytic, read("bilinear"))
    for name in ("nearest", "bilinear", "dense"):
        mae, score = report(name, photo, read(name))
        if not (mae < before and score > baseline):
            raise AssertionError(f"{name} did not improve the photograph")


if __name__ == "__main__":
    main()
