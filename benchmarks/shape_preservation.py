"""Compare sparse interpolation priors and frozen refinement on matched RGB8 fixtures."""
import json
import os
from pathlib import Path
import subprocess
import tempfile

import numpy as np
from PIL import Image
from scipy import sparse
from scipy.interpolate import CubicHermiteSpline
from scipy.ndimage import map_coordinates
from scipy.sparse.linalg import spsolve
from skimage import data_dir

from bezier_binding import single_pass
from compare_deformation import DLL, PHOTOS, panel, scores
from continuous_constraints import mesh_energy

Y, X = np.indices((512, 512), dtype=float) + .5
AWAY = (X >= 16) & (X <= 496) & (Y % 128 >= 16) & (Y % 128 <= 112)
MODES = ("source8", "sourceLocal", "source4", "corrected8", "correctedLocal", "corrected4")


def known(x, y, ratio, profile):
    # All profiles agree at both traced features, the perimeter and the guard.
    b = 2*np.pi*y/512
    wave = np.sin(b)
    if profile == "narrow":
        wave = wave**3
    if profile == "skew":
        wave = wave+.2*np.sin(2*b)
    dy = 12*np.sin(np.pi*x/512)*wave
    return np.stack((x+ratio*dy, y+dy), axis=-1)


def distorted_coordinates(ratio, profile):
    p = np.stack((X, Y), axis=-1)
    q = p.copy()
    for _ in range(24):
        q += p-known(*q.transpose(2, 0, 1), ratio, profile)
    np.testing.assert_allclose(known(*q.transpose(2, 0, 1), ratio, profile), p, atol=1e-9, rtol=0)
    return q[..., 1]-.5, q[..., 0]-.5


def check_equilibrium(path, mode, augment=None):
    """Rebuild mass and stiffness from the exported triangles and solve the frozen KKT."""
    points, ids, interior, d, q = mesh_energy(path, mode.startswith("corrected"))
    # The two original bows cross vertical mesh edges. Derive coefficients
    # independently from the adjacent y coordinates on those edges.
    pitch = 8 if mode.endswith("8") else 4
    cols, weights, rhs = [], [], []
    anchors = np.arange(0, 513, 64)
    for level, amplitude in ((128, 12), (384, -12)):
        phase = np.pi*anchors/512
        spline = CubicHermiteSpline(anchors, level+amplitude*np.sin(phase),
                                   amplitude*np.pi/512*np.cos(phase))
        for x in range(pitch, 512, pitch):
            y = spline(x)
            line = np.flatnonzero(points[:, 0] == x)
            i = np.searchsorted(points[line, 1], y)
            a, b = line[i-1:i+1]
            w = (y-points[a, 1])/(points[b, 1]-points[a, 1])
            cols.extend((a, b))
            weights.extend((1-w, w))
            rhs.append(level-y)
    guard = np.flatnonzero(interior & (points[:, 1] == 256))
    if len(guard) < 63:
        raise AssertionError("Missing guard")
    rows = np.r_[np.repeat(np.arange(len(rhs)), 2), len(rhs)+np.arange(len(guard))]
    c = sparse.csr_matrix((np.r_[weights, np.ones(len(guard))], (rows, np.r_[cols, guard])),
                          shape=(len(rhs)+len(guard), len(points)))[:, interior]
    if augment is not None:
        q, c = augment(points, ids, interior, q, c)
    kkt = sparse.bmat([[q, c.T], [c, None]], format="csc")
    solution = spsolve(kkt, np.r_[np.zeros(q.shape[0]), rhs, np.zeros(len(guard))])
    error = np.max(np.abs(d[interior, 1]-solution[:interior.sum()]))
    if not error < 1e-6 or np.max(np.abs(d[:, 0])) > 1e-7:
        raise AssertionError(f"Frozen equilibrium mismatch {error}")
    return error


