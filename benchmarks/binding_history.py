"""Matched original histories, independent preview retracing and six-stage timings."""
import json
import os
from pathlib import Path
import subprocess
import tempfile

import numpy as np
from PIL import Image
from scipy import sparse
from scipy.interpolate import CubicHermiteSpline
from scipy.sparse.linalg import spsolve
from skimage import data_dir

from bezier_binding import single_pass
from compare_deformation import DLL, PHOTOS, panel, scores
from continuous_constraints import mesh_energy
from photo_trial import distort


def verify_joint(path):
    """Compare elimination with an independent Lagrange multiplier solve."""
    points, ids, interior, field, q = mesh_energy(path)
    basis = np.linalg.inv(np.concatenate((np.ones((*ids.shape, 1)), points[ids]), axis=2))
    anchors = np.arange(0, 513, 64)
    xs = np.arange(8, 512, 8)
    cols, weights, rhs = [], [], []
    for level in range(64, 512, 64):
        amp = 12*np.sin(np.pi*level/256)
        phase = np.pi*anchors/512
        spline = CubicHermiteSpline(anchors, level+amp*np.sin(phase), amp*np.pi/512*np.cos(phase))
        for x, y in zip(xs, spline(xs)):
            bary = np.array([1, x, y]) @ basis
            face = np.argmax(bary.min(axis=1))
            if bary[face].min() < -1e-10:
                raise AssertionError("Missing source triangle")
            cols.extend(ids[face])
            weights.extend(bary[face])
            rhs.append(level-y)
    rows = np.repeat(np.arange(len(rhs)), 3)
    c = sparse.csr_matrix((weights, (rows, cols)), shape=(len(rhs), len(points)))[:, interior]
    kkt = sparse.bmat([[q, c.T], [c, None]], format="csc")
    dy = spsolve(kkt, np.r_[np.zeros(q.shape[0]), rhs])[:q.shape[0]]
    expected = np.column_stack((np.zeros_like(dy), dy))
    np.testing.assert_allclose(field[interior], expected, atol=1e-7, rtol=0)
    return np.max(np.abs(field[interior]-expected))


def main():
    Path("build").mkdir(exist_ok=True)
    folder = Path(tempfile.mkdtemp(dir="build", prefix="history-"))
    print(folder, flush=True)
    photos = {}
    for name in PHOTOS:
        reference = np.asarray(Image.open(Path(data_dir)/(name+".png")).convert("RGB"))
        image = distort(reference)
        image.tofile(folder/(name+".input"))
        photos[name] = reference, image

    results, reference_fields, reference_pixels = [], {}, {}
    display = []
    for mode in ("joint", "forward", "reverse", "interleaved", "preview"):
        output = subprocess.check_output(["dotnet", DLL, "history", mode, folder],
                                         env=dict(os.environ, DOTNET_TieredCompilation="0"), text=True)
        row = json.loads(output)
        if mode == "joint":
            row["kktError"] = verify_joint(folder/"joint.mesh")
        if row["Preparations"] != (1 if mode == "joint" else 6):
            raise AssertionError("Unexpected preparation count")
        differences = {}
        for suffix in ("forward", "xy"):
            values = np.fromfile(folder/(mode+"."+suffix), "<f8").reshape(512, 512, 2)
            baseline = reference_fields.setdefault(suffix, values)
            delta = np.linalg.norm(values-baseline, axis=-1)
            differences[suffix] = dict(mean=delta.mean(), maximum=delta.max())
            if mode != "preview" and baseline.tobytes() != values.tobytes():
                raise AssertionError(f"Binding history affected {suffix} in {mode}")
        row["differences"] = differences
        row["photos"] = {}
        for name, (reference, image) in photos.items():
            rendered = np.fromfile(folder/(name+".input."+mode), np.uint8).reshape(image.shape)
            baseline = reference_pixels.setdefault(name, rendered)
            changed = int(np.count_nonzero(baseline != rendered))
            if mode != "preview" and changed:
                raise AssertionError(f"Binding history changed {changed} samples of {name}")
            expected = single_pass(image, values)
            if not np.max(np.abs(rendered-expected)) <= .500001:
                raise AssertionError("Single-pass sample mismatch")
            metrics = scores(reference, rendered)
            metrics["changedFromJoint"] = changed
            metrics["roundedDifferences"] = int(np.count_nonzero(rendered != np.rint(expected)))
            row["photos"][name] = metrics
            if name == "astronaut" and mode in ("joint", "reverse", "preview"):
                display.append((f"{mode} | {metrics['psnr']:.2f} dB", rendered))
        results.append(row)
        print(json.dumps(row, allow_nan=False), flush=True)
    panel(folder/"quality.png", [display])
    (folder/"results.json").write_text(json.dumps(results, indent=2, allow_nan=False), encoding="utf8")


if __name__ == "__main__":
    main()
