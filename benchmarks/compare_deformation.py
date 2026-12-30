"""Matched PoC B geometry, photo and CPU trials. Run after the Release build."""
import json
import os
from pathlib import Path
import subprocess
import tempfile

import numpy as np
from PIL import Image, ImageDraw
from skimage import data_dir
from skimage.metrics import structural_similarity

from photo_trial import distort

METHODS = ("biharmonic", "mls1", "mls2")
PHOTOS = ("astronaut", "camera", "brick")
DLL = Path("managed/Trials/bin") / os.getenv("CURVE_WARP_OUTPUT", "") / "Release/net10.0/CurveWarp.Trials.dll"


def check_mls(mesh, row):
    """Independent weighted Procrustes check at interior vertices, including pins."""
    pairs = {}
    for t in range(0, 513, row["borderStep"]):
        for p in ((0,t), (512,t), (t,0), (t,512)):
            pairs[p] = p
    for y in (128, 256, 384):
        for x in range(0, 513, 8):
            offset = (2-y/128)*12*np.sin(np.pi*x/512) if x != 512 else 0
            pairs[x, y+offset] = (x,y)
    p, q = np.array(list(pairs)), np.array(list(pairs.values()))
    errors = []
    for j in (1, 11, 17, 28, 32, 47, 60):
        for i in (2, 7, 16, 32, 51, 63):
            v = np.array([i, j])*8
            if tuple(v) in pairs:
                expected = pairs[tuple(v)]
            else:
                w = np.sum((p-v)**2, axis=1)**(-int(row["method"][-1]))
                pc, qc = (np.average(a, axis=0, weights=w) for a in (p, q))
                u, _, vt = np.linalg.svd(((p-pc)*w[:, None]).T @ (q-qc))
                rotation = u @ np.diag([1, np.linalg.det(u @ vt)]) @ vt
                expected = (v-pc) @ rotation + qc
            errors.append(np.linalg.norm(mesh[j,i]-expected))
    row["svdMax"] = max(errors)
    if not row["svdMax"] < 1e-9:
        raise AssertionError("Weighted rigid fit disagrees with SVD")


def geometry(prefix, row):
    """Evaluate the exported piecewise affine forward map in ideal coordinates."""
    step = row["step"]
    size = 512 // step + 1
    mesh = np.fromfile(prefix + ".xy", "<f8").reshape(size, size, 2)
    fixture = row["fixture"]
    if fixture == "bows" and row["method"].startswith("mls"):
        check_mls(mesh, row)
    if fixture == "square":
        y, x = np.mgrid[176.5:336:1, 176.5:336:1]
        sx, sy = x, y
        angle = np.pi/20
        tx = 256 + (x-256)*np.cos(angle) - (y-256)*np.sin(angle)
        ty = 256 + (x-256)*np.sin(angle) + (y-256)*np.cos(angle)
        dy_dx, dy_dy = 0, 1
        away = np.minimum(abs(x-176), abs(x-336))**2 + np.minimum(abs(y-176), abs(y-336))**2 >= 16**2
    else:
        y, x = np.indices((512, 512), dtype=float) + .5
        a, b = np.pi*x/512, 2*np.pi*y/512
        sx, sy = x, y + 12*np.sin(a)*np.sin(b)
        tx, ty = x, y
        dy_dx = 12*np.pi/512*np.cos(a)*np.sin(b)
        dy_dy = 1 + 24*np.pi/512*np.sin(a)*np.cos(b)
        # Exclude bands around targets and the fixed border in ideal pixels.
        spacing = 64 if fixture == "dense" else 128
        away = (x >= 16) & (x <= 496) & (y % spacing >= 16) & (y % spacing <= spacing-16)

    i, j = (sx/step).astype(int), (sy/step).astype(int)
    u, v = sx/step-i, sy/step-j
    origin = mesh[j, i]
    diagonal = mesh[j+1, i+1]
    ex = np.where((u >= v)[..., None], mesh[j, i+1]-origin, diagonal-mesh[j+1, i])
    ey = diagonal-origin-ex
    pos = origin + ex*u[..., None] + ey*v[..., None]
    error = np.hypot(pos[..., 0]-tx, pos[..., 1]-ty)
    # Chain rule for correction after distortion. A rigid map has both
    # singular values equal to one, regardless of translation and rotation.
    a, c = (ex/step).transpose(2, 0, 1)
    b, d = (ey/step).transpose(2, 0, 1)
    a, c = a+b*dy_dx, c+d*dy_dx
    b, d = b*dy_dy, d*dy_dy
    if np.min(a*d-b*c) <= 0:
        raise AssertionError("Invalid composite orientation")
    mean_stretch = .5*np.hypot(a+d, c-b)
    half_gap = .5*np.hypot(a-d, c+b)
    strain = abs(mean_stretch-1)+half_gap
    row.update(fieldMean=error.mean(), fieldMax=error.max(), offMean=error[away].mean(),
               off95=np.percentile(error[away], 95), offMax=error[away].max(),
               strain95Percent=100*np.percentile(strain[away], 95))
    if fixture == "bows" and row["method"] == "biharmonic":
        np.testing.assert_allclose([error.mean(), error.max()], [.20511, .97508], atol=1e-5)
    return error


