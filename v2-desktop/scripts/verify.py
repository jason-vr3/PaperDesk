"""Smoke test the exact portable ZIP using a new, private extraction directory."""

import hashlib
import json
import os
import subprocess
import sys
import tempfile
import zipfile
from pathlib import Path

import pefile

ROOT = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(ROOT))
from paperdesk import __version__  # noqa: E402


def inspect_binaries(folder):
    binaries = [p for p in folder.rglob("*") if p.suffix.lower() in {".exe", ".pyd", ".dll"}]
    runtime_exports = {}
    failures, imports = [], []
    for file in binaries:
        pe = pefile.PE(str(file), fast_load=True)
        pe.parse_data_directories(
            directories=[
                pefile.DIRECTORY_ENTRY["IMAGE_DIRECTORY_ENTRY_IMPORT"],
                pefile.DIRECTORY_ENTRY["IMAGE_DIRECTORY_ENTRY_EXPORT"],
            ]
        )
        if pe.FILE_HEADER.Machine != pefile.MACHINE_TYPE["IMAGE_FILE_MACHINE_AMD64"]:
            failures.append(f"Not x64: {file.name}")
        if file.name.lower().startswith(("msvcp140", "vcruntime140")):
            exports = {sym.name for sym in pe.DIRECTORY_ENTRY_EXPORT.symbols}
            key = file.name.lower()
            runtime_exports[key] = runtime_exports.get(key, exports) & exports
        for dep in getattr(pe, "DIRECTORY_ENTRY_IMPORT", ()):
            name = dep.dll.decode("ascii").lower()
            for symbol in dep.imports:
                if symbol.name in (b"SetThreadDescription", b"GetThreadDescription"):
                    failures.append(f"{file.name} directly imports {symbol.name!r}")
                if name.startswith(("msvcp140", "vcruntime140")) and symbol.name:
                    imports.append((file.name, name, symbol.name))
        pe.close()
    for file, library, sym in imports:
        if sym not in runtime_exports.get(library, ()):
            failures.append(f"{file} missing {library}!{sym!r}")
    return dict(files_scanned=len(binaries), runtime=sorted(runtime_exports), import_errors=failures)


def verify(app, out):
    out = out.absolute()
    out.mkdir(parents=True, exist_ok=True)
    env = os.environ.copy()
    for variable in (
        "PYTHONHOME",
        "PYTHONPATH",
        "QT_PLUGIN_PATH",
        "QT_QPA_PLATFORM_PLUGIN_PATH",
        "QT_QPA_PLATFORM",
    ):
        env.pop(variable, None)
    env["PATH"] = os.path.join(os.environ["SystemRoot"], "System32")
    audit = inspect_binaries(app)
    (out / "imports.json").write_text(json.dumps(audit, indent=2), encoding="utf-8")
    print(json.dumps(audit, indent=2)[:1200], flush=True)
    if "--audit-only" in sys.argv:
        return
    exe = app / "PaperDesk-Desktop.exe"
    subprocess.run(
        [exe, "--diagnose", out / "diagnose.json"], check=True, cwd=out, timeout=30, env=env
    )
    diag = json.loads((out / "diagnose.json").read_text(encoding="utf-8"))
    print(diag, flush=True)
    assert "error" not in diag and diag["qt"] == "5.15.2" and diag["platform"] == "windows"
    helper = app / "PaperDesk-Diagnostics.exe"
    if helper.exists():
        subprocess.run([helper, out / "diagnostics.txt"], check=True, cwd=out, timeout=30, env=env)
        diag_text = (out / "diagnostics.txt").read_text(encoding="utf-8-sig")
        assert "未找到" not in diag_text and "无法读取" not in diag_text
    elif "--dist" not in sys.argv:
        raise FileNotFoundError(helper)
    subprocess.run([exe, "--self-check", out], check=True, cwd=out, timeout=100, env=env)
    check = json.loads((out / "selfcheck.json").read_text(encoding="utf-8"))
    assert check["status"] == "passed"
    print(check, flush=True)
    assert not audit["import_errors"], "See tmp/verified/imports.json"


if __name__ == "__main__":
    out = ROOT / "tmp" / "verified"
    out.mkdir(parents=True, exist_ok=True)
    if "--dist" in sys.argv:
        verify(ROOT / "dist" / "PaperDesk-Desktop", out)
    else:
        release = ROOT / "release"
        sums = json.loads((release / f"SHA256-v{__version__}.json").read_text(encoding="utf-8"))
        assert len(sums) == 2
        with tempfile.TemporaryDirectory(dir=ROOT / "tmp", prefix="解压验证 ") as d:
            for name, sha in sums.items():
                file = release / name
                assert hashlib.sha256(file.read_bytes()).hexdigest() == sha
                with zipfile.ZipFile(file) as z:
                    assert z.testzip() is None
                    if "Windows-x64" in name:
                        z.extractall(d)
            verify(Path(d) / "PaperDesk-Desktop", out)
