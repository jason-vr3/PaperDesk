"""The compact v2 editor uses device-independent sizes and remains usable at 150%."""

import os
import unittest
from unittest.mock import patch

os.environ["QT_QPA_PLATFORM"] = "offscreen"
os.environ.setdefault("QT_FONT_DPI", "96")

from PyQt5.QtCore import Qt
from PyQt5.QtTest import QTest
from PyQt5.QtWidgets import QApplication, QStyle, QStyleOptionSpinBox

from paperdesk.app import Window, configure_app, configure_dpi
from paperdesk.dialogs import ExportDialog, ResultDialog
from tests.test_core import sample

if not QApplication.instance():
    configure_dpi()
APP = QApplication.instance() or QApplication([])
configure_app(APP)


class LayoutTests(unittest.TestCase):
    def setUp(self):
        self.w = w = Window()
        w.apply_theme("light")
        w.pages = w.library.add_pdf(sample(), "年度汇总表-2026.pdf")
        w.rebuild(0)
        w.resize(1160, 760)
        w.show()
        self.settle()

    def settle(self):
        for _ in range(3):
            APP.processEvents()
        self.w.render_preview()
        APP.processEvents()

    def tearDown(self):
        self.w.saved_state = self.w.state()
        self.w.close()
        self.w.deleteLater()

    def test_wide_toolbar_and_reading_area(self):
        w = self.w
        self.assertEqual(w.tool_mode, "labels")
        self.assertLess(w.edit_panel.height(), 48)
        self.assertGreater(w.scroll.viewport().height(), 530)
        self.assertEqual(
            [b.text() for b in w.commands], ["撤销", "重做", "左转", "右转", "裁剪", "复制", "删除"]
        )
        self.assertEqual(w.add.font().pixelSize(), 13)
        self.assertEqual(w.signature.font().pixelSize(), 11)
        self.assertEqual(w.left.width(), 225)
        self.assertTrue(all(b.text() and b.accessibleName() for b in w.commands))

    def test_no_missing_or_overlapping_controls_at_breakpoints(self):
        w = self.w
        w.apply_edit([0], margin=38.5)
        for width, height in [
            (760, 450),
            (800, 540),
            (830, 575),
            (875, 540),
            (876, 540),
            (880, 540),
            (990, 575),
            (995, 600),
            (996, 600),
            (1000, 680),
            (1160, 760),
            (1400, 900),
        ]:
            with self.subTest(size=(width, height)):
                w.resize(width, height)
                self.settle()
                self.assertEqual((w.width(), w.height()), (width, height))
                self.assertLessEqual(w.edit_panel.minimumSizeHint().width(), w.edit_panel.width())
                tools = [*w.commands, *w.paper_buttons.values(), w.margin, w.preserve]
                for left, right in zip(tools, tools[1:]):
                    self.assertLess(left.geometry().right(), right.geometry().left())
                for button in [
                    *tools,
                    w.export_button,
                    w.compress_button,
                    w.add,
                    w.paste_button,
                    w.up,
                    w.down,
                    w.insert_button,
                    w.extract,
                    w.next,
                    w.prev,
                    w.zoom_choice,
                ]:
                    self.assertTrue(button.isVisible())
                    self.assertTrue(button.parentWidget().rect().contains(button.geometry()))
                    self.assertGreaterEqual(
                        button.width(),
                        button.minimumSizeHint().width() - 1,
                        button.accessibleName(),
                    )
                self.assertIn("38.5 mm", w.page_label.text())
                self.assertEqual(w.scroll.verticalScrollBar().maximum(), 0)
                self.assertEqual(w.scroll.horizontalScrollBar().maximum(), 0)

    def test_splitter_switches_buttons_with_labels_and_tips(self):
        w = self.w
        w.resize(1000, 620)
        w.split.setSizes([390, 580])
        self.settle()
        self.assertNotEqual(w.tool_mode, "labels")
        for b in w.commands:
            self.assertEqual(b.text(), "")
            self.assertFalse(b.icon().isNull())
            self.assertIn(b.accessibleName(), b.toolTip())
        w.apply_theme("dark")
        QTest.mouseClick(w.commands[3], Qt.LeftButton)
        self.assertEqual(w.pages[0].rotation, 90)
        QTest.mouseClick(w.undo_button, Qt.LeftButton)
        self.assertEqual(w.pages[0].rotation, 0)
        w.split.setSizes([180, 779])
        self.settle()
        self.assertEqual(w.tool_mode, "labels")
        self.assertEqual(w.commands[3].text(), "右转")
        self.assertTrue(w.commands[3].icon().isNull())

    def test_multi_select_crop_and_copy_are_not_swapped(self):
        w = self.w
        w.list.item(1).setSelected(True)
        self.assertFalse(w.crop_button.isEnabled())
        copy = next(b for b in w.commands if b.accessibleName() == "复制")
        self.assertTrue(copy.isEnabled())
        QTest.mouseClick(copy, Qt.LeftButton)
        self.assertEqual(len(w.pages), 5)
        self.assertIn("已选 2 页", w.page_label.text())

    def test_empty_state_has_undo_and_redo(self):
        w = self.w
        w.resize(760, 450)
        w.list.selectAll()
        w.delete()
        self.settle()
        self.assertFalse(w.edit_panel.isVisible())
        self.assertTrue(w.empty_undo.isVisible())
        QTest.mouseClick(w.empty_undo, Qt.LeftButton)
        self.assertEqual(len(w.pages), 3)
        w.undo_stack.clear()
        w.redo_stack.clear()
        w.pages = []
        w.rebuild()
        w.checkpoint()
        w.pages = w.library.add_pdf(sample(), "临时.pdf")
        w.rebuild(0)
        w.undo()
        self.settle()
        self.assertTrue(w.empty_redo.isVisible())
        QTest.mouseClick(w.empty_redo, Qt.LeftButton)
        self.assertEqual(len(w.pages), 3)

    def test_long_file_title_shrinks_without_hiding_export(self):
        w = self.w
        name = "关于业务报表及其修订情况的说明" * 10 + ".pdf"
        w.pages = w.library.add_pdf(sample(), name)
        w.rebuild(0)
        w.resize(760, 450)
        self.settle()
        self.assertTrue(w.doc_title.text().endswith("pdf"))
        self.assertIn("…", w.doc_title.text())
        self.assertEqual(w.doc_title.toolTip(), name)
        self.assertTrue(w.export_button.isVisible())
        self.assertLess(w.doc_title.geometry().right(), w.add.geometry().left())
        self.assertLess(w.more_button.geometry().right(), w.width())

    def test_density_zoom_is_logical(self):
        w = self.w
        expect = os.environ.get("EXPECTED_DPR")
        if expect:
            self.assertAlmostEqual(w.devicePixelRatioF(), float(expect), places=3)
        for mode in ("fit", "width", 1.0):
            w.set_zoom(mode)
            self.settle()
            pix = w.preview.pixmap()
            self.assertAlmostEqual(pix.devicePixelRatioF(), w.devicePixelRatioF(), places=3)
            logical = pix.width() / pix.devicePixelRatioF()
            width = w.library.page_size(w.pages[0])[0]
            if mode == "width":
                self.assertAlmostEqual(logical, w.scroll.viewport().width() - 34, delta=2)
            if mode == 1.0:
                self.assertAlmostEqual(logical, width, delta=2)
            w.change_zoom(0.15)
            self.assertAlmostEqual(w.zoom, round(logical / width + 0.15, 2), delta=0.02)

    def test_margin_menu_and_preserve(self):
        w = self.w
        w.change_margin(2)
        self.assertIn("10 mm", w.page_label.text())
        with patch("paperdesk.app.QInputDialog.getDouble", return_value=(38.5, True)):
            w.change_margin(3)
        actions = []

        def choose(menu, *_):
            actions.extend(a.text() for a in menu.actions() if a.isChecked())
            menu.actions()[1].trigger()

        with patch("paperdesk.app.QMenu.exec_", new=choose):
            w.margin_menu()
        self.assertTrue(any("38.5 mm" in title for title in actions))
        self.assertEqual(w.pages[0].margin, 5)
        w.preserve.setChecked(True)
        self.assertFalse(w.margin.isEnabled())
        self.assertNotIn("边距", w.page_label.text())
        self.assertIn("原尺寸", w.list.item(0).text())

    def test_export_dialog_hides_inactive_options_and_arrows_work(self):
        d = ExportDialog(self.w, 3, [0], "office")
        d.show()
        APP.processEvents()
        initial = d.height()
        self.assertTrue(d.keep_pdf.isChecked())
        self.assertLess(initial, 360)
        for field in (d.dpi, d.quality, d.range, d.target):
            self.assertFalse(field.isVisible())
            self.assertFalse(d.form.labelForField(field).isVisible())
        d.scope.setCurrentIndex(2)
        d.range.setText("1,3")
        d.kind.setCurrentIndex(3)
        APP.processEvents()
        self.assertGreater(d.height(), initial)
        self.assertTrue(d.range.isVisible() and d.dpi.isVisible() and d.quality.isVisible())
        style = QStyleOptionSpinBox()
        d.dpi.initStyleOption(style)
        up = d.dpi.style().subControlRect(QStyle.CC_SpinBox, style, QStyle.SC_SpinBoxUp, d.dpi)
        QTest.mouseClick(d.dpi, Qt.LeftButton, pos=up.center())
        self.assertEqual(d.dpi.value(), 151)
        d.kind.setCurrentIndex(4)
        self.assertTrue(d.target.isVisible())
        self.assertFalse(d.dpi.isVisible())
        d.target.setValue(2.5)
        d.accept()
        self.assertEqual(d.indices, [0, 2])
        self.assertEqual(d.settings[3], 2500000)
        d.deleteLater()

    def test_export_preview_changes_pages_at_native_density(self):
        data = sample()
        dlg = ResultDialog(self.w, data, len(data), 0, len(data))
        try:
            dlg.show()
            APP.processEvents()
            dlg.render()
            before = dlg.image.pixmap()
            self.assertGreater(before.height(), before.width())
            dlg.page.setValue(2)
            after = dlg.image.pixmap()
            self.assertGreater(after.width(), after.height())
            self.assertAlmostEqual(after.devicePixelRatioF(), dlg.devicePixelRatioF(), places=3)
        finally:
            dlg.close()
            dlg.doc.close()
            dlg.deleteLater()
