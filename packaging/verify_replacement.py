"""Check M9.3.4 disposable UI runs and fixed-geometry regression evidence."""
from pathlib import Path
from zipfile import ZipFile

from PIL import Image

from notices import DLL, LAB, PINS, SOURCE
from portable import DESKTOP, PLUGIN, digest, manifest, require, sha


def check_ui(product, directory, version, result, library):
    folder = LAB / directory
    pins = manifest(version, product)
    for name, pin in pins.items():
        require(sha(folder / name) == pin, name)
    require(pins[library] == DLL, library)
    proof, = folder.glob("proof-solve-SparseCholesky-*")
    pid = proof.name.split("-")[-1]
    require(Path(proof.read_text()) == folder / library, proof)
    before = Image.open(LAB / "photo.png")
    pixels = before.convert("RGB").tobytes()
    reference = folder / ("original-" + result)
    for stage in ("original", "clean", "marked", "restored"):
        path = folder / f"{stage}-{result}"
        require(sha(path) == sha(reference), path)
        log = (LAB / "logs" / f"{product}-{stage}.log").read_text()
        require(f"PASS {product} process " in log, stage)
        if stage == "marked":
            require(f"PASS {product} process {pid}" in log.splitlines(), proof)
        if product == PLUGIN:
            require("Sim exit 0" in log and "PASS trial 9 " in log, stage)
    if product == DESKTOP:
        require(sha(folder / "photo.png") == sha(LAB / "photo.png"), "input changed")
        with Image.open(reference) as image:
            require(image.size == before.size and image.mode == "RGB", reference)
            require(image.info["icc_profile"] == before.info["icc_profile"], "ICC")
            output = image.tobytes()
    else:
        require((folder / "source.raw").read_bytes() == pixels + before.info["icc_profile"], "host input")
        output = reference.read_bytes()
    require(len(output) == len(pixels) and output != pixels, "expected a nonidentity correction")
    print("PASS", product, "solver process", pid, "four outputs", sha(reference), "restored", len(pins))


def check_kit(path):
    with ZipFile(path) as kit:
        hashes = kit.read("SHA256.txt").decode().splitlines()
        require(len(hashes) + 1 == len(kit.namelist()), path)
        for line in hashes:
            pin, name = line.split("  ", 1)
            require(digest(kit.read(name)) == pin, name)
        require(digest(kit.read("Source/" + SOURCE)) == PINS[SOURCE], SOURCE)
        require(DLL in kit.read("NOTICE.txt").decode(), path)
        require(not any(n.lower().endswith((".exe", ".dll", ".8bf")) for n in kit.namelist()), path)
    print("PASS", path.name, sha(path))


if __name__ == "__main__":
    check_ui(DESKTOP, "trial-Desktop", "M9.3.1", "result.png", "CSparse.dll")
    check_ui(PLUGIN, "repeat-Photoshop", "M9.3.3", "returned.rgb", "Desktop/CSparse.dll")
    for depth in (8, 16):
        log = (LAB / "logs" / f"matched{depth}.log").read_text()
        for size in ("641, 479", "1537, 1023"):
            require(f"PASS prior build comparison RGB{depth} ({size})" in log, size)
        require(log.count("samples match Desktop") == 4, depth)
        require(len(list((LAB / "logs").glob(f"matched{depth}-SparseCholesky-*"))) >= 2, depth)
        print("PASS fixed geometry", depth)
    for product in (DESKTOP, PLUGIN):
        paths = list(LAB.glob(f"notices-*/Curve-Warp-{product}-*-notices-source.zip"))
        require(len(paths) >= 2 and len({sha(p) for p in paths}) == 1, product)
        check_kit(paths[0])
