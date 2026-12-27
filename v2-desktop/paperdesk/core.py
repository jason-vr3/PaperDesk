"""Local PDF page composition. No networking or persistent document storage."""

from __future__ import annotations

import os
import tempfile
import uuid
from dataclasses import dataclass, replace
from io import BytesIO
from pathlib import Path

from . import __author__, __version__


class LazyPDF:
    """Avoid loading the native PDF engine before a user opens a file."""

    def __getattr__(self, name):
        import pymupdf

        globals()["pdf"] = pymupdf
        return getattr(pymupdf, name)


pdf = LazyPDF()

A4 = (595.2756, 841.8898)
IMAGE_EXTENSIONS = {".png", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff", ".webp"}


def rotate_crop(crop, degrees):
    """Rotate a normalized box clockwise in the visible page's coordinate space."""
    x0, y0, x1, y1 = crop
    if degrees % 90:
        raise ValueError("裁剪只支持 90 度的整数倍旋转。")
    for _ in range((degrees % 360) // 90):
        x0, y0, x1, y1 = 1 - y1, x0, 1 - y0, x1
    return tuple(round(max(0.0, min(1.0, value)), 7) for value in (x0, y0, x1, y1))


@dataclass(frozen=True)
class Page:
    source: str
    number: int
    label: str
    rotation: int = 0
    uid: str = ""
    orientation: str = "auto"
    is_image: bool = False
    margin: float = 0
    crop: tuple = (0.0, 0.0, 1.0, 1.0)

    def visible(self, rect):
        x0, y0, x1, y1 = self.crop
        return pdf.Rect(
            rect.x0 + x0 * rect.width,
            rect.y0 + y0 * rect.height,
            rect.x0 + x1 * rect.width,
            rect.y0 + y1 * rect.height,
        )


class Library:
    def __init__(self):
        self.documents: dict[str, pdf.Document] = {}
        self.sizes = {}
        self.sources = {}
        self.origin_bytes = {}

    def add_pdf(self, data: bytes, label: str, password: str = "") -> list[Page]:
        doc = pdf.open(stream=data, filetype="pdf")
        try:
            authentication = 0
            if doc.needs_pass:
                authentication = doc.authenticate(password)
                if not authentication:
                    raise ValueError("PDF 需要密码，或密码不正确。")
            if doc.is_encrypted:
                raise ValueError("无法解密此 PDF。")
            if not len(doc):
                raise ValueError("PDF 中没有页面。")
            if not (doc.permissions & pdf.PDF_PERM_MODIFY) and not (authentication & 4):
                raise ValueError("该 PDF 限制修改，请使用有修改权限的版本。")
            # Bake visible comments/form appearances, keeping page text as text.
            # This also makes resized and original-size exports behave consistently.
            doc.bake(annots=True, widgets=True)
            key = uuid.uuid4().hex
            self.sizes[key] = [(p.rect.width, p.rect.height) for p in doc]
            self.documents[key] = doc
            self.origin_bytes[key] = len(data)
            self.sources[key] = doc.tobytes(garbage=1, deflate=True, encryption=pdf.PDF_ENCRYPT_NONE)
            return [Page(key, i, label, uid=uuid.uuid4().hex) for i in range(len(doc))]
        except Exception:
            doc.close()
            raise

    def add_image(self, data: bytes, label: str) -> list[Page]:
        from PIL import Image, ImageOps

        with Image.open(BytesIO(data)) as opened:
            if opened.format == "JPEG" and opened.mode == "RGB" and opened.getexif().get(274, 1) == 1:
                # Check for incomplete JPEGs at the decoder's smallest output
                # scale, but embed the original full-resolution stream.
                payload = data
                w, h = opened.size
                opened.draft("RGB", (1, 1))
                opened.load()
            else:
                ImageOps.exif_transpose(opened, in_place=True)
                if opened.mode in ("RGBA", "LA") or "transparency" in opened.info:
                    rgba = opened if opened.mode == "RGBA" else opened.convert("RGBA")
                    image = Image.new("RGB", rgba.size, "white")
                    image.paste(rgba, mask=rgba.getchannel("A"))
                else:
                    image = opened if opened.mode == "RGB" else opened.convert("RGB")
                w, h = image.size
                stream = BytesIO()
                image.save(stream, format="PNG", compress_level=2)
                payload = stream.getvalue()
        with pdf.open() as doc:
            # Physical image dimensions are only used before fitting to A4.
            factor = min(1, 14400 / max(w, h))
            page = doc.new_page(width=max(1, w * factor), height=max(1, h * factor))
            page.insert_image(page.rect, stream=payload)
            data_pdf = doc.tobytes(deflate=True)
        items = [replace(p, is_image=True) for p in self.add_pdf(data_pdf, label)]
        self.origin_bytes[items[0].source] = len(data)
        return items

    def payload(self, pages):
        return {
            p.source: (self.sources[p.source], self.sizes[p.source], self.origin_bytes[p.source])
            for p in pages
        }

    def register(self, data):
        for key, (raw, sizes, length) in data.items():
            self.sources[key] = raw
            self.sizes[key] = sizes
            self.origin_bytes[key] = length

    def source(self, page):
        if page.source not in self.documents:
            self.documents[page.source] = pdf.open(stream=self.sources[page.source], filetype="pdf")
        return self.documents[page.source]

    def collect(self, live):
        for key in list(self.sources):
            if key not in live:
                if key in self.documents:
                    self.documents.pop(key).close()
                del self.sources[key], self.sizes[key], self.origin_bytes[key]

    def page_size(self, item: Page, preserve: bool = False):
        """Visible dimensions include original PDF rotation and the user's rotation."""
        w, h = self.sizes[item.source][item.number]
        x0, y0, x1, y1 = item.crop
        w, h = w * (x1 - x0), h * (y1 - y0)
        if item.rotation % 180:
            w, h = h, w
        if preserve and not item.is_image:
            return w, h
        if item.orientation not in ("auto", "portrait", "landscape"):
            raise ValueError("未知的纸张方向。")
        landscape = item.orientation == "landscape" or (item.orientation == "auto" and w > h)
        return A4[::-1] if landscape else A4

    def compose_page(self, output: pdf.Document, item: Page, preserve: bool = False):
        source = self.source(item)
        if preserve and not item.is_image and item.crop == (0.0, 0.0, 1.0, 1.0):
            output.insert_pdf(source, from_page=item.number, to_page=item.number)
            if item.rotation:
                page = output[-1]
                page.set_rotation((page.rotation + item.rotation) % 360)
            return
        # MuPDF can place an unrotated source page directly and reuse its
        # resources. Isolate pages with /Rotate before normalizing that flag.
        number = item.number
        single = None
        try:
            if source[number].rotation:
                single = pdf.open()
                single.insert_pdf(source, from_page=number, to_page=number)
                single[0].remove_rotation()
                source, number = single, 0
            page = source[number]
            clip = item.visible(page.rect)
            if clip.is_empty or not page.rect.contains(clip):
                raise ValueError("请重新选择裁剪范围。")
            w, h = self.page_size(item, preserve)
            margin = 0 if preserve and not item.is_image else item.margin * 72 / 25.4
            target = output.new_page(width=w, height=h)
            if page.get_contents():
                target.show_pdf_page(
                    pdf.Rect(margin, margin, w - margin, h - margin),
                    source,
                    number,
                    keep_proportion=True,
                    clip=clip,
                    rotate=-item.rotation,
                )
        finally:
            if single is not None:
                single.close()

    def document(self, pages: list[Page], preserve=False):
        result = pdf.open()
        try:
            for page in pages:
                self.compose_page(result, page, preserve)
            return result
        except Exception:
            result.close()
            raise

    def export(self, pages: list[Page], destination: str, preserve=False):
        if not pages:
            raise ValueError("请先添加页面。")
        destination = str(Path(destination).absolute())
        fd, temporary = tempfile.mkstemp(
            prefix=".paperdesk-", suffix=".pdf", dir=Path(destination).parent
        )
        os.close(fd)
        try:
            with self.document(pages, preserve) as result:
                result.set_metadata(
                    {
                        "title": Path(destination).stem,
                        "creator": f"轻页 PaperDesk v{__version__} / {__author__}",
                    }
                )
                result.save(temporary, garbage=4, deflate=True)
            with pdf.open(temporary) as check:
                if len(check) != len(pages):
                    raise ValueError("导出页数校验失败。")
            os.replace(temporary, destination)
        finally:
            if os.path.exists(temporary):
                os.unlink(temporary)

    def close(self):
        for doc in self.documents.values():
            doc.close()
        self.documents.clear()
        self.sizes.clear()
        self.sources.clear()
        self.origin_bytes.clear()


def rotate_pages(pages: list[Page], indices: list[int], degrees: int):
    selected = set(indices)
    return [
        replace(p, rotation=(p.rotation + degrees) % 360) if i in selected else p
        for i, p in enumerate(pages)
    ]


def parse_pages(text: str, count: int) -> list[int]:
    if not text.strip():
        return list(range(count))
    result = []
    for part in text.replace("，", ",").split(","):
        pieces = part.strip().split("-")
        if len(pieces) == 1:
            values = [int(pieces[0])]
        elif len(pieces) == 2:
            start, end = map(int, pieces)
            if start > end:
                raise ValueError("页码范围应从小到大。")
            if start < 1 or end > count:
                raise ValueError(f"页码应在 1 至 {count} 之间。")
            values = range(start, end + 1)
        else:
            raise ValueError("页码格式示例：1,3-5")
        for value in values:
            if not 1 <= value <= count:
                raise ValueError(f"页码应在 1 至 {count} 之间。")
            if value - 1 not in result:
                result.append(value - 1)
    return result