def scores(expected, actual):
    delta = expected.astype(float) - actual
    return dict(mae=np.abs(delta).mean(), psnr=10*np.log10(255**2/np.mean(delta**2)),
                ssim=structural_similarity(expected, actual, channel_axis=2, data_range=255))


def panel(path, rows):
    canvas = Image.new("RGB", (3*512, 540*len(rows)), "#17202b")
    draw = ImageDraw.Draw(canvas)
    for line, cells in enumerate(rows):
        for col, (label, image) in enumerate(cells):
            x, y = col*512, line*540
            draw.text((x+8, y+5), label, fill="white", font_size=15)
            canvas.paste(Image.fromarray(image), (x, y+28))
    canvas.save(path)


def main():
    Path("build").mkdir(exist_ok=True)
    folder = Path(tempfile.mkdtemp(dir="build", prefix="mls-"))
    print(folder, flush=True)
    photos = {}
    baseline = {}
    for name in PHOTOS:
        photo = np.asarray(Image.open(Path(data_dir)/(name+".png")).convert("RGB"))
        photos[name] = photo
        original = distort(photo)
        original.tofile(folder/(name+".input"))
        baseline[name] = scores(photo, original)
    results, panels = [], []
    for fixture in ("bows", "fine", "dense", "horizon", "mixed", "offset", "strip", "square"):
        images, errors = [], []
        cases = [(m, 8) for m in METHODS]
        if fixture in ("bows", "square"):
            cases.extend((m, 64) for m in METHODS[1:])
        for method, border in cases:
            out = subprocess.check_output(["dotnet", DLL, "compare", method, fixture, folder, str(border)],
                                          env=dict(os.environ, DOTNET_TieredCompilation="0"), text=True)
            row = json.loads(out)
            prefix = str(folder/f"{fixture}-{method}-{border}")
            if fixture in ("bows", "fine", "dense", "square"):
                field = geometry(prefix, row)
                if fixture == "bows" and border == 8:
                    heat = np.clip(field*255/6, 0, 255).astype(np.uint8)
                    errors.append((method+" | position error, black 0 to white 6 px", heat))
            if fixture in ("bows", "fine", "dense"):
                row["photos"] = {}
                for name, photo in photos.items():
                    actual = np.fromfile(prefix+"-"+name+".rgb", np.uint8).reshape(photo.shape)
                    score = scores(photo, actual)
                    if not np.isfinite(list(score.values())).all():
                        raise AssertionError("Invalid image metric")
                    row["photos"][name] = score
                    if name == "astronaut" and border == 8:
                        images.append((f"{fixture} | {method} | {score['psnr']:.2f} dB", actual))
            else:
                grid = np.fromfile(prefix+"-grid.rgb", np.uint8).reshape(512,512,3)
                if border == 8:
                    images.append((fixture+" | "+method, grid))
            results.append(row)
            print(json.dumps(row, default=float), flush=True)
        if fixture in ("bows", "dense"):
            panels.append(images)
        if errors:
            panels.append(errors)
        if fixture == "square":
            panel(folder/"shape.png", [images])
    panel(folder/"comparison.png", panels)
    (folder/"results.json").write_text(json.dumps(dict(baseline=baseline, trials=results),
                                                 indent=2, allow_nan=False), encoding="utf8")


if __name__ == "__main__":
    main()
