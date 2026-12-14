"""Fixed shape priors and RGB8 cues. Only distorted buffers enter the managed trial."""
import json
import os
from pathlib import Path
import subprocess
import tempfile

import numpy as np
from PIL import Image
from scipy import sparse
from scipy.ndimage import map_coordinates
from skimage import data_dir

from bezier_binding import single_pass
from compare_deformation import DLL, PHOTOS, panel, scores
from shape_preservation import AWAY, X, Y, check_equilibrium, distorted_coordinates, known

PROFILES = ("smooth", "narrow", "skew")
MODES = ("base", "membrane", "screened", "contrast", "edges")


def augment(mode, image, observations):
    """Independently assemble extra terms in unscaled SciPy FE units."""
    def build(points, ids, interior, q, c):
        src = points[ids]
        basis = np.concatenate((np.ones((*ids.shape, 1)), src), axis=2)
        area = np.linalg.det(basis)/2
        if mode == "screened":
            mass = np.bincount(ids.ravel(), np.repeat(area/3, 3))
            q = q+sparse.diags(mass[interior]/48**4)
        if mode in ("membrane", "contrast"):
            if mode == "contrast":
                y = image @ np.array([54., 183., 19.])/256
                grad = np.minimum(64, abs(np.diff(y, axis=0, prepend=y[:1])) +
                                  abs(np.diff(y, axis=1, prepend=y[:, :1])))
                local = [grad[max(0,j-12):j+12, max(0,i-12):i+12].mean()
                         for i, j in src.mean(axis=1).astype(int)]
                area *= np.clip((4+np.array(local))/(4+grad.mean()), .25, 4)
            grad = np.linalg.inv(basis)[:, 1:, :]
            block = grad.transpose(0, 2, 1) @ grad * area[:, None, None]
            rows, cols = np.broadcast_arrays(ids[:, :, None], ids[:, None, :])
            k = sparse.coo_matrix((block.ravel(), (rows.ravel(), cols.ravel()))).tocsr()
            q = q+k[interior][:, interior]/64**2
        if mode == "edges" and observations:
            # Strip centers lie on vertical edges on this 8 px grid.
            rows, cols, values = [], [], []
            for i, observation in enumerate(observations):
                x, y = (observation["Source"][s] for s in "XY")
                col = np.flatnonzero(points[:, 0] == x)
                j = np.searchsorted(points[col, 1], y)
                a, b = col[j-1:j+1]
                t = (y-points[a, 1])/(points[b, 1]-points[a, 1])
                rows.extend((i, i, i))
                cols.extend((a, b, len(points)))
                values.extend((1-t, t, -observation["Offset"]))
            h = sparse.csr_matrix((values, (rows, cols)), shape=(len(observations), len(points)+1))
            h = h[:, np.r_[interior, True]]
            q = sparse.block_diag([q, np.array([[.05/64]])])+(.01/64)*(h.T @ h)
            c = sparse.hstack([c, sparse.csr_matrix((c.shape[0], 1))])
        return q, c
    return build


def measure(xy, truth):
    error = np.linalg.norm(xy-truth, axis=-1)
    # Closed form for the two singular values of inv(J_truth) J_lookup.
    (a, c), (b, d) = [v[AWAY].T for v in np.gradient(truth, axis=(1, 0))]
    (e, g), (f, h) = [v[AWAY].T for v in np.gradient(xy, axis=(1, 0))]
    det = a*d-b*c
    u, v = (d*e-b*g)/det, (d*f-b*h)/det
    w, z = (a*g-c*e)/det, (a*h-c*f)/det
    m, n = np.hypot(u+z, v-w)/2, np.hypot(u-z, v+w)/2
    return dict(away=error[AWAY].mean(), maximum=error.max(),
                stretch95=np.percentile(np.maximum(abs(m+n-1), abs(m-n-1)), 95))


def references():
    photos = {name: np.asarray(Image.open(Path(data_dir)/(name+".png")).convert("RGB"))
              for name in PHOTOS}
    photos["wall"] = np.rot90(photos["brick"])
    for name, offset in (("ruled", 0), ("curved", 5*np.sin(np.pi*X/512)*np.sin(4*np.pi*Y/512))):
        stripes = 120 + 90*np.tanh(3*np.sin(2*np.pi*(Y+offset)/32))
        photos[name] = np.repeat(np.rint(stripes).astype(np.uint8)[..., None], 3, axis=2)
    return photos


