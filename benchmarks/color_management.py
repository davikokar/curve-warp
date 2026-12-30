"""M5c.3 display checks on Windows. Reference profiles stay on this machine."""
import io
import os
from pathlib import Path
import subprocess
import tempfile

import numpy as np
from PIL import Image, ImageCms
import tifffile
from skimage.data import astronaut

profiles = Path(os.environ["windir"]) / "System32/spool/drivers/color"
srgb = profiles / "sRGB Color Space Profile.icm"
adobe = profiles / "AdobeRGB1998.icc"
pro = profiles / "ProPhoto.icm"
native = profiles / os.getenv("CURVE_WARP_ICC_NATIVE", "Dell_U3223QE_Native_v2.icm")
display = profiles / os.getenv("CURVE_WARP_ICC_DISPLAY", "Dell_U3223QE_DCIP3_v2.icm")
print("ICC test targets", native, display, flush=True)
v4 = ImageCms.ImageCmsProfile(ImageCms.createProfile("sRGB")).tobytes()
folder = Path(tempfile.mkdtemp(prefix="color-", dir="build"))
print(folder, flush=True)
bad = bytearray(adobe.read_bytes())
bad[136:140] = b"\xff" * 4
(folder / "invalid.icc").write_bytes(bad)
lut = bytearray(adobe.read_bytes())
lut[132:136] = b"A2B0"
Image.fromarray(astronaut()).save(folder / "unsupported.png", icc_profile=bytes(lut))

rng = np.random.default_rng(175)
rgb = rng.integers(0, 256, (208, 224, 3), dtype=np.uint8)
rgb[:128, :128] = astronaut()[::4, ::4]
alpha = rng.integers(0, 256, rgb.shape[:2], dtype=np.uint8)
rgba = np.dstack((rgb, alpha))
cases = [
    ("adobe.png", rgb, adobe.read_bytes(), srgb),
    ("pro.png", rgba, pro.read_bytes(), srgb),
    ("photo.jpg", astronaut(), adobe.read_bytes(), srgb),
    ("v4.png", rgb, v4, native),
    ("untagged.png", rgb, None, adobe),
    ("display.png", astronaut(), pro.read_bytes(), display),
    ("srgb.png", rgba, srgb.read_bytes(), adobe),
    ("native.tif", rgba.astype(np.uint16) * 257, adobe.read_bytes(), srgb),
    ("opaque.tif", rgb.astype(np.uint16) * 257, adobe.read_bytes(), srgb),
]
with (folder / "cases.txt").open("w") as f:
    for name, pixels, icc, target in cases:
        if pixels.dtype == np.uint16:
            pixels[-32:] = rng.integers(0, 65536, pixels[-32:].shape, dtype=np.uint16)
            tifffile.imwrite(folder / name, pixels, photometric="rgb",
                             extrasamples="unassalpha" if pixels.shape[2] == 4 else None,
                             metadata=None, iccprofile=icc)
        else:
            Image.fromarray(pixels).save(folder / name, icc_profile=icc)
        print(name, target, sep="|", file=f)

binary = Path("managed/EditorTests/bin") / os.environ.get("CURVE_WARP_OUTPUT", "") / "Release/net10.0-windows"
subprocess.run(["dotnet", binary / "CurveWarp.EditorTests.dll",
                "--color", folder], check=True)
for name, pixels, icc, target in cases:
    path = str(folder / name)
    def read(suffix):
        data = np.fromfile(path + suffix, np.uint8).reshape(pixels.shape)
        return data if data.shape[2] == 3 else data[:, :, [2, 1, 0, 3]]

    actual = read(".display")
    if pixels.dtype == np.uint16:
        decoded = ((pixels.astype(np.uint32) + 128) // 257).astype(np.uint8)
        for suffix in (".out.tif", ".off.tif"):
            with tifffile.TiffFile(path + suffix) as image:
                assert image.pages[0].tags[34675].value == icc
        assert np.array_equal(tifffile.imread(path + ".out.tif"), tifffile.imread(path + ".off.tif"))
        # Independent double-precision Adobe RGB to analytical sRGB on genuine low bits.
        def matrix(profile):
            return np.array([getattr(profile, c + "_colorant")[0] for c in ("red", "green", "blue")])
        m = matrix(ImageCms.getOpenProfile(str(adobe)).profile) @ np.linalg.inv(matrix(ImageCms.createProfile("sRGB")))
        linear = np.clip((pixels[:, :, :3] / 65535.) ** (563 / 256) @ m, 0, 1)
        ref = np.where(linear <= .0031308, 12.92 * linear, 1.055 * linear ** (1 / 2.4) - .055)
        delta = np.abs(np.rint(255 * ref) - actual[:, :, :3])
        print("16-bit analytical max", delta.max(), "mean", delta.mean())
        assert delta.max() <= 1
    else:
        decoded = read(".decoded")
    if pixels.shape[2] == 4:
        assert np.array_equal(actual[:, :, 3], decoded[:, :, 3])
    # The untagged assumption uses analytic sRGB. Serializing the reference
    # quantizes the colorants and tone curve to ICC fixed point.
    source = ImageCms.ImageCmsProfile(io.BytesIO(icc)) if icc else ImageCms.createProfile("sRGB")
    expected = ImageCms.profileToProfile(Image.fromarray(decoded[:, :, :3]), source, str(target),
                                         renderingIntent=1, flags=ImageCms.Flags.NOOPTIMIZE)
    if name == "display.png":
        # Untagged diagnostic triptych of device codes for visual comparison.
        Image.fromarray(np.hstack([decoded, actual, np.asarray(expected)])).save(folder / "comparison.png")
    error = np.abs(actual[:, :, :3].astype(int) - np.asarray(expected))
    if pixels.dtype == np.uint16:
        error = error[:-32]
    print(name, "LittleCMS max", error.max(), "mean", error.mean())
    assert error.max() <= 1

# Encoded vs linear-light sampling at horizontal half-pixel offsets.
photo = astronaut().astype(float) / 255
def mid(x):
    return (x[:, :-1] + x[:, 1:]) / 2
linear = mid(np.where(photo <= .04045, photo / 12.92, ((photo + .055) / 1.055) ** 2.4))
difference = 255 * (np.where(linear <= .0031308, linear * 12.92,
                             1.055 * linear ** (1 / 2.4) - .055) - mid(photo))
print("Half-pixel sRGB photo linear minus encoded mean, p99, max",
      difference.mean(), np.percentile(difference, 99), difference.max())
