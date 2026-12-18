"""Single-process workers. Only plain data travels across the private pipe."""

import os
import tempfile
from pathlib import Path

from . import __version__
from .core import IMAGE_EXTENSIONS, Library, pdf


def load_file(path, password="", data=None):
    source = Path(path)
    raw = data if data is not None else source.read_bytes()
    lib = Library()
    try:
        if source.suffix.lower() == ".pdf":
            items = lib.add_pdf(raw, source.name, password)
        elif source.suffix.lower() in IMAGE_EXTENSIONS:
            items = lib.add_image(raw, source.name)
        else:
            raise ValueError("仅支持 PDF 或常见图片。")
        return items, lib.payload(items)
    finally:
        lib.close()


def compress(raw, mode, dpi, quality, goal, tick):
    """Always recompress from the same master. Never rasterize text or vectors."""
    chosen = raw
    attempts = (
        [(dpi, quality)]
        if mode != "target"
        else [
            (220, 90),
            (180, 87),
            (150, 85),
            (130, 78),
            (110, 70),
            (96, 65),
            (82, 55),
            (72, 45),
            (60, 38),
        ]
    )
    if mode == "lossless" or (mode == "target" and len(chosen) <= goal):
        return chosen
    for i, (resolution, level) in enumerate(attempts):
        tick(57 + int(38 * i / len(attempts)), f"优化图片  ·  {resolution} DPI  /  质量 {level}")
        with pdf.open(stream=raw, filetype="pdf") as doc:
            doc.rewrite_images(
                dpi_threshold=resolution + 1, dpi_target=resolution, quality=level, bitonal=False
            )
            candidate = doc.tobytes(garbage=4, deflate=True, use_objstms=1)
        if len(candidate) < len(chosen):
            chosen = candidate
        if mode == "target" and len(chosen) <= goal:
            break
    return chosen


def prepare(payload, pages, preserve, settings, tick):
    lib = Library()
    lib.register(payload)
    try:
        with pdf.open() as out:
            for n, page in enumerate(pages):
                tick(int(53 * n / len(pages)), f"整理页面  ·  {n + 1} / {len(pages)}")
                lib.compose_page(out, page, preserve)
            out.set_metadata({"creator": f"PaperDesk Desktop v{__version__} / jason-vr3"})
            tick(54, "合并并移除重复内容")
            raw = out.tobytes(garbage=4, deflate=True, use_objstms=1)
        compressed = compress(raw, *settings, tick)
        tick(98, "核对文件与页数")
        with pdf.open(stream=compressed, filetype="pdf") as check:
            if len(check) != len(pages):
                raise ValueError("导出页数不符合预期，原文件未更改。")
            check[0].get_pixmap(matrix=pdf.Matrix(0.15, 0.15))
        return compressed, len(raw)
    finally:
        lib.close()


def atomic_write(filename, data):
    target = Path(filename)
    fd, path = tempfile.mkstemp(prefix=".paperdesk-", suffix=".tmp", dir=target.parent)
    try:
        with os.fdopen(fd, "wb") as stream:
            stream.write(data)
            stream.flush()
            os.fsync(stream.fileno())
        os.replace(path, target)
    finally:
        if os.path.exists(path):
            os.unlink(path)


def work(conn, kind, args):
    def tick(percent, message):
        conn.send(("progress", percent, message))

    try:
        if kind == "import":
            rows, docs, failures = [], {}, []
            for n, (name, password, data) in enumerate(args):
                tick(int(100 * n / len(args)), f"读取文档  ·  {n + 1} / {len(args)}")
                try:
                    items, payload = load_file(name, password, data)
                    rows.extend(items)
                    docs.update(payload)
                except Exception as exc:
                    failures.append((name, str(exc), len(rows)))
            result = (rows, docs, failures)
        else:
            result = prepare(*args, tick)
        conn.send(("ok", result))
    except Exception as exc:
        conn.send(("error", str(exc)))
    finally:
        conn.close()
