"""Build and validate the portable Desktop package using a local virtual environment."""

import hashlib
import importlib.metadata as meta
import json
import os
import shutil
import subprocess
import sys
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
os.chdir(ROOT)
sys.path.insert(0, str(ROOT))
from paperdesk import __version__  # noqa: E402

release = ROOT / "release"
release.mkdir(exist_ok=True)
exe = "PaperDesk-Desktop"
portable = ROOT / "dist" / exe
if "--repack" not in sys.argv:
    cmd = [sys.executable, "-m", "PyInstaller", "--noconfirm", "scripts/desktop.spec"]
    subprocess.run(cmd, check=True)
if "--freeze-only" in sys.argv:
    raise SystemExit(0)
subprocess.run(
    [
        os.path.join(os.environ["WINDIR"], "Microsoft.NET", "Framework64", "v4.0.30319", "csc.exe"),
        "/nologo",
        "/codepage:65001",
        "/target:winexe",
        "/platform:x64",
        "/optimize+",
        "/win32icon:" + str(ROOT / "assets/PaperDesk.ico"),
        "/out:" + str(portable / "PaperDesk-Diagnostics.exe"),
        str(ROOT / "scripts/Diagnostics.cs"),
    ],
    check=True,
)
licenses = portable / "licenses"
licenses.mkdir(exist_ok=True)
for file in (ROOT / "legal").glob("*.txt"):
    shutil.copy2(file, licenses / file.name)
shutil.copy2(Path(sys.base_prefix) / "LICENSE.txt", licenses / "CPython.txt")
for name in ("PyQt5", "PyQt5-Qt5", "PyQt5-sip", "PyMuPDF", "Pillow", "PyInstaller"):
    pkg = meta.distribution(name)
    for file in pkg.files or []:
        if any(x in file.name.lower() for x in ("copying", "license", "notice")):
            src = Path(pkg.locate_file(file))
            if src.is_file():
                shutil.copy2(src, licenses / (name + "-" + file.name))
docs = [
    "README.md",
    "LICENSE",
    "THIRD_PARTY_NOTICES.md",
    "AI_ASSISTANCE.md",
    "VALIDATION.md",
    "NOTICE",
]
for f in docs:
    shutil.copy2(f, portable / f)
(portable / "assets").mkdir(exist_ok=True)
shutil.copy2(ROOT / "assets/screenshot.png", portable / "assets/screenshot.png")
outputs = []
for suffix in ("Windows-x64", "source"):
    output = release / f"PaperDesk-Desktop-v{__version__}-{suffix}.zip"
    outputs.append(output)
    with zipfile.ZipFile(output, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
        if suffix == "Windows-x64":
            for f in portable.rglob("*"):
                if f.is_file():
                    archive.write(f, Path(exe) / f.relative_to(portable))
        else:
            for f in docs + [
                "main.py",
                "requirements.txt",
                "requirements-build.txt",
                "build.ps1",
                ".gitignore",
            ]:
                archive.write(f, Path("v2-desktop") / f)
            for d in ("paperdesk", "tests", "scripts", "assets", "legal"):
                for f in (ROOT / d).rglob("*"):
                    if f.is_file() and "__pycache__" not in f.parts:
                        archive.write(f, Path("v2-desktop") / f.relative_to(ROOT))
hashes = {f.name: hashlib.sha256(f.read_bytes()).hexdigest() for f in outputs}
(release / f"SHA256-v{__version__}.json").write_text(json.dumps(hashes, indent=2), encoding="utf-8")
print(json.dumps({f.name: f.stat().st_size for f in outputs}, indent=2))
