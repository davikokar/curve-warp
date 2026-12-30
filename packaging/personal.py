"""Assemble a private recovery ZIP from the pinned M9.3.4 artifacts only."""
from pathlib import Path
from tempfile import mkdtemp
from zipfile import ZipFile, ZipInfo

from portable import BUILD, DESKTOP, PLUGIN, digest, manifest, require, sha

LAB = BUILD / "M9_3_5"
INPUT = BUILD / "M9_3_4"
PINS = {
    DESKTOP: ("M9.3.1", "FAD99D65464CD77E6E5EA07FBC6D0E12269EE06D2AFB647B9B8402A18C27489E",
              "B5A0789E93D69C98FEB03C856F819973835E6F1A06389659CDDC6BDCE24F4EFC"),
    PLUGIN: ("M9.3.3", "BBC5CA5932C041183BD706D4D2FB65BF37EACD330CD725F813A8760FD966B459",
             "A4BA18BFB603DCDF675D38E07E02EF01E54FF6A52CB91E371834CCA6154007ED"),
}


def build():
    files = {"START-HERE.txt": Path(__file__).with_name("Personal.txt").read_bytes()}
    for product, (version, program, notices) in PINS.items():
        stem = f"Curve-Warp-{product}-{version}"
        for directory, suffix, pin in (("Backups/Portable", "win-x64", program),
                                       ("Delivery", "notices-source", notices)):
            name = f"{stem}-{suffix}.zip"
            path = INPUT / directory / name
            data = path.read_bytes()
            require(digest(data) == pin, path)
            files[f"{product}/{name}"] = data
        with ZipFile(INPUT / "Backups/Portable" / f"{stem}-win-x64.zip") as archive:
            pins = manifest(version, product)
            names = [n for n in archive.namelist() if n.startswith("payload/")]
            require(sorted(names) == sorted("payload/" + n for n in pins), product)
            for name, pin in pins.items():
                require(digest(archive.read("payload/" + name)) == pin, name)
            print(product, version, len(pins), "files verified")
    files["SHA256.txt"] = "".join(f"{digest(b)}  {n}\n" for n, b in sorted(files.items())).encode()
    LAB.mkdir(exist_ok=True)
    path = Path(mkdtemp(dir=LAB, prefix="kit-")) / "Curve-Warp-0.5-personal-win-x64.zip"
    with ZipFile(path, "x") as archive:
        for name, data in sorted(files.items()):
            archive.writestr(ZipInfo(name), data)
    with ZipFile(path) as archive:
        require(sorted(archive.namelist()) == sorted(files), path)
        for name, data in files.items():
            require(archive.read(name) == data, name)
    print(sha(path), path)
    return path


if __name__ == "__main__":
    build()
