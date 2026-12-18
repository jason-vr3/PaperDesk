"""Independently parse browser-generated fixtures, then render a review sheet."""
from pathlib import Path

from PIL import Image
import pymupdf
from pypdf import PdfReader


OUT = Path(__file__).resolve().parent / "output"


def verify() -> None:
    mixed = PdfReader(OUT / "mixed.pdf", strict=True)
    assert not mixed.is_encrypted
    assert len(mixed.pages) == 10
    assert all("Searchable" in p.extract_text() for p in mixed.pages[:4])
    assert "jason-vr3" in mixed.metadata.creator
    assert abs(mixed.pages[4].mediabox.width - 297 * 72 / 25.4) < 0.01
    assert abs(mixed.pages[5].mediabox.width - 210 * 72 / 25.4) < 0.01
    compressed = PdfReader(OUT / "compressed.pdf", strict=True)
    assert len(compressed.pages) == 2
    assert all("Searchable scan" in p.extract_text() for p in compressed.pages)
    images = [p["/Resources"]["/XObject"].raw_get("/I") for p in compressed.pages]
    assert images[0] == images[1]
    image = images[0].get_object()
    assert image["/Filter"] == "/DCTDecode"
    assert image["/Width"] == 556 and image["/Height"] == 833
    with pymupdf.open(OUT / "chinese.pdf") as chinese:
        assert "办公文件" in chinese[0].get_text()
    sheet = Image.new("RGB", (5 * 236, 3 * 236), "#d8dfea")
    index = 0
    for name in ("mixed.pdf", "compressed.pdf", "chinese.pdf"):
        with pymupdf.open(OUT / name) as document:
            for page in document:
                scale = 220 / max(page.rect.width, page.rect.height)
                pix = page.get_pixmap(matrix=pymupdf.Matrix(scale, scale))
                thumb = Image.frombytes("RGB", (pix.width, pix.height), pix.samples)
                x = (index % 5) * 236 + (236 - pix.width) // 2
                y = (index // 5) * 236 + (236 - pix.height) // 2
                sheet.paste(thumb, (x, y))
                index += 1
    sheet.save(OUT / "review.png")
    print("PASS: parsed by pypdf, rendered by PyMuPDF, 13 pages in review.png")


if __name__ == "__main__":
    verify()
