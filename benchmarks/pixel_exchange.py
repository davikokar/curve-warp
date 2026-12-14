"""Generate disposable RGB TIFFs or compare CS6 exports sample by sample."""
import argparse
from pathlib import Path

import numpy as np
import tifffile


def generate():
    folder = Path("build/fixtures")
    folder.mkdir(parents=True, exist_ok=True)
    for width, height, dtype in [(641, 479, np.uint8), (803, 521, np.uint16)]:
        limit = np.iinfo(dtype).max
        y, x = np.indices((height, width))
        pixels = np.stack((x * limit // (width - 1), y * limit // (height - 1),
                           ((x // 17 + y // 23) % 2) * limit), axis=-1).astype(dtype)
        path = folder / f"rgb{pixels.itemsize * 8}.tif"
        with path.open("xb") as stream:
            tifffile.imwrite(stream, pixels, photometric="rgb", metadata=None)
        np.testing.assert_array_equal(tifffile.imread(path), pixels)
        print(path)


def compare(before, after):
    a, b = (tifffile.imread(path) for path in (before, after))
    if a.ndim != 3 or a.shape[-1] != 3 or a.dtype not in (np.uint8, np.uint16):
        raise SystemExit("Expected an interleaved RGB8 or RGB16 reference TIFF.")
    if a.shape != b.shape or a.dtype != b.dtype:
        raise SystemExit("FAIL: dimensions, channels or depth changed.")
    differences = np.count_nonzero(a != b)
    if differences:
        raise SystemExit(f"FAIL: {differences} of {a.size} channel samples changed.")
    print(f"PASS: {a.size} identical {a.dtype} channel samples.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--compare", nargs=2, metavar=("BEFORE", "AFTER"), type=Path)
    args = parser.parse_args()
    if args.compare:
        compare(*args.compare)
    else:
        generate()
