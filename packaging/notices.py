"""Assemble offline notice and source companions for the two verified products."""
from pathlib import Path
from zipfile import ZipFile, ZipInfo, ZIP_DEFLATED
import tempfile
import xml.etree.ElementTree as ET

from portable import BUILD, DESKTOP, PLUGIN, digest, inputs, manifest, require, sha

LAB = BUILD / "M9_3_4"
REV = "c05df7b5da65314ed01f42c62f93808cf4781902"
SOURCE = f"CSparse-{REV}.zip"
DOTNET = "70751fcf866e05a69b085a8d9e233b5da81aef80"
DLL = "72196B618181362BC39AC28F1C638DC4C05ABBC4F96892AB9607F00E19B89454"
PINS = {
    SOURCE: "BD88293734FF41E02F30EA856BFBBC85B22EF063A7DBAF80E44C87B3EB6DB792",
    "wpf.txt": "D23DBA2FEE20C6B59D8F7088EE9ED372459C952A319B7CA90F3EEC370CC76EB9",
    "winforms.txt": "5A412B38EFAE0B162DC0893B319023F4CD14A8985A0F9F9AE01AC052B37A36EB",
}


def checked(path, pin):
    data = path.read_bytes()
    require(digest(data) == pin, path)
    return data


def common():
    package = BUILD / "M9_3_1/feed/csparse.4.4.1.nupkg"
    require(sha(package) == inputs("M9.3.1")["csparse.4.4.1"], package)
    with ZipFile(package) as archive:
        meta = ET.fromstring(archive.read("CSparse.nuspec"))
        require(meta.find(".//{*}repository").get("commit") == REV, "revision")
        require(meta.findtext(".//{*}license") == "LGPL-2.1-only", "license")
        require(digest(archive.read("lib/net10.0/CSparse.dll")) == DLL, "NuGet assembly")
    folder = f"CSparse.NET-{REV}/"
    files = {"Source/" + SOURCE: checked(LAB / SOURCE, PINS[SOURCE])}
    with ZipFile(LAB / SOURCE) as archive:
        require(archive.comment.decode() == REV and archive.testzip() is None, SOURCE)
        require(folder + "CSparse/CSparse.csproj" in archive.namelist(), SOURCE)
        files["Licenses/LGPL-2.1.txt"] = archive.read(folder + "LICENSE")
        files["Licenses/CSparse-README.md"] = archive.read(folder + "README.md")
    files["Source/BUILD.txt"] = Path(__file__).with_name("CSparse-build.txt").read_bytes()
    return files


def assemble(product, output):
    desktop = product == DESKTOP
    version = "M9.3.1" if desktop else "M9.3.3"
    payload = LAB / "Backups" / ("Curve Warp Desktop" if desktop else "Photoshop")
    dll = "CSparse.dll" if desktop else "Desktop/CSparse.dll"
    require(manifest(version, product)[dll] == sha(payload / dll) == DLL, product)
    files = common()
    licenses = LAB / "Backups/Curve Warp Desktop"
    pins = manifest("M9.3.1", DESKTOP)
    for name in ["DotNet.txt", "THIRD-PARTY-NOTICES.TXT", "WindowsDesktop.txt"]:
        key = "Licenses/" + name
        files[key] = checked(licenses / key, pins[key])
    for name in ("wpf.txt", "winforms.txt"):
        files["Licenses/" + name] = checked(LAB / name, PINS[name])
    notice = Path(__file__).with_name("ThirdParty.txt").read_text(encoding="utf-8")
    sections = notice.split("\n---\n")
    require(len(sections) == 3, "Expected common, Desktop and Photoshop sections")
    files["NOTICE.txt"] = (sections[0] + "\n" + sections[1 if desktop else 2]).format(
        product=product, version=version, rev=REV, dotnet=DOTNET, dll=dll, hash=DLL
    ).encode()
    files["SHA256.txt"] = "".join(f"{digest(data)}  {name}\n" for name, data in sorted(files.items())).encode()
    path = output / f"Curve-Warp-{product}-{version}-notices-source.zip"
    with ZipFile(path, "x") as archive:
        for name, data in sorted(files.items()):
            archive.writestr(ZipInfo(name), data, compress_type=ZIP_DEFLATED)
    with ZipFile(path) as archive:
        require(sorted(archive.namelist()) == sorted(files), path)
        for name, data in files.items():
            require(archive.read(name) == data, name)
    print(sha(path), path)


if __name__ == "__main__":
    target = Path(tempfile.mkdtemp(dir=LAB, prefix="notices-"))
    for product in (DESKTOP, PLUGIN):
        assemble(product, target)
