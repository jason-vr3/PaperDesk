"""Single-process workers. Only plain data travels across the private pipe."""

import os
import tempfile
from pathlib import Path

from . import __version__
from .core import IMAGE_EXTENSIONS, Library, pdf

OFFICE = (150, 80)
SMALL = (80, 50)
TARGET_LEVELS = (
    (220, 90), (180, 86), OFFICE, (130, 74), (110, 67), (96, 60), SMALL, (72, 43), (60, 35)
)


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


def image_options(resolution, quality):
    """Use the requested DPI rather than rounding downsampling to powers of two."""
    engine = pdf.mupdf
    opts = engine.PdfImageRewriterOptions()
    for kind in ("color_lossy", "color_lossless", "gray_lossy", "gray_lossless"):
        prefix = kind + "_image_"
        setattr(opts, prefix + "recompress_method", engine.FZ_RECOMPRESS_JPEG)
        setattr(opts, prefix + "recompress_quality", str(quality))
        setattr(opts, prefix + "subsample_method", engine.FZ_SUBSAMPLE_BICUBIC)
        setattr(opts, prefix + "subsample_threshold", resolution + 1)
        setattr(opts, prefix + "subsample_to", resolution)
    return opts


def compress(raw, mode, dpi, quality, goal, tick):
    """Always recompress from the same master. Never rasterize text or vectors."""
    chosen = raw
    if mode == "lossless" or (mode == "target" and len(chosen) <= goal):
        return chosen
    # Bracket the quality threshold instead of encoding a full document up
    # to nine times. Keep the best acceptable candidate actually measured.
    levels = TARGET_LEVELS if mode == "target" else [(dpi, quality)]
    low, high, count = 0, len(levels) - 1, 0
    while low <= high:
        index = (low + high) // 2
        resolution, level = levels[index]
        tick(57 + count * 10, f"优化图片  ·  {resolution} DPI  /  质量 {level}")
        with pdf.open(stream=raw, filetype="pdf") as doc:
            if count == 0 and not any(doc.get_page_images(n) for n in range(len(doc))):
                return raw
            doc.rewrite_images(options=image_options(resolution, level))
            candidate = doc.tobytes(garbage=4, deflate=True, use_objstms=1)
        if mode == "target" and len(candidate) <= goal:
            chosen = candidate
            high = index - 1
        else:
            low = index + 1
        if len(candidate) < len(chosen):
            chosen = candidate
        del candidate
        count += 1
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
    finally:
        lib.close()
    compressed = compress(raw, *settings, tick)
    tick(98, "核对文件与页数")
    with pdf.open(stream=compressed, filetype="pdf") as check:
        if len(check) != len(pages):
            raise ValueError("导出页数不符合预期，原文件未更改。")
        check[0].get_pixmap(matrix=pdf.Matrix(0.15, 0.15))
    return compressed, len(raw)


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
