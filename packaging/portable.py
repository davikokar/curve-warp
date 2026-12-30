"""Build internal portable kits from verified milestone payloads."""
import argparse
import hashlib
import json
from pathlib import Path
import tempfile
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED

ROOT = Path(__file__).resolve().parents[1]
BUILD = ROOT / "build"
DESKTOP, PLUGIN = "Desktop", "Photoshop"
FOLDERS = {DESKTOP: "Curve Warp Desktop", PLUGIN: "Photoshop"}
MANIFEST = {DESKTOP: "Acceptance/Desktop.sha256", PLUGIN: "Photoshop.sha256"}
PINS = {
    "M9.3.3": {
        PLUGIN: "3FE1B81154EF7E36A6CA51347E1E51D0020FD545E03A3E4DDBB02703F1F3D6C5",
    },
    "M9.1": {
        DESKTOP: "495DD168D71960E79F9F5504D3B6035D59BB1F59DCFC39C095BDE0C505B7D4A1",
        PLUGIN: "B23968629A61E5CD8B42EF50654C39D37E1EE388E476187EDB3A0BC460C5C071",
    },
    "M9.2": {
        DESKTOP: "CE9F1AEBF637281005A2E111D7C568843D0DB814C2702C2957605D1D8A1020E4",
        PLUGIN: "C4771D4B1DEB75ADC9E20EFB80321124F3B2C9E5F3E3754FA221B99675E95A71",
    },
    "M9.3.1": {
        DESKTOP: "635CBFBCE1D9D17B5139AF099792CF65B90496844509E224C41D3B9D9C4E0421",
        PLUGIN: "DC9263E5F19D82A722FDDF55A418DAF5DC2A297F0621093BF34148571164F7A2",
    },
}
FEED = {
    "csparse.4.4.1": "826F26D6F251E2CAE794378C5E24012E19D0E34A4D6621713170C3A03DB694D5",
    "microsoft.netcore.app.runtime.win-x64.9.0.10": "35EAA2A0F67C8D9B91F2DD945943DA8197457971AA7F4180E3AB033B0BA6907C",
    "microsoft.windowsdesktop.app.runtime.win-x64.9.0.10": "229FBCF8D4F5EC6C4C62459FD677AE258C3A76D5EBD2E79A92C9581ADFA1F4ED",
}


def require(condition, message):
    if not condition:
        raise ValueError(message)


def digest(data):
    return hashlib.sha256(data).hexdigest().upper()


def sha(path):
    return digest(path.read_bytes())


def scratch(version):
    lab = BUILD / (version.replace(".", "_") if version in ("M9.3.1", "M9.3.3") else "M9_3")
    require(lab.resolve() == lab, "Unexpected build location")
    lab.mkdir(exist_ok=True)
    return Path(tempfile.mkdtemp(prefix="trial-", dir=lab))


def source(version):
    return BUILD / version.replace(".", "_") / "FinalCandidate"


def manifest(version, product):
    path = source(version) / MANIFEST[product]
    require(sha(path) == PINS[version][product], path)
    return {name.replace("\\", "/"): h for h, name in
            (line.split("  ", 1) for line in path.read_text().splitlines())}


def inputs(version):
    if version in ("M9.3.1", "M9.3.3"):
        return {
            "csparse.4.4.1": FEED["csparse.4.4.1"],
            "microsoft.netcore.app.runtime.win-x64.10.0.16": "E5ECD16B22CC7E7268A7974845E343F893749E17D60A0C5AF3913401C534BCFC",
            "microsoft.windowsdesktop.app.runtime.win-x64.10.0.16": "78F2004AA778CD044CDCB0250B4D389FF12C5263EB3BE856DD2DB9991BD4ECB2",
        }
    return FEED


def provenance(version):
    feed = BUILD / ("M9_3_1/feed" if version in ("M9.3.1", "M9.3.3") else "M7/feed")
    result = {}
    for package, pin in inputs(version).items():
        path = feed / (package + ".nupkg")
        require(sha(path) == pin, path)
        with ZipFile(path) as archive:
            for name in archive.namelist():
                if name.lower().endswith((".dll", ".exe")):
                    result[digest(archive.read(name))] = (package, name)
    return result


def package(folder, version, product, origins):
    base = source(version) / FOLDERS[product]
    expected = manifest(version, product)
    require({p.relative_to(base).as_posix() for p in base.rglob("*") if p.is_file()}
            == set(expected), "Unexpected package contents")
    inventory = {}
    path = folder / f"Curve-Warp-{product}-{version}-win-x64.zip"
    with ZipFile(path, "x") as archive:
        def add(name, data):
            entry = ZipInfo(name, (1980, 1, 1, 0, 0, 0))
            archive.writestr(entry, data, compress_type=ZIP_DEFLATED, compresslevel=1)

        for name, pin in sorted(expected.items()):
            data = (base / name).read_bytes()
            require(digest(data) == pin, name)
            if pin in origins:
                component, member = origins[pin]
            else:
                if name.endswith((".dll", ".exe", ".8bf")):
                    require(Path(name).name in {"CurveWarp.Desktop.exe", "CurveWarp.8bf",
                            "CurveWarp.Desktop.dll", "CurveWarp.Editing.dll", "CurveWarp.Engine.dll"}, name)
                component, member = "Application or accompanying files", name
            inventory[name] = dict(sha256=pin, size=len(data), component=component, member=member)
            add("payload/" + name, data)
        # Separate from the host discovery directory and the pinned executable files.
        if product == PLUGIN:
            notice = "Licenses/LGPL-2.1.txt"
            desktop = "M9.3.1" if version == "M9.3.3" else version
            data = (source(desktop) / FOLDERS[DESKTOP] / notice).read_bytes()
            require(digest(data) == manifest(desktop, DESKTOP)[notice], notice)
            add(notice, data)
            notice_text = Path(__file__).with_name("Photoshop.txt").read_bytes()
            if version in ("M9.3.1", "M9.3.3"):
                notice_text = notice_text.replace(b".NET 9 ", b".NET 10 ")
            add("NOTICE.txt", notice_text)
        report = json.dumps(dict(product=product, version=version, files=inventory,
                                 inputs=inputs(version)), indent=2, sort_keys=True).encode()
        add("inventory.json", report)
    path.with_suffix(".json").write_bytes(report)
    checksum = sha(path)
    path.with_suffix(".sha256").write_text(checksum + "  " + path.name + "\n", encoding="ascii")
    print(path.name, len(expected), checksum, flush=True)
    return path


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--version", choices=PINS, default="M9.3.1")
    parser.add_argument("--product", choices=FOLDERS, required=True)
    args = parser.parse_args()
    if args.product not in PINS[args.version]:
        parser.error("M9.3.3 changes only Photoshop. Use M9.3.1 for Desktop.")
    output = scratch(args.version)
    print(output)
    package(output, args.version, args.product, provenance(args.version))