def verify_results(results):
    rows = {(v["fixture"], v["mode"], v["profile"], v["photo"]): v for v in results}
    if len(rows) != len(results) or len(rows) != 2*len(MODES)*len(PROFILES)*(len(PHOTOS)+3):
        raise AssertionError("Missing or repeated fixture")
    for fixture in ("bows", "oblique"):
        for profile in PROFILES:
            for name in ("ruled", "wall"):
                before = rows[fixture, "base", profile, name]
                after = rows[fixture, "edges", profile, name]
                if not (after["tracks"] >= 3 and after["away"] < before["away"]
                        and after["psnr"] > before["psnr"]):
                    raise AssertionError(f"Long-line regression on {fixture} {profile} {name}")
            if any(rows[fixture, "edges", profile, name]["tracks"] for name in PHOTOS):
                raise AssertionError("Unexpected activation on the sparse-edge controls")
    if not all(rows["bows", mode, "smooth", "wall"]["equilibrium"] < 1e-7 for mode in MODES):
        raise AssertionError("Independent prior check failed")


def main():
    Path("build").mkdir(exist_ok=True)
    folder = Path(tempfile.mkdtemp(dir="build", prefix="cues-"))
    print(folder, flush=True)
    photos = references()
    results = []
    for fixture, ratio in (("bows", 0), ("oblique", .45)):
        inputs, truths, display, baselines = {}, {}, {}, {}
        for profile in PROFILES:
            coords = distorted_coordinates(ratio, profile)
            truths[profile] = known(X, Y, ratio, profile)
            for name, photo in photos.items():
                key = profile+"-"+name
                inputs[key] = np.stack([map_coordinates(channel, coords, order=3, mode="reflect")
                                        for channel in photo.transpose(2, 0, 1)], axis=-1)
                inputs[key].tofile(folder/f"{fixture}-{key}.input")
                if name=="wall" or (profile=="smooth" and name=="curved"):
                    display[key] = [(key+" input", inputs[key])]
        for mode in MODES:
            for item in (inputs if mode in ("contrast", "edges") else ["all"]):
                raw = subprocess.check_output(["dotnet", DLL, "prior", fixture, mode, folder, item],
                                              env=dict(os.environ, DOTNET_TieredCompilation="0"), text=True)
                row = json.loads(raw)
                observations = row.pop("observations")
                prefix = folder/f"{fixture}-{mode}-{item}"
                if prefix.with_suffix(".mesh").exists():
                    row["equilibrium"] = check_equilibrium(prefix.with_suffix(".mesh"), "source8",
                        augment(mode, inputs.get(item), observations))
                xy = np.fromfile(prefix.with_suffix(".xy"), "<f8").reshape(512, 512, 2)
                for key in (inputs if item=="all" else [item]):
                    profile, name = key.split("-")
                    if mode=="base":
                        baselines[key] = xy
                    if mode=="edges" and not row["tracks"] and not np.array_equal(xy, baselines[key]):
                        raise AssertionError("Cue fallback changed field")
                    pixels = np.fromfile(folder/f"{prefix.name}-{fixture}-{key}", np.uint8).reshape(512,512,3)
                    if not np.array_equal(pixels, np.rint(single_pass(inputs[key], xy))):
                        raise AssertionError("Single-pass mismatch")
                    data = dict(row, profile=profile, photo=name, **measure(xy, truths[profile]),
                                **scores(photos[name], pixels))
                    results.append(data)
                    if key in display and mode in ("base", "edges"):
                        display[key].append((f"{mode} | {data['psnr']:.2f} dB", pixels))
                if mode=="edges" and row["tracks"]:
                    print(f"{fixture} {item} {row['tracks']} tracks", flush=True)
            print(f"{fixture} {mode} passed", flush=True)
            (folder/"results.json").write_text(json.dumps(results, indent=2, allow_nan=False), encoding="utf8")
        panel(folder/(fixture+".png"), display.values())
    verify_results(results)


if __name__ == "__main__":
    main()
