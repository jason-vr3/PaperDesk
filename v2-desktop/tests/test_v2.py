"""Additional tests for the Windows Desktop beta. All fixtures are synthetic."""

import os
import tempfile
import unittest
from dataclasses import replace
from pathlib import Path
from unittest.mock import patch

os.environ["QT_QPA_PLATFORM"] = "offscreen"
import pymupdf as pdf
from PyQt5.QtCore import QTimer
from PyQt5.QtWidgets import QApplication

from paperdesk.app import Window
from paperdesk.core import Library
from paperdesk.dialogs import ExportDialog, Progress
from paperdesk.jobs import atomic_write, load_file, prepare
from tests.test_core import sample

APP = QApplication.instance() or QApplication([])
LOSSLESS = ("lossless", 150, 85, 0)


def noop(*args):
    pass


class ExportTests(unittest.TestCase):
    def setUp(self):
        self.lib = Library()
        self.pages = self.lib.add_pdf(sample(), "资料.pdf")

    def tearDown(self):
        self.lib.close()

    def test_margin_and_crop_keep_searchable_text(self):
        page = replace(self.pages[0], crop=(0, 0, 0.89, 0.51), margin=10, rotation=90)
        with self.lib.document([page]) as doc:
            self.assertGreater(doc[0].rect.height, doc[0].rect.width)
            words = doc[0].get_text("words")
            self.assertIn("PAGE", [word[4] for word in words])
            self.assertTrue(all(min(word[0], word[1]) >= 28 for word in words))
            self.assertEqual(doc[0].get_text("dict")["blocks"][0]["lines"][0]["dir"], (0, 1))
        with self.lib.document(self.pages) as doc:
            self.assertIn("PAGE", doc[0].get_text())

    def test_visible_crop_uses_original_rotation(self):
        page = replace(self.pages[1], crop=(0.5, 0, 1, 1), rotation=270)
        with self.lib.document([page], True) as doc:
            self.assertAlmostEqual(doc[0].rect.width, 350, places=2)
            self.assertAlmostEqual(doc[0].rect.height, 225, places=2)
            self.assertIn("PAGE 2", doc[0].get_text())

    def test_invalid_crop_rejected(self):
        with self.assertRaises(ValueError):
            self.lib.document([replace(self.pages[0], crop=(1, 0, 0, 1))])

    def test_file_locked_does_not_overwrite(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / "目标.pdf"
            path.write_bytes(b"original")
            with patch("paperdesk.jobs.os.replace", side_effect=PermissionError):
                with self.assertRaises(PermissionError):
                    atomic_write(path, b"new")
            self.assertEqual(path.read_bytes(), b"original")
            self.assertEqual(list(path.parent.iterdir()), [path])

    def test_over_100_distinct_searchable_pages(self):
        with pdf.open() as source:
            for n in range(121):
                source.new_page().insert_text((80, 80), f"item {n:03}")
            pages = self.lib.add_pdf(source.tobytes(), "长文档.pdf")
        ticks = []
        data, baseline = prepare(
            self.lib.payload(pages), pages, False, LOSSLESS, lambda n, _: ticks.append(n)
        )
        self.assertEqual(len(data), baseline)
        self.assertEqual(ticks, sorted(ticks))
        with pdf.open(stream=data, filetype="pdf") as doc:
            self.assertEqual(len(doc), 121)
            for n in (0, 29, 99, 120):
                self.assertIn(f"item {n:03}", doc[n].get_text())

    def test_unachievable_goal_returns_smaller_candidate(self):
        data, baseline = prepare(
            self.lib.payload(self.pages), self.pages, True, ("target", 180, 85, 1), noop
        )
        self.assertLessEqual(len(data), baseline)
        with pdf.open(stream=data, filetype="pdf") as doc:
            self.assertEqual(doc[0].rect.width, 300)
            self.assertIn("PAGE 2", doc[1].get_text())


class DesktopTests(unittest.TestCase):
    def setUp(self):
        self.assertEqual(APP.platformName(), "offscreen")
        self.w = Window()
        self.w.pages = self.w.library.add_pdf(sample(), "工作.pdf")
        self.w.rebuild(0)

    def tearDown(self):
        self.w.saved_state = self.w.state()
        self.w.close()
        self.w.deleteLater()

    def test_compress_default_preserves_pdf_and_extracts(self):
        d = ExportDialog(self.w, 3, [1], "office", True)
        self.assertTrue(d.keep_pdf.isChecked())
        d.accept()
        self.assertEqual(d.indices, [1])
        self.assertEqual(d.settings[:3], ("office", 150, 85))
        normal = ExportDialog(self.w, 3, [1])
        self.assertFalse(normal.keep_pdf.isChecked())
        normal.scope.setCurrentIndex(2)
        normal.range.setText("1,3")
        normal.accept()
        self.assertEqual(normal.indices, [0, 2])

    def test_append_and_insert(self):
        pages, raw = load_file("新文件.pdf", data=sample())
        with patch.object(self.w, "run_job", return_value=(pages, raw, [])):
            self.w.import_files(["新文件.pdf"])
        self.assertEqual(self.w.pages[3:], pages)
        self.w.goto(1)
        pages, raw = load_file("另一个.pdf", data=sample())
        with patch.object(self.w, "run_job", return_value=(pages, raw, [])):
            self.w.import_files(["另一个.pdf"], "before")
        self.assertEqual(self.w.pages[1:4], pages)

    def test_password_retry_respects_input_order(self):
        first, raw1 = load_file("第一.pdf", data=sample())
        second, raw2 = load_file("第二.pdf", data=sample())
        jobs = [(second.copy(), raw2, [("第一.pdf", "需要密码", 0)]), (first, raw1, [])]
        with (
            patch.object(self.w, "run_job", side_effect=jobs),
            patch("paperdesk.app.QInputDialog.getText", return_value=("synthetic", True)),
        ):
            self.w.import_files(["第一.pdf", "第二.pdf"])
        self.assertEqual(self.w.pages[3:], first + second)

    def test_worker_cancel_does_not_change_pages(self):
        before = self.w.state()
        args = (self.w.library.payload(self.w.pages), self.w.pages, False, LOSSLESS)
        worker = Progress(self.w, "export", args)
        QTimer.singleShot(0, worker.reject)
        self.assertIsNone(worker.wait())
        self.assertFalse(worker.proc.is_alive())
        self.assertEqual(before, self.w.state())

    def test_visible_page_queue_is_bounded(self):
        self.w.pages = self.w.pages * 45
        self.w.show()
        self.w.rebuild(0)
        APP.processEvents()
        self.w.schedule_thumbnails()
        self.assertLess(len(self.w.pending), 20)
        self.assertTrue(self.w.list.item(120).icon().isNull())

    def test_duplicate_edit_is_independent(self):
        original = self.w.pages[0]
        self.w.duplicate()
        self.w.change_margin(2)
        self.assertEqual(self.w.pages[0], original)
        self.assertEqual(self.w.pages[1].margin, 10)
        self.assertNotEqual(self.w.pages[1].uid, original.uid)
        self.w.undo()
        self.w.undo()
        self.assertEqual(len(self.w.pages), 3)
