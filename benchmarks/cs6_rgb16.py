"""Compare flattened RGB16 TIFF exports in the Photoshop CS6 sample domain."""
import argparse
from pathlib import Path

import numpy as np
import tifffile


def pack(full):
    return ((full.astype(np.uint32) * 32768 + 32767) // 65535).astype(np.uint16)


def expand(host):
    if np.any(host > 32768):
        raise ValueError("Invalid host value")
    return ((host.astype(np.uint32) * 65535 + 16384) // 32768).astype(np.uint16)


def read(path):
    with tifffile.TiffFile(path) as tif:
        page = tif.pages[0]
        if (len(tif.pages) != 1 or page.photometric != 2 or page.planarconfig != 1 or
                page.samplesperpixel != 3 or page.dtype != np.uint16 or page.tags.valueof(274, 1) != 1):
            raise ValueError(f"Expected one top-left interleaved RGB16 TIFF in {path}")
        return (tifffile.memmap(path, mode="r") if page.is_memmappable else page.asarray(),
                page.tags.valueof(34675, None))


def verify(reference, export, mode):
    src, profile = read(reference)
    actual, embedded = read(export)
    if src.shape != actual.shape or profile != embedded:
        raise ValueError(f"Dimensions or ICC profile differ in {export}")
    changed = differences = maximum = 0
    for y in range(0, len(src), 128):
        strip = src[y:y+128]
        expected = strip
        if mode != "exact":
            words = pack(strip)
            expected = expand(32768 - words if mode == "invert" else words)
        changed += np.count_nonzero(expected != strip)
        delta = np.abs(actual[y:y+128].astype(np.int32) - expected)
        differences += np.count_nonzero(delta)
        maximum = max(maximum, int(delta.max()))
    if differences:
        raise ValueError(f"{export.name} differs at {differences} samples, maximum {maximum}")
    print(f"PASS {export.name} ({mode}), {src.size} samples, {len(profile or b'')} ICC bytes, "
          f"{changed} expected changes from reference")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mode", choices=["roundtrip", "exact", "invert"])
    parser.add_argument("reference", type=Path)
    parser.add_argument("export", type=Path)
    args = parser.parse_args()
    verify(args.reference, args.export, args.mode)
