"""Run against the *installed executable* in a private, synthetic Qt session."""

import json
import time
from pathlib import Path


def run(directory, start):
    from PyQt5.QtGui import QColor, QImage
    from PyQt5.QtWidgets import QApplication

    from .app import Window, configure_app, configure_dpi
    from .dialogs import CropDialog, ResultDialog
    from .jobs import atomic_write

    out = Path(directory).absolute()
    out.mkdir(parents=True, exist_ok=True)
    configure_dpi()
    app = QApplication([])
    if app.platformName() != "offscreen":
        raise RuntimeError("A separate offscreen clipboard is required")
    configure_app(app)
    window = Window()
    window.resize(1160, 760)
    window.show()
    app.processEvents()
    first = time.perf_counter() - start
    window.grab().save(str(out / "01-start.png"))
    from PIL import Image

    from .core import pdf

    doc = pdf.open()
    for n in range(30):
        p = doc.new_page(width=842 if n % 3 == 0 else 595, height=595 if n % 3 == 0 else 842)
        p.insert_text((46, 58), "PAPERDESK   /   STUDIO", fontsize=11, color=(0.1, 0.39, 0.79))
        p.insert_text((46, 110), "Monthly review", fontsize=29, color=(0.08, 0.2, 0.38))
        p.insert_text(
            (46, 141),
            f"Office documents     /     Page {n + 1} of 30",
            fontsize=12,
            color=(0.35, 0.49, 0.6),
        )
        w = p.rect.width
        for i in range(4):
            x = 46 + i * (w - 92) / 4
            p.draw_rect(pdf.Rect(x, 186, x + (w - 108) / 4, 261), fill=(0.92, 0.96, 1), color=None)
            p.insert_text(
                (x + 14, 212),
                ["REPORTS", "PROJECTS", "NOTES", "STATUS"][i],
                fontsize=9,
                color=(0.3, 0.42, 0.63),
            )
            p.insert_text(
                (x + 14, 245), ["29", "108", "12", "96%"][i], fontsize=21, color=(0.08, 0.3, 0.62)
            )
        p.insert_text((46, 318), "Monthly document activity", fontsize=16, color=(0.12, 0.23, 0.35))
        for i in range(15):
            x = 46 + i * (w - 92) / 15
            p.draw_rect(
                pdf.Rect(x, 492 - (65 + (i * 37) % 95), x + (w - 92) / 15 * 0.66, 492),
                fill=(0.3, 0.58, 0.97) if i % 4 != 1 else (0.4, 0.79, 0.72),
                color=None,
            )
        p.insert_text(
            (46, 550),
            "Prepared on this device    /    Synthetic sample",
            fontsize=10,
            color=(0.36, 0.48, 0.62),
        )
    fixture = out / "办公月报.pdf"
    doc.save(fixture)
    doc.close()
    img = Image.effect_noise((2200, 1350), 55).convert("RGB")
    photo = out / "扫描图片.jpg"
    img.save(photo, "JPEG", quality=98)
    window.import_files([fixture, photo])
    assert len(window.pages) == 31
    app.processEvents()
    window.render_preview()
    while window.pending:
        window.fill_thumbnail()
    app.processEvents()
    large_preview = window.scroll.viewport().height()
    row_height = window.edit_panel.height()
    assert window.tool_mode == "labels"
    assert row_height < 48
    assert large_preview > 530
    window.grab().save(str(out / "02-pages.png"))
    window.goto(1)
    app.processEvents()
    window.grab().save(str(out / "02-portrait.png"))
    window.goto(0)
    window.resize(830, 575)
    app.processEvents()
    window.render_preview()
    app.processEvents()
    assert window.scroll.verticalScrollBar().maximum() == 0
    assert window.scroll.horizontalScrollBar().maximum() == 0
    assert window.tool_mode == "narrow"
    assert all(not b.icon().isNull() and b.toolTip() for b in window.commands)
    window.grab().save(str(out / "03-small.png"))
    window.resize(1160, 760)
    window.apply_theme("dark")
    app.processEvents()
    window.render_preview()
    window.grab().save(str(out / "04-dark.png"))
    window.apply_theme("light")
    window.goto(30)
    window.rotate(90)
    crop = CropDialog(window, window.pages[30], window.library)
    assert crop.canvas.pix.width() < crop.canvas.pix.height()
    crop.show()
    app.processEvents()
    crop.canvas.apply_ratio(1)
    crop.grab().save(str(out / "05-crop.png"))
    window.apply_edit([30], crop=crop.value())
    assert window.pages[30].crop != (0, 0, 1, 1)
    crop.close()
    window.copy_pages()
    window.paste()
    assert len(window.pages) == 32
    assert window.pages[31].rotation == 90
    assert window.pages[31].crop == window.pages[30].crop
    assert window.pages[31].uid != window.pages[30].uid
    window.undo()
    window.undo()
    window.undo()
    window.set_orientation("portrait")
    window.rotate(90)
    assert window.preview.pixmap().height() > window.preview.pixmap().width()
    window.undo()
    window.undo()
    window.duplicate()
    window.delete()
    assert len(window.pages) == 31
    image = QImage(120, 80, QImage.Format_RGB32)
    image.fill(QColor("#cc7643"))
    app.clipboard().setImage(image)
    window.paste()
    assert len(window.pages) == 32
    window.undo()
    settings = ("target", 150, 80, 1000000)
    data, baseline = window.run_job(
        "export", (window.library.payload(window.pages), window.pages, False, settings)
    )
    assert len(data) < baseline
    atomic_write(out / "merged.pdf", data)
    with pdf.open(out / "merged.pdf") as check:
        assert len(check) == 31 and "Monthly review" in check[0].get_text()
        assert check[0].rect.width > check[0].rect.height
        assert check[1].rect.width < check[1].rect.height
        check[0].get_pixmap().save(str(out / "06-render.png"))
    result = ResultDialog(window, data, baseline, 1000000, baseline)
    result.show()
    app.processEvents()
    result.render()
    result.grab().save(str(out / "07-export.png"))
    result.close()
    result.doc.close()
    window.saved_state = window.state()
    window.close()
    (out / "selfcheck.json").write_text(
        json.dumps(
            {
                "status": "passed",
                "qt": app.platformName(),
                "toolbar_height": row_height,
                "preview_height": large_preview,
                "device_scale": app.primaryScreen().devicePixelRatio(),
                "first_window_seconds_after_python_entry": round(first, 3),
                "pages": 31,
                "lossless_bytes": baseline,
                "target_bytes": 1000000,
                "result_bytes": len(data),
                "checks": [
                    "import subprocess",
                    "paste",
                    "rotated and cropped page copy",
                    "mixed A4",
                    "crop",
                    "fixed paper",
                    "copy/delete",
                    "undo",
                    "target compression",
                    "background export",
                    "retained text",
                    "preview",
                    "dark mode",
                ],
            },
            indent=2,
        ),
        encoding="utf-8",
    )
