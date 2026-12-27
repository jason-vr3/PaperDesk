"""Visual orientation, image quality and bounded thumbnail regression checks."""

import os
import unittest
from dataclasses import replace
from io import BytesIO

os.environ["QT_QPA_PLATFORM"] = "offscreen"

import pymupdf as pdf
from PIL import Image
from PyQt5.QtCore import QRectF
from PyQt5.QtWidgets import QApplication

from paperdesk.app import Window
from paperdesk.core import Library, rotate_crop
from paperdesk.dialogs import CropDialog, ExportDialog
from paperdesk.jobs import OFFICE, SMALL, prepare

APP = QApplication.instance() or QApplication([])
COLORS = [(255, 0, 0), (0, 255, 0), (0, 0, 255), (255, 255, 0)]


def colored_sheet():
    pic = Image.new("RGB", (320, 240))
    for color, box in zip(
        COLORS, [(0, 0, 160, 120), (160, 0, 320, 120), (160, 120, 320, 240), (0, 120, 160, 240)]
    ):
        pic.paste(color, box)
    stream = BytesIO()
    pic.save(stream, "PNG")
    return stream.getvalue()


class VisualTests(unittest.TestCase):
    def setUp(self):
        self.window = Window()
        self.lib = self.window.library

    def tearDown(self):
        self.window.saved_state = self.window.state()
        self.window.close()
        self.window.deleteLater()

    def check_quadrants(self, page, initial):
        for degrees in (0, 90, 180, 270):
            with self.subTest(original=initial, rotation=degrees):
                item = replace(page, rotation=degrees)
                edit = CropDialog(self.window, item, self.lib)
                image = edit.canvas.pix.toImage()
                expected = COLORS[-((initial + degrees) // 90) % 4]
                self.assertEqual(
                    image.pixelColor(image.width() // 4, image.height() // 4).getRgb()[:3],
                    expected,
                )
                edit.canvas.crop = QRectF(0, 0, .5, .5)
                result = replace(item, crop=edit.value())
                edit.deleteLater()
                again = CropDialog(self.window, result, self.lib)
                self.assertEqual(again.canvas.crop, QRectF(0, 0, .5, .5))
                self.assertEqual(again.value(), result.crop)
                again.deleteLater()
                with self.lib.document([result], preserve=True) as out:
                    pix = out[0].get_pixmap()
                    self.assertEqual(pix.pixel(pix.width // 2, pix.height // 2), expected)
                    self.assertEqual(pix.width > pix.height, (initial + degrees) % 180 == 0)

    def test_crop_on_rotated_picture(self):
        self.check_quadrants(self.lib.add_image(colored_sheet(), "page.png")[0], 0)

    def test_existing_pdf_rotation_plus_editor_rotation(self):
        with pdf.open() as source:
            for initial in (0, 90, 180, 270):
                p = source.new_page(width=320, height=240)
                p.insert_image(p.rect, stream=colored_sheet())
                p.set_cropbox(pdf.Rect(10, 10, 310, 230))
                p.set_rotation(initial)
            pages = self.lib.add_pdf(source.tobytes(), "sheets.pdf")
        for n, page in enumerate(pages):
            self.check_quadrants(page, n * 90)

    def test_precise_inverse_and_repeated_edits(self):
        box = (.1103127, .2041753, .6950012, .9981234)
        for angle in (0, 90, 180, 270, -90, 360):
            self.assertEqual(rotate_crop(rotate_crop(box, angle), -angle), box)
        self.assertEqual(rotate_crop((.1, .2, .4, .8), 90), (.2, .1, .8, .4))
        with self.assertRaises(ValueError):
            rotate_crop(box, 45)

    def test_rotated_ratio_and_undo(self):
        w = self.window
        w.pages = self.lib.add_image(colored_sheet(), "page.png")
        w.rebuild(0)
        w.rotate(-90)
        d = CropDialog(w, w.pages[0], self.lib)
        d.show()
        APP.processEvents()
        d.canvas.apply_ratio(16 / 9)
        w.apply_edit([0], crop=d.value())
        d.close()
        before = w.pages[0]
        with self.lib.document([replace(before, is_image=False)], True) as out:
            ratio = out[0].rect.width / out[0].rect.height
            self.assertAlmostEqual(ratio, 16 / 9, delta=.01)
        w.undo()
        self.assertEqual(w.pages[0].rotation, 270)
        self.assertEqual(w.pages[0].crop, (0, 0, 1, 1))
        w.redo()
        self.assertEqual(w.pages[0], before)

    def test_long_scroll_releases_offscreen_icons_without_losing_page(self):
        w = self.window
        with pdf.open() as doc:
            for n in range(68):
                doc.new_page().insert_text((30, 50), str(n))
            w.pages = self.lib.add_pdf(doc.tobytes(), "long.pdf")
        w.rebuild(0)
        w.show()
        APP.processEvents()
        for i in [*range(len(w.pages)), 0]:
            w.list.scrollToItem(w.list.item(i))
            w.schedule_thumbnails()
            while w.pending:
                w.fill_thumbnail()
            self.assertFalse(w.list.item(i).icon().isNull())
        self.assertLessEqual(len(w.thumbnails), 32)
        self.assertTrue(w.list.item(67).icon().isNull())
        self.assertLess(len(w.icon_rows), 18)
        w.rotate(90)
        self.assertTrue(w.list.item(0).icon().isNull())
        w.undo()
        self.assertFalse(w.list.item(0).icon().isNull())

    def test_dialog_quality_controls(self):
        d = ExportDialog(self.window, 1, [0], mode="office")
        for idx, settings in ((1, OFFICE), (2, SMALL), (1, OFFICE)):
            d.kind.setCurrentIndex(idx)
            self.assertEqual((d.dpi.value(), d.quality.value()), settings)
        d.deleteLater()


class CompressionTests(unittest.TestCase):
    def setUp(self):
        self.lib = Library()
        self.addCleanup(self.lib.close)

    def test_jpeg_fast_path_rejects_truncation_and_keeps_full_resolution(self):
        stream = BytesIO()
        Image.effect_noise((1400, 800), 32).convert("RGB").save(stream, "JPEG")
        raw = stream.getvalue()
        with self.assertRaises(OSError):
            self.lib.add_image(raw[:len(raw) // 2], "partial.jpg")
        item = self.lib.add_image(raw, "original.jpg")[0]
        source = self.lib.source(item)
        info = source[0].get_images()[0]
        self.assertEqual(info[2:4], (1400, 800))
        self.assertEqual(source.xref_stream_raw(info[0]), raw)

    def document(self):
        with pdf.open() as doc:
            pic = Image.effect_noise((1300, 1300), 14).convert("RGB")
            stream = BytesIO()
            pic.save(stream, "JPEG", quality=98)
            p = doc.new_page(width=595, height=595)
            p.insert_image(p.rect, stream=stream.getvalue())
            p.insert_text((40, 50), "SEARCHABLE")
            p.draw_rect((120, 120, 180, 180), color=(1, 0, 0))
            return self.lib.add_pdf(doc.tobytes(), "office.pdf")

    def render(self, pages, mode, settings, goal=0):
        ticks = []
        data, baseline = prepare(
            self.lib.payload(pages), pages, True, (mode, *settings, goal),
            lambda n, _: ticks.append(n),
        )
        self.assertLessEqual(len(data), baseline)
        self.assertEqual(ticks, sorted(ticks))
        self.assertLessEqual(sum(57 <= n <= 95 for n in ticks), 4)
        return data

    def test_subsample_to_real_target_and_preserve_text_graphics(self):
        pages = self.document()
        sizes = []
        for mode, settings, expected in (
            ("lossless", OFFICE, 1300), ("office", OFFICE, 1240), ("small", SMALL, 661)
        ):
            data = self.render(pages, mode, settings)
            sizes.append(len(data))
            with pdf.open(stream=data, filetype="pdf") as doc:
                self.assertIn("SEARCHABLE", doc[0].get_text())
                self.assertTrue(doc[0].get_drawings())
                self.assertAlmostEqual(doc[0].get_images()[0][2], expected, delta=2)
        self.assertGreater(sizes[0], sizes[1])
        self.assertGreater(sizes[1], sizes[2])
        data = self.render(pages, "target", OFFICE, sizes[1])
        self.assertLessEqual(len(data), sizes[1])

    def test_text_only_keeps_lossless_master(self):
        from paperdesk.jobs import compress

        with pdf.open() as doc:
            doc.new_page().insert_text((30, 40), "SAMPLE")
            raw = doc.tobytes()
        ticks = []
        self.assertIs(compress(raw, "target", *SMALL, 1, lambda n, _: ticks.append(n)), raw)
        self.assertEqual(len(ticks), 1)