def geometry(actual, truth):
    delta = np.linalg.norm(actual-truth, axis=-1)
    # The derivative of the recovered photo coordinates equals
    # J_truth^{-1} J_lookup. Both are sampled at pixel-center spacing.
    def jacobian(field):
        return np.stack(np.gradient(field, axis=(1, 0)), axis=-1)[AWAY]
    j = np.linalg.solve(jacobian(truth), jacobian(actual))
    stretch = np.linalg.svd(j, compute_uv=False)
    return dict(mean=delta.mean(), maximum=delta.max(), away=delta[AWAY].mean(),
                p95=np.percentile(delta[AWAY], 95),
                stretch95=np.percentile(np.max(abs(stretch-1), axis=1), 95),
                area95=np.percentile(abs(np.linalg.det(j)-1), 95))


def main():
    Path("build").mkdir(exist_ok=True)
    folder = Path(tempfile.mkdtemp(dir="build", prefix="shape-"))
    print(folder, flush=True)
    photos = {name: np.asarray(Image.open(Path(data_dir)/(name+".png")).convert("RGB"))
              for name in PHOTOS}
    results = []
    for fixture, ratio in (("bows", 0), ("oblique", .45)):
        inputs = {}
        display = {}
        for profile in ("smooth", "narrow", "skew"):
            coords = distorted_coordinates(ratio, profile)
            for name, photo in photos.items():
                image = np.stack([map_coordinates(channel, coords, order=3, mode="reflect")
                                  for channel in photo.transpose(2, 0, 1)], axis=-1)
                inputs[profile, name] = image
                image.tofile(folder/f"{fixture}-{profile}-{name}.input")
                if name=="astronaut":
                    display[profile] = [(profile+" input", image)]
        for mode in MODES:
            raw = subprocess.check_output(["dotnet", DLL, "shape", fixture, mode, folder],
                                          env=dict(os.environ, DOTNET_TieredCompilation="0"), text=True)
            row = json.loads(raw)
            prefix = folder/f"{fixture}-{mode}"
            if fixture=="bows":
                row["equilibrium"] = check_equilibrium(prefix.with_suffix(".mesh"), mode)
            xy = np.fromfile(prefix.with_suffix(".xy"), "<f8").reshape(512, 512, 2)
            row["profiles"] = {}
            for profile, cells in display.items():
                scoreset = geometry(xy, known(X, Y, ratio, profile))
                for name, photo in photos.items():
                    rendered = np.fromfile(folder/f"{prefix.name}-{fixture}-{profile}-{name}",
                                           np.uint8).reshape(photo.shape)
                    expected = single_pass(inputs[profile, name], xy)
                    if not np.array_equal(rendered, np.rint(expected)):
                        raise AssertionError("Single-pass sampling mismatch")
                    scoreset[name] = scores(photo, rendered)
                    if name=="astronaut" and mode in ("source8", "corrected8"):
                        cells.append((f"{mode} | {scoreset[name]['psnr']:.2f} dB", rendered))
                row["profiles"][profile] = scoreset
            results.append(row)
            print(f"{fixture} {mode} {row['update']:.2f} ms", flush=True)
            (folder/"results.json").write_text(json.dumps(results, indent=2, allow_nan=False), encoding="utf8")
        panel(folder/(fixture+".png"), display.values())
        by_mode = {r["mode"]: r for r in results if r["fixture"]==fixture}
        for method in ("source", "corrected"):
            coarse, local, fine = (by_mode[method+m] for m in ("8", "Local", "4"))
            if not (coarse["VertexCount"] < local["VertexCount"] < fine["VertexCount"] and
                    local["residual"] < coarse["residual"]*.5):
                raise AssertionError("Local refinement failed")
        if by_mode["corrected8"]["profiles"]["smooth"]["away"] >= by_mode["source8"]["profiles"]["smooth"]["away"]:
            raise AssertionError("Smooth field regression")


if __name__ == "__main__":
    main()
