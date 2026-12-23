"""Exercise a rollback diagnostic on local photo samples or verify CS6 TIFF exports."""
import argparse
from pathlib import Path
import subprocess
import tempfile

import numpy as np
import tifffile

SIZES = {8: (641, 479), 16: (803, 521)}
POINTS = ("first", "25", "50", "95", "final")


def photographic_trial(milestone):
    from PIL import Image
    from skimage import data_dir

    build = (Path("build") / milestone / "x64").resolve()
    with tempfile.TemporaryDirectory(dir=build.parent) as temp:
        paths = []
        with Image.open(Path(data_dir) / "astronaut.png") as source:
            for depth, size in SIZES.items():
                samples = np.asarray(source.convert("RGB").resize(size))
                if depth == 16:
                    # Simulated filter words. This does not establish CS6's import rounding.
                    samples = ((samples.astype(np.uint32) * 32768 + 127) // 255).astype("<u2")
                path = Path(temp).resolve() / f"rgb{depth}.raw"
                samples.tofile(path)
                paths.append(path)
        subprocess.run([build / "RollbackTest.exe", *paths], cwd=build, check=True, timeout=90)
    print("PASS photographic fixture at both depths in the simulated host.")


def read_export(path, depth):
    width, height = SIZES[depth]
    with tifffile.TiffFile(path) as tif:
        page = tif.pages[0]
        if (len(tif.pages) != 1 or page.photometric != tifffile.PHOTOMETRIC.RGB or
                page.shape != (height, width, 3) or page.dtype != np.dtype(f"uint{depth}")):
            raise ValueError(f"Unexpected image layout in {path.name}")
        tag = page.tags.get(34675)
        return page.asarray(), tag.value if tag else None


def verify_exports(folder):
    for depth in SIZES:
        before, profile = read_export(folder / f"before{depth}.tif", depth)
        native, native_profile = read_export(folder / f"native{depth}.tif", depth)
        if native_profile != profile or np.array_equal(native, before):
            raise ValueError(f"Invalid native inversion control for RGB{depth}")
        cases = [f"{kind}-{point}" for kind in ("cancel", "error") for point in POINTS]
        for case in cases + ["copy", "invert", "undo"]:
            path = folder / f"{case}-{depth}.tif"
            actual, icc = read_export(path, depth)
            if icc != profile:
                raise ValueError(f"ICC profile differs in {path.name}")
            expected = native if case == "invert" else before
            count = np.count_nonzero(actual != expected)
            if count:
                raise ValueError(f"{path.name}: {count} differing samples")
            print(f"PASS {path.name}: {actual.size} identical samples, ICC presence and bytes match")
    print("TIFF comparisons only. Verify history, modified flag and layer state separately.")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--build", choices=("M6b2", "M6d1"), default="M6b2")
    parser.add_argument("--exports", type=Path, help="Read an existing folder of CS6 rollback exports")
    args = parser.parse_args()
    if args.exports is None:
        photographic_trial(args.build)
    else:
        verify_exports(args.exports)
