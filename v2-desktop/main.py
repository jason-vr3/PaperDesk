"""No Qt import before diagnostics or worker dispatch."""

import ctypes
import json
import os
import sys
import tempfile
import time
from pathlib import Path
from paperdesk import __version__

START = time.perf_counter()
APP = f"轻页 PaperDesk Desktop v{__version__}"


def diagnose(error=None):
    root = Path(getattr(sys, "_MEIPASS", Path(__file__).parent.resolve()))
    report = {
        "product": APP,
        "os": list(sys.getwindowsversion())[:3],
        "architecture": ctypes.sizeof(ctypes.c_void_p) * 8,
        "python": sys.version.split()[0],
    }
    if getattr(sys, "frozen", False):
        report["libraries"] = {
            name: [str(p.relative_to(root)) for p in root.rglob(name)]
            for name in [
                "Qt5Core.dll",
                "Qt5Gui.dll",
                "qwindows.dll",
                "VCRUNTIME140.dll",
                "MSVCP140.dll",
                "python312.dll",
            ]
        }
    if error:
        report["error"] = type(error).__name__ + ": " + str(error).replace(str(root), "<program>")
    else:
        try:
            from PyQt5.QtCore import qVersion
            from PyQt5.QtWidgets import QApplication
            from paperdesk.app import configure_dpi

            configure_dpi()
            app = QApplication([])
            report["qt"] = qVersion()
            report["platform"] = app.platformName()
            report["screen_scale"] = app.primaryScreen().devicePixelRatio()
            import pymupdf

            report["pdf"] = pymupdf.VersionBind
        except Exception as err:
            report["error"] = type(err).__name__ + ": " + str(err).replace(str(root), "<program>")
    return json.dumps(report, ensure_ascii=False, indent=2)


def show_diagnostics(error=None):
    text = diagnose(error)
    try:
        with tempfile.NamedTemporaryFile(
            prefix="PaperDesk-Diagnostic-", suffix=".txt", mode="w", encoding="utf-8-sig", delete=False
        ) as out:
            out.write(text)
        where = out.name
    except OSError:
        where = "未能写入诊断报告"
    intro = "加载失败，请确认完整解压到新文件夹。" if '"error"' in text else "组件检查完成。"
    ctypes.windll.user32.MessageBoxW(
        None, intro + "\n\n" + text + "\n\n" + where, APP, 0x30 if error else 0x40
    )


if __name__ == "__main__":
    import multiprocessing

    multiprocessing.freeze_support()
    if "--diagnose" in sys.argv:
        if len(sys.argv) == 3:
            Path(sys.argv[2]).write_text(diagnose(), encoding="utf-8")
        else:
            show_diagnostics()
    elif "--self-check" in sys.argv:
        os.environ["QT_QPA_PLATFORM"] = "offscreen"
        os.environ.setdefault("QT_FONT_DPI", "96")
        try:
            from paperdesk.selfcheck import run

            run(sys.argv[2], START)
        except Exception:
            import traceback

            Path(sys.argv[2]).mkdir(exist_ok=True, parents=True)
            (Path(sys.argv[2]) / "failure.log").write_text(traceback.format_exc(), encoding="utf-8")
            raise SystemExit(1)
    else:
        try:
            from paperdesk.app import main

            main()
        except Exception as failure:
            show_diagnostics(failure)
            raise SystemExit(1)
