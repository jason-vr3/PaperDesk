"""Use Qt's private offscreen clipboard only. Never replace the user's clipboard."""

import os
import unittest
from dataclasses import replace
from io import BytesIO
from unittest.mock import patch

os.environ["QT_QPA_PLATFORM"] = "offscreen"

from PIL import Image
from PyQt5.QtCore import QPoint, Qt, QMimeData, QUrl
from PyQt5.QtGui import QImage
from PyQt5.QtTest import QTest
from PyQt5.QtWidgets import QApplication

from paperdesk import __version__
from paperdesk.app import Window
from tests.test_core import sample

APP = QApplication.instance() or QApplication([])


class PageCopyTests(unittest.TestCase):
    def setUp(self):
        self.assertEqual(APP.platformName(), "offscreen")
        self.clip = APP.clipboard()
        self.clip.setText("untouched")
        self.w = w = Window()
        w.show()
        w.activateWindow()
        APP.processEvents()
        self.assertTrue(w.version_label.isVisible())
        self.assertIn(f"v{__version__}", w.version_label.text())
        w.pages = w.library.add_pdf(sample(), "document.pdf")
        buf = BytesIO()
        Image.new("RGB", (400, 210), "red").save(buf, "PNG")
        w.pages.extend(w.library.add_image(buf.getvalue(), "photo.png"))
        w.rebuild(0)
        w.list.setFocus()
        APP.processEvents()
        self.assertTrue(w.version_label.isVisible())
        self.assertIn(f"v{__version__}", w.version_label.text())

    def tearDown(self):
        self.w.saved_state = self.w.state()
        self.w.close()
        self.w.deleteLater()

    def key(self, key):
        QTest.keyClick(APP.focusWidget(), key, Qt.ControlModifier)
        APP.processEvents()

    def test_shortcuts_multiselect_snapshot_and_independent_repeated_paste(self):
        w = self.w
        w.goto(1)
        w.list.item(3).setSelected(True)
        w.apply_edit([1, 3], rotation=270, margin=12, orientation="portrait",
                     crop=(.12, .03, .85, .76))
        originals = (w.pages[1], w.pages[3])
        old_state = w.state()
        self.key(Qt.Key_C)
        self.assertEqual(w.state(), old_state)
        self.assertEqual(w.copied_pages, originals)
        self.assertEqual(self.clip.text(), "untouched")
        self.assertEqual(w.paste_button.text(), "粘贴页面")
        w.rotate(90)
        w.goto(0)
        self.key(Qt.Key_V)
        self.assertEqual(w.selected(), [1, 2])
        for copy, original in zip(w.pages[1:3], originals):
            self.assertEqual(replace(copy, uid=original.uid), original)
        w.change_margin(1)
        QTest.mouseClick(w.paste_button, Qt.LeftButton)
        self.assertEqual(w.selected(), [3, 4])
        self.assertEqual(w.pages[1].margin, 5)
        self.assertEqual(w.pages[3].margin, 12)
        self.assertEqual(len({p.uid for p in w.pages}), 8)
        self.assertEqual(self.clip.text(), "untouched")
        with w.library.document([originals[0], w.pages[3]]) as result:
            self.assertEqual(result[0].get_pixmap().samples, result[1].get_pixmap().samples)
        pasted = w.state()
        w.undo()
        self.assertEqual(len(w.pages), 6)
        w.redo()
        self.assertEqual(w.state(), pasted)

    def test_delete_then_paste_after_source_eviction(self):
        w = self.w
        w.goto(3)
        w.rotate(90)
        w.copy_pages()
        original = w.pages[3]
        w.list.selectAll()
        w.delete()
        w.undo_stack.clear()
        w.rebuild()
        self.assertFalse(w.library.sources)
        self.assertTrue(w.empty_paste.isVisible())
        QTest.mouseClick(w.empty_paste, Qt.LeftButton)
        self.assertEqual(replace(w.pages[0], uid=original.uid), original)
        self.assertFalse(w.preview.pixmap().isNull())
        w.undo()
        self.assertEqual(w.pages, [])
        w.paste()
        self.assertEqual(w.pages[0].rotation, 90)

    def test_external_image_and_files_win_after_external_copy(self):
        w = self.w
        w.copy_pages()
        image = QImage(80, 120, QImage.Format_RGB32)
        image.fill(Qt.red)
        self.clip.setImage(image)
        self.assertFalse(w.copied_pages)
        self.assertFalse(w.copied_sources)
        self.assertEqual(w.paste_button.text(), "粘贴图片")
        self.key(Qt.Key_V)
        self.assertEqual(w.pages[-1].label, "粘贴图片.png")
        w.copy_pages()
        urls = QMimeData()
        url = QUrl.fromLocalFile("C:/samples/test.pdf")
        urls.setUrls([url])
        self.clip.setMimeData(urls)
        with patch.object(w, "import_files") as files:
            self.key(Qt.Key_V)
            files.assert_called_once_with([url.toLocalFile()])

    def test_page_number_keeps_native_copy_and_paste(self):
        w = self.w
        w.goto(1)
        w.copy_pages()
        w.focus_input()
        self.key(Qt.Key_C)
        self.assertEqual(self.clip.text(), "2")
        self.assertFalse(w.copied_pages)
        self.clip.setText("3")
        w.page_number.selectAll()
        self.key(Qt.Key_V)
        self.assertEqual(w.page_number.value(), 3)
        self.assertEqual(len(w.pages), 4)

    def test_toolbar_and_ctrl_d_duplicate_in_place(self):
        w = self.w
        w.apply_edit([0], rotation=90, margin=8, orientation="landscape",
                     crop=(0, .13, 1, .91))
        original = w.pages[0]
        button = next(b for b in w.commands if b.property("glyph") == "copy")
        QTest.mouseClick(button, Qt.LeftButton)
        self.key(Qt.Key_D)
        self.assertEqual(len(w.pages), 6)
        self.assertEqual(len({p.uid for p in w.pages}), 6)
        for copy in w.pages[1:3]:
            self.assertEqual(replace(copy, uid=original.uid), original)
        self.assertEqual(self.clip.text(), "untouched")

    def test_context_menu_and_new_document(self):
        w = self.w
        def choose(title):
            def trigger(menu, *_):
                next(a for a in menu.actions() if a.text().startswith(title)).trigger()
            with patch("paperdesk.app.QMenu.exec_", new=trigger):
                w.context(QPoint(25, 25))
        choose("复制页面")
        choose("粘贴页面")
        self.assertEqual(len(w.pages), 5)
        w.saved_state = w.state()
        w.new_document()
        self.assertFalse(w.copied_pages)
        self.assertFalse(w.copied_sources)
        self.assertEqual(self.clip.text(), "untouched")
