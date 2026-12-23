"""Compare M6d.2 live RGB8 TIFFs with the Photoshop baseline. No host automation."""
import argparse
from pathlib import Path

import numpy as np
import tifffile


def read(path):
    with tifffile.TiffFile(path) as image:
        page = image.pages[0]
        if (len(image.pages) != 1 or page.dtype != np.uint8 or page.photometric != tifffile.PHOTOMETRIC.RGB
                or page.planarconfig != 1 or page.samplesperpixel != 3 or page.tags.valueof(274, 1) != 1):
            raise ValueError(f"Expected a single, upright interleaved RGB8 image in {path}")
        return page.asarray(), page.tags.valueof(34675, None)


def verify(reference, result, invert=False):
    expected, icc = read(reference)
    actual, profile = read(result)
    if actual.shape != expected.shape or profile != icc:
        raise ValueError(f"Image dimensions or embedded profile differ in {result}")
    count = np.count_nonzero(actual != (255 - expected if invert else expected))
    if count:
        raise ValueError(f"{result}: {count} differing samples")
    print(f"PASS {result.name}: {actual.size:,} samples, {len(icc or b'')} ICC bytes")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline", type=Path)
    parser.add_argument("result", type=Path)
    parser.add_argument("--invert", action="store_true", help="Expect inversion of every RGB sample")
    args = parser.parse_args()
    verify(args.baseline, args.result, args.invert)
