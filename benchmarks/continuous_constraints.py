"""PoC B matched continuous constraints. Run from the root after the Release build."""
import json
import os
from pathlib import Path
import subprocess
import tempfile

import numpy as np
from PIL import Image
from scipy import sparse
from scipy.ndimage import map_coordinates
from scipy.sparse.linalg import spsolve
from skimage import data_dir

from compare_deformation import DLL, PHOTOS, scores, panel
from photo_trial import distort


def shifted_input(photo, center):
    # The two half-waves meet at the stationary line with equal derivatives.
    y, x = np.indices((512, 512), dtype=float) + .5
    span = np.where(y <= center, center, 512-center)
    phase = np.where(y <= center, 0, center)
    amp = np.where(y <= center, 1, -1)*12*span/256*np.sin(np.pi*x/512)
    ideal = y.copy()
    for _ in range(18):
        ideal = y-amp*np.sin(np.pi*(ideal-phase)/span)
    return np.stack([map_coordinates(c, [ideal-.5, x-.5], order=3, mode="reflect")
                     for c in photo.transpose(2, 0, 1)], axis=-1)


def mesh_energy(path, corrected=False):
    """Rebuild the interior bending energy from linear basis gradients."""
    triangles = np.fromfile(path, "<f8").reshape(-1, 2, 3, 2)
    src, dst = triangles[:, 0], triangles[:, 1]
    points, first, ids = np.unique(src.reshape(-1, 2), axis=0, return_index=True, return_inverse=True)
    ids = ids.reshape(-1, 3)
    deformation = dst.reshape(-1, 2)[first] - points
    np.testing.assert_allclose(deformation[ids], dst-src, atol=1e-10, rtol=0)
    basis = np.concatenate((np.ones((*src.shape[:2], 1)), dst if corrected else src), axis=2)
    area = np.linalg.det(basis)/2
    if not (area > 0).all():
        raise AssertionError("Invalid triangle orientation")
    np.testing.assert_allclose(area.sum(), 512**2, atol=1e-6, rtol=0)
    gradient = np.linalg.inv(basis)[:, 1:, :]
    blocks = gradient.transpose(0, 2, 1) @ gradient * area[:, None, None]
    rows, cols = np.broadcast_arrays(ids[:, :, None], ids[:, None, :])
    k = sparse.coo_matrix((blocks.ravel(), (rows.ravel(), cols.ravel()))).tocsr()
    mass = np.bincount(ids.ravel(), np.repeat(area/3, 3))
    interior = np.all((points > 0) & (points < 512), axis=1)
    np.testing.assert_allclose(deformation[~interior], 0, atol=1e-10)
    k = k[interior][:, interior]
    q = k.T @ sparse.diags(1/mass[interior]) @ k
    return points, ids, interior, deformation, q


def verify_mesh(path, center, dense):
    points, _, interior, deformation, q = mesh_energy(path)
    x, y = points[interior].T
    expected = np.zeros((len(y), 2))
    fixed = np.abs(y-center) < 1e-9
    levels = [center/2, (center+512)/2]
    if dense:
        levels += [64, 192, 320, 448]
    knots = np.arange(0, 513, 8)
    for level in levels:
        span = center if level < center else 512-center
        phase = 0 if level < center else center
        amp = (1 if level < center else -1)*12*span/256*np.sin(np.pi*(level-phase)/span)
        trace = level + amp*np.sin(np.pi*knots/512)
        on_line = np.abs(y-np.interp(x, knots, trace)) < 1e-9
        if on_line.sum() < 63:
            raise AssertionError("Missing trace vertices")
        fixed |= on_line
        expected[on_line, 1] = level-y[on_line]
    expected[~fixed] = spsolve(q[~fixed][:, ~fixed], -q[~fixed][:, fixed] @ expected[fixed])
    error = np.max(np.abs(expected-deformation[interior]))
    if not error <= 1e-7:
        raise AssertionError(f"Independent field mismatch {error}")
    return error


def main():
    Path("build").mkdir(exist_ok=True)
    folder = Path(tempfile.mkdtemp(dir="build", prefix="continuous-"))
    print(folder, flush=True)
    env = dict(os.environ, DOTNET_TieredCompilation="0")
    command = ["dotnet", DLL, "continuous"]
    subprocess.run([*command, "test"], check=True, env=env)
    photos = {name: np.asarray(Image.open(Path(data_dir)/(name+".png")).convert("RGB"))
              for name in PHOTOS}
    results = []
    images, differences = [], []
    for fixture, center in (("mixed", 252), ("bows", 256), ("dense", 256),
                            ("shifted", 252), ("pixels", 252.5), ("fine", 256)):
        if fixture != "mixed":
            for name, photo in photos.items():
                image = distort(photo) if center == 256 else shifted_input(photo, center)
                image.tofile(folder/f"{fixture}-{name}.input")
        methods = ("sampled", "continuous") if center == 256 else ("sampled", "strip", "continuous")
        for method in methods:
            row = json.loads(subprocess.check_output([*command, method, fixture, folder],
                                                      text=True, env=env))
            if fixture == "mixed" and method == "sampled":
                np.testing.assert_allclose(row["drift"], .01023056, atol=1e-6)
            if fixture != "mixed":
                if method == "continuous":
                    row["scipyMax"] = verify_mesh(folder/(fixture+".mesh"), center, fixture == "dense")
                row["photos"] = {}
                for name, photo in photos.items():
                    path = folder/f"{fixture}-{name}.input.{method}"
                    actual = np.fromfile(path, np.uint8).reshape(photo.shape)
                    metrics = scores(photo, actual)
                    row["photos"][name] = metrics
                    if fixture == "pixels" and name == "astronaut":
                        images.append((f"{method} | {metrics['psnr']:.2f} dB", actual))
                        error = np.abs(actual.astype(float)-photo).mean(axis=2)
                        differences.append((method+" | absolute RGB error x 6",
                                            np.clip(6*error, 0, 255).astype(np.uint8)))
            print(json.dumps(row, allow_nan=False), flush=True)
            results.append(row)
    panel(folder/"quality.png", [images, differences])
    (folder/"results.json").write_text(json.dumps(results, indent=2, allow_nan=False), encoding="utf8")


if __name__ == "__main__":
    main()
