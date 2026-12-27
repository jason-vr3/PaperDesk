"""PaperDesk Desktop v2 • The GUI never imports Qt 6."""

import os
import sys
import uuid
from collections import OrderedDict
from dataclasses import replace
from pathlib import Path

from PyQt5.QtCore import (
    QBuffer,
    QEvent,
    QIODevice,
    QItemSelectionModel,
    QPoint,
    QRect,
    QSettings,
    QSize,
    Qt,
    QTimer,
    pyqtSignal,
)
from PyQt5.QtGui import (
    QColor,
    QFontDatabase,
    QIcon,
    QKeySequence,
    QLinearGradient,
    QPainter,
    QPen,
    QPixmap,
)
from PyQt5.QtWidgets import (
    QAbstractItemView,
    QAction,
    QApplication,
    QCheckBox,
    QFileDialog,
    QFrame,
    QHBoxLayout,
    QInputDialog,
    QLabel,
    QLineEdit,
    QListWidget,
    QListWidgetItem,
    QMainWindow,
    QMenu,
    QMessageBox,
    QPushButton,
    QScrollArea,
    QSizePolicy,
    QSpinBox,
    QSplitter,
    QStackedWidget,
    QStyle,
    QStyledItemDelegate,
    QVBoxLayout,
    QWidget,
)

from . import __author__, __url__, __version__
from .core import Library, pdf, rotate_pages
from .dialogs import (
    ChoiceBox,
    CropDialog,
    ExportDialog,
    PositionDialog,
    Progress,
    ResultDialog,
    label,
    to_pixmap,
)
from .jobs import atomic_write
from .style import icon, style, system_dark

FILTER = "PDF 和图片 (*.pdf *.png *.jpg *.jpeg *.bmp *.tiff *.tif *.webp);;所有文件 (*)"
ASSETS = Path(getattr(sys, "_MEIPASS", Path(__file__).resolve().parents[1])) / "assets"


def configure_dpi():
    """Qt 5 otherwise rounds 150% to 200%. Call before constructing QApplication."""
    QApplication.setHighDpiScaleFactorRoundingPolicy(
        Qt.HighDpiScaleFactorRoundingPolicy.PassThrough
    )
    QApplication.setAttribute(Qt.AA_EnableHighDpiScaling, True)
    QApplication.setAttribute(Qt.AA_UseHighDpiPixmaps, True)


def configure_app(app):
    if os.environ.get("QT_QPA_PLATFORM") == "offscreen":
        for f in ("msyh.ttc", "msyhbd.ttc"):
            path = Path(os.environ.get("WINDIR", "C:/Windows")) / "Fonts" / f
            if path.exists():
                QFontDatabase.addApplicationFont(str(path))
    app.setStyle("Fusion")
    app.setApplicationName("轻页 PaperDesk Desktop")
    app.setWindowIcon(QIcon(str(ASSETS / "PaperDesk.ico")))
    app.setStyleSheet(style(False))


class DocumentTitle(QLabel):
    """Keep very long source names from displacing any of the header actions."""

    def __init__(self):
        super().__init__()
        self.setObjectName("docTitle")
        self.setSizePolicy(QSizePolicy.Ignored, QSizePolicy.Preferred)
        self.setAlignment(Qt.AlignCenter)
        self.setTextFormat(Qt.PlainText)
        self.full_text = ""

    def show_title(self, text):
        self.full_text = text
        self.setText(self.fontMetrics().elidedText(text, Qt.ElideMiddle, max(0, self.width() - 6)))
        self.setToolTip(text if self.text() != text else "")

    def resizeEvent(self, event):
        super().resizeEvent(event)
        self.show_title(self.full_text)


class PageDelegate(QStyledItemDelegate):
    """Reserve the thumbnail slot while its image is being generated."""

    def paint(self, painter, option, index):
        contents = index.data(Qt.UserRole + 1)
        if not contents:
            return super().paint(painter, option, index)
        number, name, info, origin = contents
        dark = bool(self.parent().property("dark"))
        selected = option.state & QStyle.State_Selected
        hovered = option.state & QStyle.State_MouseOver
        tile = option.rect.adjusted(1, 1, -1, -1)
        painter.save()
        painter.setRenderHint(QPainter.Antialiasing)
        if selected or hovered:
            active = "#254f78" if dark else "#d7e9ff"
            hover = "#2b4159" if dark else "#edf5fe"
            painter.setBrush(QColor(active if selected else hover))
            painter.setPen(QPen(QColor("#70abf4"), 1) if selected else Qt.NoPen)
            painter.drawRoundedRect(tile, 12, 12)
        x, mid = tile.left() + 9, tile.center().y()
        # Fit both portrait and landscape pages without pushing the labels.
        thumb = QRect(x, mid - 37, 58, 74)
        painter.setBrush(QColor("#334d65" if dark else "#e2edf8"))
        painter.setPen(Qt.NoPen)
        painter.drawRoundedRect(thumb, 4, 4)
        image = index.data(Qt.DecorationRole)
        if image and not image.isNull():
            painter.setRenderHint(QPainter.SmoothPixmapTransform)
            image.paint(painter, thumb, Qt.AlignCenter)
        x = thumb.right() + 10
        width = max(0, tile.right() - x - 5)
        accent = "#9eceff" if dark else "#1157ac"
        muted = "#b9cbe2" if dark else "#50667d"
        ink = "#f1f6ff" if dark else "#1c3047"
        font = option.font
        for value, dy, size, color, bold in [
            (number, -36, 14, accent, True),
            (name, -15, 12, ink, False),
            (info, 5, 11, muted, False),
            (origin, 22, 11, muted, False),
        ]:
            font.setPixelSize(size)
            font.setBold(bold)
            painter.setFont(font)
            painter.setPen(QColor(color))
            line = painter.fontMetrics().elidedText(value, Qt.ElideRight, width)
            painter.drawText(QRect(x, mid + dy, width, 18), Qt.AlignVCenter | Qt.AlignLeft, line)
        painter.restore()


class Pages(QListWidget):
    moved = pyqtSignal()
    dropped = pyqtSignal(list)

    def __init__(self):
        super().__init__()
        self.setSelectionMode(QAbstractItemView.ExtendedSelection)
        self.setDragDropMode(QAbstractItemView.InternalMove)
        self.setDefaultDropAction(Qt.MoveAction)
        self.setIconSize(QSize(60, 77))
        self.setItemDelegate(PageDelegate(self))
        self.setSpacing(1)
        self.setMinimumWidth(162)
        self.setHorizontalScrollBarPolicy(Qt.ScrollBarAlwaysOff)
        self.setVerticalScrollMode(QAbstractItemView.ScrollPerPixel)
        self.setUniformItemSizes(True)
        self.setContextMenuPolicy(Qt.CustomContextMenu)

    def dragEnterEvent(self, e):
        if e.mimeData().hasUrls():
            e.acceptProposedAction()
        else:
            super().dragEnterEvent(e)

    def dragMoveEvent(self, e):
        if e.mimeData().hasUrls():
            e.acceptProposedAction()
        else:
            super().dragMoveEvent(e)

    def dropEvent(self, e):
        if e.mimeData().hasUrls():
            self.dropped.emit([u.toLocalFile() for u in e.mimeData().urls() if u.isLocalFile()])
            e.acceptProposedAction()
        else:
            super().dropEvent(e)
            self.moved.emit()


class PreviewLabel(QLabel):
    """Paint the page's soft outline without allocating a full-screen blur texture."""

    def paintEvent(self, event):
        pix = self.pixmap()
        if pix and not pix.isNull():
            w = round(pix.width() / pix.devicePixelRatioF())
            h = round(pix.height() / pix.devicePixelRatioF())
            sheet = QRect((self.width() - w) // 2, (self.height() - h) // 2, w, h)
            painter = QPainter(self)
            painter.setRenderHint(QPainter.Antialiasing)
            painter.setPen(Qt.NoPen)
            for radius, alpha in ((8, 3), (6, 4), (5, 4), (4, 5), (3, 6), (2, 7), (1, 10)):
                painter.setBrush(QColor(28, 54, 80, alpha))
                painter.drawRoundedRect(
                    sheet.adjusted(-radius, 2 - radius, radius, radius + 2), radius, radius
                )
            painter.end()
        super().paintEvent(event)


class EmptyArt(QWidget):
    """An original two-sheet mark with a translucent blue lens."""

    def __init__(self):
        super().__init__()
        self.setFixedSize(154, 116)

    def paintEvent(self, e):
        from PyQt5.QtCore import QPointF, QRectF

        p = QPainter(self)
        p.setRenderHint(QPainter.Antialiasing)
        for angle, x, y, top, bottom in [
            (-14, 61, 56, "#adcffa", "#88b6eb"),
            (10, 84, 55, "#ffffff", "#edf7ff"),
        ]:
            p.save()
            p.translate(x, y)
            p.rotate(angle)
            g = QLinearGradient(0, -42, 0, 42)
            g.setColorAt(0, QColor(top))
            g.setColorAt(1, QColor(bottom))
            p.setBrush(g)
            p.setPen(QPen(QColor("#ffffff"), 1.4))
            p.drawRoundedRect(QRectF(-32, -42, 64, 84), 9, 9)
            if angle > 0:
                for idx, x2 in enumerate([18, 12, 20, 5]):
                    p.setPen(QPen(QColor("#84b5ec"), 3, Qt.SolidLine, Qt.RoundCap))
                    p.drawLine(-19, -22 + 10 * idx, x2, -22 + 10 * idx)
            p.restore()
        g = QLinearGradient(0, 62, 0, 108)
        g.setColorAt(0, QColor("#5ca9ff"))
        g.setColorAt(1, QColor("#1167de"))
        p.setBrush(g)
        p.setPen(QPen(QColor("#dff5ff"), 2))
        p.drawEllipse(QPointF(107, 82), 23, 23)
        p.setPen(QPen(Qt.white, 2.8, Qt.SolidLine, Qt.RoundCap))
        p.drawLine(97, 82, 117, 82)
        p.drawLine(107, 72, 107, 92)


def panel(parent_layout, name="glass", padding=12, spacing=7, horizontal=False):
    frame = QFrame()
    frame.setObjectName(name)
    row = (QHBoxLayout if horizontal else QVBoxLayout)(frame)
    row.setContentsMargins(padding, padding, padding, padding)
    row.setSpacing(spacing)
    if parent_layout is not None:
        parent_layout.addWidget(frame)
    return frame, row


class Window(QMainWindow):
    def __init__(self):
        super().__init__()
        self.library = Library()
        self.pages = []
        self.copied_pages = ()
        self.copied_sources = {}
        self.undo_stack = []
        self.redo_stack = []
        self.saved_state = ((), False)
        self.busy = False
        self.closing = False
        self.rebuilding = False
        self.zoom = "fit"
        self.preview_key = None
        self.drag_origin = None
        self.thumbnails = OrderedDict()
        self.icon_rows = set()
        self.pending = []
        self.settings = (
            None
            if os.environ.get("QT_QPA_PLATFORM") == "offscreen"
            else QSettings("PaperDesk", "Desktop-v2")
        )
        self.theme = self.settings.value("theme", "system") if self.settings else "system"
        self.setMinimumSize(760, 450)
        self.setAcceptDrops(True)
        bounds = QApplication.primaryScreen().availableGeometry()
        # The previous QSize used rounded DPI units. Do not apply it under fractional scaling.
        wanted = (
            self.settings.value("sizeF", QSize(1160, 790)) if self.settings else QSize(1160, 790)
        )
        self.resize(
            min(wanted.width(), bounds.width() - 12),
            min(wanted.height(), bounds.height() - 40),
        )
        self.setWindowIcon(QIcon(str(ASSETS / "PaperDesk.ico")))
        root = QWidget()
        root.setObjectName("root")
        self.setCentralWidget(root)
        layout = QVBoxLayout(root)
        layout.setContentsMargins(15, 11, 15, 7)
        layout.setSpacing(8)
        header = QHBoxLayout()
        header.setContentsMargins(4, 1, 2, 3)
        header.setSpacing(6)
        layout.addLayout(header)
        logo = QLabel()
        logo.setFixedSize(39, 39)
        logo.setObjectName("logo")
        logo.setScaledContents(True)
        logo.setPixmap(QPixmap(str(ASSETS / "PaperDesk.png")))
        header.addWidget(logo)
        name = QVBoxLayout()
        name.setSpacing(0)
        self.brand = label('轻页 <span style="font-size:15px">PaperDesk</span>', "brand")
        name.addWidget(self.brand)
        self.version_label = label(f"Desktop  ·  v{__version__}", "caption")
        name.addWidget(self.version_label)
        header.addLayout(name)
        self.doc_title = DocumentTitle()
        header.addWidget(self.doc_title, 1)
        self.add = self.button(header, "添加文件", self.open_files, "plus", "Ctrl+O")
        self.paste_button = self.button(header, "粘贴图片", self.paste, key="Ctrl+V")
        self.compress_button = self.button(header, "压缩 PDF", self.compress_pdf)
        self.export_button = self.button(
            header, "导出 PDF  ›", self.export, key="Ctrl+S", role="primary"
        )
        self.more_button = self.button(header, "", self.more, "more", tip="新建 · 外观 · 帮助")
        split = QSplitter(Qt.Horizontal)
        self.split = split
        split.setHandleWidth(11)
        split.setChildrenCollapsible(False)
        layout.addWidget(split, 1)
        left, col = panel(None, padding=8, spacing=4)
        left.setMaximumWidth(390)
        split.addWidget(left)
        self.left = left
        row = QHBoxLayout()
        row.setContentsMargins(5, 0, 2, 0)
        row.addWidget(label("页面", "subhead"))
        self.count = label("0 页")
        row.addWidget(self.count)
        row.addStretch()
        self.all_button = self.button(row, "全选", lambda: self.list.selectAll(), role="flat")
        col.addLayout(row)
        self.list = Pages()
        col.addWidget(self.list, 1)
        ops = QHBoxLayout()
        ops.setSpacing(4)
        self.up = self.button(ops, "前移", lambda: self.move(-1), key="Alt+Up")
        self.down = self.button(ops, "后移", lambda: self.move(1), key="Alt+Down")
        self.insert_button = self.button(
            ops, "插入…", lambda: self.open_files("range"), tip="按页码插入 PDF"
        )
        for b in (self.up, self.down, self.insert_button):
            b.setObjectName("small")
        col.addLayout(ops)
        right = QFrame()
        self.workspace = right
        right.setObjectName("workspace")
        right.setMinimumWidth(515)
        split.addWidget(right)
        split.setSizes([225, 890])
        split.setStretchFactor(1, 1)
        body = QVBoxLayout(right)
        body.setContentsMargins(9, 9, 9, 9)
        body.setSpacing(5)
        self.edit_panel, edits = panel(body, "tools", padding=5, spacing=4, horizontal=True)
        self.tools_layout = edits
        self.undo_button = self.button(edits, "撤销", self.undo, key="Ctrl+Z", role="tool")
        self.redo_button = self.button(edits, "重做", self.redo, key="Ctrl+Shift+Z", role="tool")
        self.edit_buttons = []
        for text, func, glyph, key in [
            ("左转", lambda: self.rotate(-90), "left", "Ctrl+L"),
            ("右转", lambda: self.rotate(90), "right", "Ctrl+R"),
            ("裁剪", self.crop, "crop", None),
            ("复制", self.duplicate, "copy", "Ctrl+D"),
            ("删除", self.delete, "delete", "Delete"),
        ]:
            b = self.button(edits, text, func, key=key, role="tool")
            self.edit_buttons.append(b)
            b.setProperty("glyph", glyph)
        self.crop_button = next(b for b in self.edit_buttons if b.property("glyph") == "crop")
        self.undo_button.setProperty("glyph", "undo")
        self.redo_button.setProperty("glyph", "redo")
        self.commands = [self.undo_button, self.redo_button, *self.edit_buttons]
        self.tool_mode = None
        edits.addSpacing(3)
        edits.addWidget(label("A4"))
        self.paper_buttons = {}
        for mode, title in [
            ("auto", "自动"),
            ("portrait", "纵向"),
            ("landscape", "横向"),
        ]:
            b = self.button(edits, title, lambda m=mode: self.set_orientation(m), role="tool")
            b.setCheckable(True)
            self.paper_buttons[mode] = b
        self.margin = self.button(edits, "边距", self.margin_menu, role="tool")
        self.active_margin = None
        self.preserve = QCheckBox("保留 PDF 原尺寸")
        self.preserve.setToolTip("保留所有 PDF 页面的原始尺寸，图片仍按 A4 排版")
        edits.addWidget(self.preserve)
        edits.addStretch()
        self.edit_panel.setSizePolicy(QSizePolicy.Ignored, QSizePolicy.Fixed)
        self.edit_panel.setVisible(False)
        self.stage = QStackedWidget()
        body.addWidget(self.stage, 1)
        empty = QWidget()
        empty_center = QVBoxLayout(empty)
        self.stage.addWidget(empty)
        start, empty_box = panel(None, "glass", 23, 7)
        empty_center.addWidget(start, alignment=Qt.AlignCenter)
        start.setMinimumWidth(380)
        empty_box.addWidget(EmptyArt(), alignment=Qt.AlignHCenter)
        empty_box.addWidget(label("把图片或 PDF 拖到这里", "headline"), alignment=Qt.AlignHCenter)
        empty_box.addWidget(
            label("合并、裁剪、压缩，所有处理都在本机完成"), alignment=Qt.AlignHCenter
        )
        empty_box.addSpacing(10)
        self.button_holder = QHBoxLayout()
        self.button_holder.addStretch()
        self.button(self.button_holder, "选择文件", self.open_files, "plus", role="primary")
        self.empty_paste = self.button(self.button_holder, "粘贴图片", self.paste, "paste")
        self.button_holder.addStretch()
        empty_box.addLayout(self.button_holder)
        empty_box.addWidget(
            label("PDF  ·  JPG  ·  PNG  ·  WebP  ·  BMP  ·  TIFF", "caption"),
            alignment=Qt.AlignHCenter,
        )
        recovery = QHBoxLayout()
        recovery.addStretch()
        self.empty_undo = self.button(recovery, "撤销删除", self.undo, "undo", role="flat")
        self.empty_redo = self.button(recovery, "重做", self.redo, "redo", role="flat")
        recovery.addStretch()
        empty_box.addLayout(recovery)
        self.work = QWidget()
        self.stage.addWidget(self.work)
        work = QVBoxLayout(self.work)
        work.setContentsMargins(0, 0, 0, 0)
        work.setSpacing(5)
        self.scroll = QScrollArea()
        self.scroll.setWidgetResizable(True)
        self.scroll.setFrameShape(QFrame.NoFrame)
        self.scroll.setAlignment(Qt.AlignCenter)
        self.preview = PreviewLabel()
        self.preview.setAlignment(Qt.AlignCenter)
        self.preview.setSizePolicy(QSizePolicy.Ignored, QSizePolicy.Ignored)
        self.scroll.setWidget(self.preview)
        self.preview.installEventFilter(self)
        self.scroll.viewport().installEventFilter(self)
        work.addWidget(self.scroll, 1)
        self.footer, row = panel(work, "tools", 5, 4, True)
        self.prev = self.button(
            row, "", lambda: self.jump(-1), "prev", role="small", tip="上一页 · Page Up"
        )
        self.page_number = QSpinBox()
        self.page_number.setRange(1, 1)
        self.page_number.setButtonSymbols(QSpinBox.NoButtons)
        self.page_number.setFixedWidth(46)
        self.page_number.setAlignment(Qt.AlignCenter)
        self.page_number.editingFinished.connect(self.goto_input)
        row.addWidget(self.page_number)
        self.total = label("/ 0")
        row.addWidget(self.total)
        self.next = self.button(
            row,
            "",
            lambda: self.jump(1),
            "next",
            role="small",
            tip="下一页 · Page Down",
        )
        row.addStretch()
        self.extract = self.button(
            row,
            "提取所选",
            lambda: self.export("lossless", True),
            role="small",
            tip="提取所选页面 · Ctrl+Shift+S",
        )
        row.addStretch()
        self.minus = self.button(row, "−", lambda: self.change_zoom(-0.2), role="flat", tip="缩小")
        self.zoom_choice = ChoiceBox()
        self.zoom_choice.addItems(["适合窗口", "适合宽度", "100%", "150%", "200%", "300%"])
        self.zoom_choice.setAccessibleName("预览缩放")
        self.page_number.setAccessibleName("跳转到页")
        self.zoom_choice.activated.connect(self.zoom_chosen)
        row.addWidget(self.zoom_choice)
        self.plus = self.button(row, "+", lambda: self.change_zoom(0.2), role="flat", tip="放大")
        foot = QHBoxLayout()
        foot.setContentsMargins(7, 0, 7, 0)
        self.page_label = label("本机离线处理")
        foot.addWidget(self.page_label, 1)
        self.signature = label(f"{__author__}   ·   AI 辅助开发", "caption")
        foot.addWidget(self.signature)
        layout.addLayout(foot)
        self.list.itemSelectionChanged.connect(self.update_actions)
        QApplication.clipboard().dataChanged.connect(self.clear_page_copy)
        self.list.currentRowChanged.connect(self.current_changed)
        self.list.moved.connect(self.reordered)
        self.list.dropped.connect(self.import_files)
        self.list.customContextMenuRequested.connect(self.context)
        self.list.verticalScrollBar().valueChanged.connect(self.schedule_thumbnails)
        self.preserve.toggled.connect(self.preserve_changed)
        self.edit_panel.installEventFilter(self)
        self.render_timer = QTimer(self)
        self.render_timer.setSingleShot(True)
        self.render_timer.timeout.connect(self.render_preview)
        self.thumb_timer = QTimer(self)
        self.thumb_timer.setSingleShot(True)
        self.thumb_timer.timeout.connect(self.fill_thumbnail)
        for key, fn in [
            ("Ctrl+N", self.new_document),
            ("Ctrl+0", lambda: self.zoom_chosen(0)),
            ("Ctrl+1", lambda: self.zoom_chosen(2)),
            ("Ctrl+A", self.list.selectAll),
            ("Ctrl+C", self.copy_pages),
            ("Ctrl+Y", self.redo),
            ("PgUp", lambda: self.jump(-1)),
            ("PgDown", lambda: self.jump(1)),
            ("Home", lambda: self.goto(0)),
            ("End", lambda: self.goto(len(self.pages) - 1)),
            ("Ctrl+G", self.focus_input),
            ("Ctrl++", lambda: self.change_zoom(0.2)),
            ("Ctrl+-", lambda: self.change_zoom(-0.2)),
            ("Ctrl+Shift+S", lambda: self.export("lossless", True)),
        ]:
            self.shortcut(key, fn)
        self.apply_theme(self.theme)
        self.update_actions()

    def shortcut(self, key, func):
        action = QAction(self)
        action.setShortcut(QKeySequence(key))
        action.triggered.connect(lambda _=False: func())
        self.addAction(action)

    def button(self, layout, text, func, glyph=None, key=None, role="", tip=None):
        b = QPushButton(text)
        b.setObjectName(role)
        if glyph:
            b.setIcon(icon(glyph, "#ffffff" if role == "primary" else "#4386d9"))
            b.setIconSize(QSize(15, 15))
        b.setCursor(Qt.PointingHandCursor)
        b.setAccessibleName(tip or text)
        b.setToolTip((tip or text) + (f"  ·  {key}" if key else ""))
        b.clicked.connect(lambda checked=False: func())
        if key:
            self.shortcut(key, func)
        layout.addWidget(b)
        return b

    def apply_theme(self, mode):
        self.theme = mode
        app = QApplication.instance()
        self.dark = system_dark() if mode == "system" else mode == "dark"
        self.list.setProperty("dark", self.dark)
        stylesheet = style(self.dark)
        if app.styleSheet() != stylesheet:
            app.setStyleSheet(stylesheet)
        self.tool_mode = None
        self.adapt_toolbar()
        self.list.viewport().update()
        self.preview_key = None
        if hasattr(self, "render_timer"):
            self.render_timer.start(30)

    def adapt_toolbar(self):
        # The splitter can change the available width without resizing the window.
        w = self.edit_panel.width()
        mode = "narrow" if w < 590 else "icons" if w < 710 else "labels"
        if mode == self.tool_mode:
            return
        self.tool_mode = mode
        self.tools_layout.setSpacing(2 if mode == "narrow" else 4)
        for button in self.commands:
            if mode == "labels":
                button.setIcon(QIcon())
                button.setText(button.accessibleName())
            else:
                button.setText("")
                button.setIcon(
                    icon(button.property("glyph"), "#dfebff" if self.dark else "#274f7c")
                )
                button.setIconSize(QSize(15, 15))
            button.setObjectName("tool" if mode == "labels" else "iconTool")
            button.style().unpolish(button)
            button.style().polish(button)
            button.updateGeometry()
        self.preserve.setText("原尺寸" if mode == "narrow" else "保留 PDF 原尺寸")
        self.preserve.setAccessibleName("保留 PDF 原尺寸")
        self.tools_layout.invalidate()

    def margin_menu(self):
        menu = QMenu(self)
        active = self.active_margin
        custom = active is not None and active not in (0, 5, 10)
        extra = f"自定义 · {active:g} mm…" if custom else "自定义…"
        for idx, (mm, text) in enumerate(
            [(0, "无边距"), (5, "窄 · 5 mm"), (10, "标准 · 10 mm"), (None, extra)]
        ):
            action = menu.addAction(text)
            action.setCheckable(True)
            action.setChecked(custom if mm is None else active == mm)
            action.triggered.connect(lambda checked=False, i=idx: self.change_margin(i))
        menu.exec_(self.margin.mapToGlobal(QPoint(0, self.margin.height() + 4)))
        menu.deleteLater()

    def more(self):
        menu = QMenu(self)
        menu.addAction("新建文档\tCtrl+N", self.new_document)
        menu.addAction("按页码插入 PDF…", lambda: self.open_files("range"))
        menu.addSeparator()
        for mode, name in [("system", "跟随系统"), ("light", "浅色"), ("dark", "深色")]:
            action = menu.addAction(name)
            action.setCheckable(True)
            action.setChecked(self.theme == mode)
            action.triggered.connect(lambda checked=False, m=mode: self.apply_theme(m))
        menu.addSeparator()
        menu.addAction("关于轻页与快捷键", self.about)
        pos = QPoint(
            self.more_button.width() - menu.sizeHint().width(),
            self.more_button.height() + 4,
        )
        menu.exec_(self.more_button.mapToGlobal(pos))
        menu.deleteLater()

    def about(self):
        QMessageBox.information(
            self,
            "关于轻页",
            f"轻页 PaperDesk Desktop  v{__version__}\n作者  {__author__}\n{__url__}\n\n"
            "本项目通过 AI 辅助完成（OpenAI Codex）。\nAGPL-3.0-or-later   ·   Qt 5 / PyQt5 / PyMuPDF / Pillow\n\n"
            "Ctrl+O 添加    Ctrl+C 复制页面    Ctrl+V 粘贴\n"
            "Ctrl+D 就地生成副本    Delete 删除\n"
            "Ctrl+L / R 左右旋转    Alt+↑ / ↓ 移动    Ctrl+G 跳页\n"
            "Ctrl+滚轮缩放    拖动平移    双击切换整页 / 宽度\n"
            "Ctrl+S 导出    Ctrl+Shift+S 提取所选    Ctrl+Z 撤销\n\n"
            "仅本地处理。裁剪只改变可见范围。导出会合并表单和批注外观，"
            "不保留数字签名、附件、书签或交互功能。请保留原始文件。",
        )

    def state(self):
        return tuple(self.pages), self.preserve.isChecked()

    def snapshot(self):
        return self.state(), self.list.currentRow(), tuple(self.selected())

    def checkpoint(self):
        self.undo_stack.append(self.snapshot())
        self.undo_stack = self.undo_stack[-50:]
        self.redo_stack.clear()

    def restore(self, snap):
        (pages, preserve), focus, selected = snap
        self.pages = list(pages)
        self.preserve.blockSignals(True)
        self.preserve.setChecked(preserve)
        self.preserve.blockSignals(False)
        self.rebuild(focus, selected)

    def undo(self):
        if self.undo_stack:
            self.redo_stack.append(self.snapshot())
            self.restore(self.undo_stack.pop())

    def redo(self):
        if self.redo_stack:
            self.undo_stack.append(self.snapshot())
            self.restore(self.redo_stack.pop())

    def preserve_changed(self, value):
        self.undo_stack.append(
            (
                (tuple(self.pages), not value),
                self.list.currentRow(),
                tuple(self.selected()),
            )
        )
        self.undo_stack = self.undo_stack[-50:]
        self.redo_stack.clear()
        self.rebuild(selected_indices=self.selected())

    def selected(self):
        return sorted(self.list.row(i) for i in self.list.selectedItems())

    def for_paper(self):
        return [
            i for i in self.selected() if self.pages[i].is_image or not self.preserve.isChecked()
        ]

    def update_actions(self):
        if self.rebuilding or self.closing:
            return
        indices = self.selected()
        has = bool(indices)
        self.count.setText(f"{len(self.pages)} 页")
        self.all_button.setEnabled(bool(self.pages))
        self.stage.setCurrentIndex(int(bool(self.pages)))
        self.left.setVisible(bool(self.pages))
        self.edit_panel.setVisible(bool(self.pages))
        self.empty_undo.setVisible(not self.pages and bool(self.undo_stack))
        self.empty_redo.setVisible(not self.pages and bool(self.redo_stack))
        self.export_button.setEnabled(bool(self.pages))
        self.compress_button.setEnabled(True)
        self.undo_button.setEnabled(bool(self.undo_stack))
        self.redo_button.setEnabled(bool(self.redo_stack))
        self.extract.setEnabled(has)
        self.up.setEnabled(has and min(indices) > 0)
        self.down.setEnabled(has and max(indices) < len(self.pages) - 1)
        for b in self.edit_buttons:
            b.setEnabled(has)
        self.crop_button.setEnabled(len(indices) == 1)
        items = [self.pages[i] for i in self.for_paper()]
        modes = {p.orientation for p in items}
        for mode, b in self.paper_buttons.items():
            b.setEnabled(bool(items))
            b.setChecked(modes == {mode})
            b.setToolTip(
                "仅改变所选 A4 页的纸张方向" if items else "保留原尺寸的 PDF 不使用 A4 纸张"
            )
        margins = {p.margin for p in items}
        self.margin.setEnabled(bool(items))
        self.active_margin = next(iter(margins)) if len(margins) == 1 else None
        details = "不同边距" if self.active_margin is None else f"{self.active_margin:g} mm"
        self.margin.setToolTip(
            f"所选 A4 页的四周边距 · {details}" if items else "原尺寸页面不使用边距"
        )
        self.margin.setAccessibleName("页边距")
        self.update_status()
        self.setWindowTitle(
            ("● " if self.state() != self.saved_state else "") + "轻页 PaperDesk Desktop"
        )
        self.prev.setEnabled(self.list.currentRow() > 0)
        self.next.setEnabled(0 <= self.list.currentRow() < len(self.pages) - 1)

    def update_status(self):
        i = self.list.currentRow()
        if not 0 <= i < len(self.pages):
            self.page_label.setText("离线就绪  ·  文件仅在本机处理")
            return
        n = len(self.list.selectedItems())
        page = self.pages[i]
        applies = page.is_image or not self.preserve.isChecked()
        margin = f"   ·   边距 {page.margin:g} mm" if applies and page.margin else ""
        self.page_label.setText(
            f"第 {i + 1} / {len(self.pages)} 页   ·   {self.paper_label(page)}{margin}"
            f"   ·   已选 {n} 页   ·   右键查看更多操作"
        )

    def paper_label(self, page):
        if self.preserve.isChecked() and not page.is_image:
            return "原尺寸"
        w, h = self.library.page_size(page)
        return ("A4 横向" if w > h else "A4 纵向") + (
            " · 自动" if page.orientation == "auto" else " · 固定"
        )

    def key(self, page):
        return (
            page.source,
            page.number,
            page.rotation,
            page.orientation,
            page.margin,
            page.crop,
            self.preserve.isChecked() and not page.is_image,
        )

    def update_entry(self, i):
        p = self.pages[i]
        item = self.list.item(i)
        contents = (
            f"{i + 1:02}",
            p.label,
            self.paper_label(p),
            f"原第 {p.number + 1} 页  ·  {p.rotation}°",
        )
        item.setText("\n".join(contents))
        item.setData(Qt.UserRole + 1, contents)
        item.setToolTip("\n".join(contents[1:]))
        item.setData(Qt.UserRole, p.uid)
        if i in self.icon_rows:
            item.setIcon(QIcon())
            self.icon_rows.discard(i)

    def rebuild(self, select=None, selected_indices=None):
        self.rebuilding = True
        top = self.list.verticalScrollBar().value()
        focus = self.list.currentRow() if select is None else select
        self.list.clear()
        self.icon_rows.clear()
        for i, page in enumerate(self.pages):
            item = QListWidgetItem()
            item.setSizeHint(QSize(150, 94))
            self.list.addItem(item)
            self.update_entry(i)
        if self.pages:
            focus = max(0, min(focus, len(self.pages) - 1))
            self.list.setCurrentRow(focus, QItemSelectionModel.ClearAndSelect)
            if selected_indices is not None:
                chosen = set(selected_indices)
                for i in range(len(self.pages)):
                    self.list.item(i).setSelected(i in chosen)
            self.list.verticalScrollBar().setValue(top)
            self.list.scrollToItem(self.list.item(focus))
        self.rebuilding = False
        title = self.pages[0].label if self.pages else ""
        if self.pages and any(p.source != self.pages[0].source for p in self.pages):
            title += "  等文件"
        self.doc_title.show_title(title)
        self.update_actions()
        self.schedule_thumbnails()
        self.render_preview()
        live = {p.source for p in self.pages}
        for (pages, _), _, _ in self.undo_stack + self.redo_stack:
            live.update(p.source for p in pages)
        self.library.collect(live)

    def apply_edit(self, indices, **options):
        changed = [i for i in indices if replace(self.pages[i], **options) != self.pages[i]]
        if changed:
            self.checkpoint()
            for i in changed:
                self.pages[i] = replace(self.pages[i], **options)
                self.update_entry(i)
            self.schedule_thumbnails()
            self.render_preview()
        self.update_actions()

    def set_orientation(self, mode):
        self.apply_edit(self.for_paper(), orientation=mode)

    def change_margin(self, i):
        if i < 3:
            value = [0, 5, 10][i]
        else:
            value, ok = QInputDialog.getDouble(
                self, "自定义页边距", "四周等宽，单位 mm", self.active_margin or 10, 0, 50, 1
            )
            if not ok:
                self.update_actions()
                return
        self.apply_edit(self.for_paper(), margin=value)

    def rotate(self, degrees):
        chosen = self.selected()
        if chosen:
            self.checkpoint()
            self.pages = rotate_pages(self.pages, chosen, degrees)
            for i in chosen:
                self.update_entry(i)
            self.schedule_thumbnails()
            self.render_preview()
            self.update_actions()

    def set_paste_label(self, title):
        for button in (self.paste_button, self.empty_paste):
            button.setText(title)
            button.setAccessibleName(title)
            button.setToolTip(f"{title}  ·  Ctrl+V")

    def clear_page_copy(self):
        # An external copy takes priority. Do not inspect or replace its content.
        if self.copied_pages:
            self.copied_pages = ()
            self.copied_sources = {}
            self.set_paste_label("粘贴图片")
            if not self.closing:
                self.update_status()

    def copy_pages(self):
        """Keep immutable page edits and shared source bytes in this window only."""
        chosen = self.selected()
        if not chosen or self.busy:
            return
        self.copied_pages = tuple(self.pages[i] for i in chosen)
        # The last reference may otherwise disappear after deletion, undo or
        # history eviction. Keep no live PDF handles or full-page bitmaps.
        self.copied_sources = self.library.payload(self.copied_pages)
        self.set_paste_label("粘贴页面")
        self.page_label.setText(f"已复制 {len(chosen)} 页  ·  选择插入位置后按 Ctrl+V 粘贴")

    def insert_copies(self, pages):
        chosen = self.selected()
        pos = chosen[-1] + 1 if chosen else len(self.pages)
        copies = [replace(p, uid=uuid.uuid4().hex) for p in pages]
        self.checkpoint()
        self.pages[pos:pos] = copies
        self.rebuild(pos, range(pos, pos + len(copies)))

    def duplicate(self):
        chosen = self.selected()
        if chosen:
            self.insert_copies(self.pages[i] for i in chosen)

    def delete(self):
        chosen = set(self.selected())
        if chosen:
            self.checkpoint()
            self.pages = [p for i, p in enumerate(self.pages) if i not in chosen]
            self.rebuild(min(chosen))

    def move(self, direction):
        chosen = self.selected()
        if not chosen or chosen[0] + direction < 0 or chosen[-1] + direction >= len(self.pages):
            return
        self.checkpoint()
        for i in chosen if direction < 0 else reversed(chosen):
            self.pages[i], self.pages[i + direction] = (
                self.pages[i + direction],
                self.pages[i],
            )
        self.rebuild(chosen[0] + direction, [i + direction for i in chosen])

    def reordered(self):
        lookup = {p.uid: p for p in self.pages}
        ids = [self.list.item(i).data(Qt.UserRole) for i in range(self.list.count())]
        if len(ids) != len(lookup) or set(ids) != set(lookup):
            self.rebuild()
            return
        order = [lookup[k] for k in ids]
        if order != self.pages:
            self.checkpoint()
            self.pages = order
            self.rebuild(selected_indices=self.selected())

    def crop(self):
        if len(self.selected()) != 1:
            return
        i = self.selected()[0]
        try:
            dlg = CropDialog(self, self.pages[i], self.library)
            if dlg.exec_():
                self.apply_edit([i], crop=dlg.value())
            dlg.deleteLater()
        except Exception as exc:
            QMessageBox.warning(self, "裁剪失败", str(exc))

    def context(self, point):
        item = self.list.itemAt(point)
        if item and not item.isSelected():
            self.goto(self.list.row(item))
        m = QMenu(self)
        for desc, func in [
            ("在当前页之前插入…", lambda: self.open_files("before")),
            ("在当前页之后插入…", lambda: self.open_files("after")),
            ("添加到末尾…", lambda: self.open_files("end")),
            ("按页码插入 PDF…", lambda: self.open_files("range")),
        ]:
            m.addAction(desc, func)
        if self.selected():
            m.addSeparator()
            m.addAction("向左旋转 90°", lambda: self.rotate(-90))
            m.addAction("向右旋转 90°", lambda: self.rotate(90))
            m.addAction("复制页面\tCtrl+C", self.copy_pages)
            m.addAction("就地生成副本\tCtrl+D", self.duplicate)
            if len(self.selected()) == 1:
                m.addAction("裁剪可见区域…", self.crop)
            m.addAction("提取所选页面…\tCtrl+Shift+S", lambda: self.export("lossless", True))
            m.addAction("删除页面\tDelete", self.delete)
        if self.copied_pages:
            m.addSeparator()
            m.addAction("粘贴页面\tCtrl+V", self.paste)
        m.exec_(self.list.viewport().mapToGlobal(point))
        m.deleteLater()

    def goto(self, i):
        if self.pages:
            self.list.setCurrentRow(
                max(0, min(i, len(self.pages) - 1)), QItemSelectionModel.ClearAndSelect
            )

    def jump(self, delta):
        self.goto(self.list.currentRow() + delta)

    def goto_input(self):
        self.goto(self.page_number.value() - 1)

    def focus_input(self):
        self.page_number.setFocus()
        self.page_number.selectAll()

    def current_changed(self, *_):
        if not self.rebuilding:
            self.update_actions()
            self.render_preview()

    def schedule_thumbnails(self, *_):
        if self.rebuilding or self.closing or not hasattr(self, "thumb_timer"):
            return
        self.thumb_timer.stop()
        start = max(0, self.list.indexAt(QPoint(15, 10)).row())
        end = min(len(self.pages), start + max(4, self.list.viewport().height() // 90 + 3))
        visible = range(max(0, start - 1), end)
        # An icon holds a reference even after the cache evicts the pixmap.
        # Keep list item references only for the viewport and adjacent rows.
        for i in self.icon_rows.difference(visible):
            item = self.list.item(i)
            if item is not None:
                item.setIcon(QIcon())
            self.icon_rows.discard(i)
        self.pending = []
        for i in visible:
            if i in self.icon_rows or self.list.item(i) is None:
                continue
            key = self.key(self.pages[i])
            if key in self.thumbnails:
                self.thumbnails.move_to_end(key)
                self.list.item(i).setIcon(QIcon(self.thumbnails[key]))
                self.icon_rows.add(i)
            else:
                self.pending.append(i)
        if self.pending:
            self.thumb_timer.start(12)

    def fill_thumbnail(self):
        if self.closing or not self.pending:
            return
        i = self.pending.pop(0)
        if i < len(self.pages):
            page = self.pages[i]
            key = self.key(page)
            try:
                if key not in self.thumbnails:
                    self.thumbnails[key] = self.pixmap(page, 120, 154)
                    if len(self.thumbnails) > 32:
                        self.thumbnails.popitem(last=False)
                self.list.item(i).setIcon(QIcon(self.thumbnails[key]))
                self.icon_rows.add(i)
            except Exception as exc:
                self.list.item(i).setToolTip("无法预览：" + str(exc))
        if self.pending:
            self.thumb_timer.start(16)

    def pixmap(self, page, w, h):
        # A user-applied turn must take the same PDF /Rotate path as the
        # exported page to avoid one-pixel offsets at fractional scales.
        if (
            self.preserve.isChecked()
            and not page.rotation
            and not page.is_image
            and page.crop == (0, 0, 1, 1)
        ):
            source = self.library.source(page)[page.number]
            width, height = self.library.page_size(page, True)
            scale = min(w / width, h / height, 5)
            matrix = pdf.Matrix(scale, scale)
            return to_pixmap(source.get_pixmap(matrix=matrix, alpha=False))
        with self.library.document([page], self.preserve.isChecked()) as doc:
            bounds = doc[0].rect
            scale = min(w / bounds.width, h / bounds.height, 5)
            return to_pixmap(doc[0].get_pixmap(matrix=pdf.Matrix(scale, scale), alpha=False))

    def render_preview(self, *_):
        if self.rebuilding or self.closing:
            return
        i = self.list.currentRow()
        if not self.pages or not 0 <= i < len(self.pages):
            self.preview.clear()
            self.preview_key = None
            self.page_label.setText("本机离线处理  ·  文件保留在当前设备")
            return
        page = self.pages[i]
        self.page_number.setRange(1, len(self.pages))
        self.page_number.setValue(i + 1)
        self.total.setText(f"/ {len(self.pages)}")
        self.update_status()
        width, height = self.library.page_size(page, self.preserve.isChecked())
        vw, vh = self.scroll.viewport().width(), self.scroll.viewport().height()
        if self.zoom == "fit":
            w, h = max(120, vw - 27), max(110, vh - 18)
        elif self.zoom == "width":
            w = max(120, vw - 34)
            h = max(1, round(w * height / width) + 1)
        else:
            w, h = max(1, int(width * self.zoom)), max(1, int(height * self.zoom))
        dpr = self.devicePixelRatioF()
        key = (self.key(page), w, h, dpr)
        if key == self.preview_key:
            return
        try:
            density = max(1.0, min(dpr, 4000 / w, 4800 / h))
            pix = self.pixmap(page, min(round(w * density), 4000), min(round(h * density), 4800))
            pix.setDevicePixelRatio(density)
            self.preview.setPixmap(pix)
            self.preview.setMinimumSize(
                1 if self.zoom in ("fit", "width") else round(pix.width() / density) + 6,
                1 if self.zoom == "fit" else round(pix.height() / density) + 6,
            )
            self.preview_key = key
        except Exception as exc:
            self.preview.setText("无法预览此页：" + str(exc))
            self.preview_key = None

    def resizeEvent(self, e):
        super().resizeEvent(e)
        if hasattr(self, "render_timer") and not self.closing:
            self.schedule_thumbnails()
            self.render_timer.start(70)

    def showEvent(self, event):
        super().showEvent(event)
        handle = self.windowHandle()
        if handle and not getattr(self, "_tracking_screen", False):
            handle.screenChanged.connect(self.screen_changed)
            self._tracking_screen = True

    def screen_changed(self, _screen):
        if not self.closing:
            self.preview_key = None
            self.render_timer.start(70)

    def set_zoom(self, value):
        self.zoom = value
        self.zoom_choice.blockSignals(True)
        text = (
            "适合窗口"
            if value == "fit"
            else "适合宽度"
            if value == "width"
            else f"{round(value * 100)}%"
        )
        if self.zoom_choice.count() > 6:
            self.zoom_choice.removeItem(6)
        if self.zoom_choice.findText(text) < 0:
            self.zoom_choice.addItem(text)
        self.zoom_choice.setCurrentText(text)
        self.zoom_choice.blockSignals(False)
        self.preview.setMinimumSize(1, 1)
        self.render_preview()

    def zoom_chosen(self, i):
        if i < 6:
            self.set_zoom(["fit", "width", 1.0, 1.5, 2.0, 3.0][i])

    def change_zoom(self, amount):
        if not self.pages:
            return
        idx = max(0, self.list.currentRow())
        pw = self.library.page_size(self.pages[idx], self.preserve.isChecked())[0]
        pix = self.preview.pixmap()
        value = (
            self.zoom
            if isinstance(self.zoom, (int, float))
            else (pix.width() / pix.devicePixelRatioF() / pw if pix else 1)
        )
        self.set_zoom(max(0.2, min(4.0, round(value + amount, 2))))

    def eventFilter(self, obj, e):
        if obj is self.edit_panel and e.type() in (QEvent.Resize, QEvent.Show):
            self.adapt_toolbar()
        if hasattr(self, "scroll") and obj in (self.preview, self.scroll.viewport()):
            if (
                e.type() == QEvent.Resize
                and obj == self.scroll.viewport()
                and hasattr(self, "render_timer")
                and not self.closing
            ):
                self.render_timer.start(65)
            if e.type() == QEvent.Wheel and e.modifiers() & Qt.ControlModifier:
                self.change_zoom(0.15 if e.angleDelta().y() > 0 else -0.15)
                return True
            if e.type() == QEvent.MouseButtonDblClick:
                self.set_zoom("width" if self.zoom == "fit" else "fit")
                return True
            if e.type() == QEvent.MouseButtonPress and e.button() == Qt.LeftButton:
                self.drag_origin = (
                    e.globalPos(),
                    self.scroll.horizontalScrollBar().value(),
                    self.scroll.verticalScrollBar().value(),
                )
                self.preview.setCursor(Qt.ClosedHandCursor)
                return True
            if e.type() == QEvent.MouseMove and self.drag_origin:
                origin, x, y = self.drag_origin
                diff = e.globalPos() - origin
                self.scroll.horizontalScrollBar().setValue(x - diff.x())
                self.scroll.verticalScrollBar().setValue(y - diff.y())
                return True
            if e.type() == QEvent.MouseButtonRelease and self.drag_origin:
                self.drag_origin = None
                self.preview.unsetCursor()
                return True
        return super().eventFilter(obj, e)

    def run_job(self, kind, args):
        if self.busy:
            return None
        self.busy = True
        self.thumb_timer.stop()
        self.render_timer.stop()
        try:
            progress = Progress(self, kind, args)
            try:
                return progress.wait()
            finally:
                progress.result_data = None
                progress.deleteLater()
        except Exception as exc:
            QMessageBox.warning(self, "无法处理", str(exc))
            return None
        finally:
            self.busy = False
            self.schedule_thumbnails()

    def open_files(self, where="end"):
        paths, _ = QFileDialog.getOpenFileNames(self, "添加图片或 PDF", "", FILTER)
        self.import_files(paths, where)

    def import_files(self, paths, where="end"):
        if not paths:
            return
        if len(paths) == 1 and Path(paths[0]).is_dir():
            QMessageBox.information(self, "选择文件", "请添加图片或 PDF 文件。")
            return
        entries = [(str(p), "", None) for p in paths]
        self.import_entries(entries, where)

    def import_entries(self, entries, where):
        pos = (
            len(self.pages)
            if where == "end"
            else max(0, self.list.currentRow() + (where != "before"))
        )
        results = self.run_job("import", entries)
        if not results:
            return
        items, raw, failures = results
        errors = []
        inserted = 0
        for filename, message, offset in failures:
            if "密码" in message:
                password, ok = QInputDialog.getText(
                    self,
                    "受保护的 PDF",
                    Path(filename).name + "\n请输入打开密码。导出文件不会保留原密码。",
                    QLineEdit.Password,
                )
                if not ok:
                    continue
                result = self.run_job("import", [(filename, password, None)])
                if result:
                    more, payload, wrong = result
                    if more:
                        items[offset + inserted : offset + inserted] = more
                        inserted += len(more)
                        raw.update(payload)
                        continue
                    if wrong:
                        message = wrong[0][1]
                else:
                    continue
            errors.append(f"{Path(filename).name}  ·  {message}")
        if errors:
            QMessageBox.warning(self, "部分文件无法读取", "\n".join(errors[:12]))
        if not items:
            return
        if where == "range":
            d = PositionDialog(self, len(items), pos, len(self.pages))
            accepted = d.exec_()
            d.deleteLater()
            if not accepted:
                return
            items = [items[i] for i in d.chosen]
            pos = d.position.value() - 1
        self.checkpoint()
        self.library.register(raw)
        self.pages[pos:pos] = items
        self.rebuild(pos)

    def paste(self):
        if self.busy:
            return
        if self.copied_pages:
            self.library.register(self.copied_sources)
            self.insert_copies(self.copied_pages)
            return
        clipboard = QApplication.clipboard()
        mime = clipboard.mimeData()
        if not mime:
            return
        if mime.hasImage():
            image = clipboard.image()
            if image.isNull():
                return
            buffer = QBuffer()
            buffer.open(QIODevice.WriteOnly)
            if not image.save(buffer, "PNG"):
                QMessageBox.warning(self, "粘贴失败", "剪贴板中的图片格式无法读取。")
                return
            raw = bytes(buffer.data())
            if len(raw) > 1500000 or image.width() * image.height() > 4000000:
                self.import_entries([("粘贴图片.png", "", raw)], "end")
            else:
                try:
                    items = self.library.add_image(raw, "粘贴图片.png")
                    self.checkpoint()
                    pos = len(self.pages)
                    self.pages[pos:pos] = items
                    self.rebuild(pos)
                except Exception as exc:
                    QMessageBox.warning(self, "粘贴失败", str(exc))
        elif mime.hasUrls():
            self.import_files([u.toLocalFile() for u in mime.urls() if u.isLocalFile()])
        else:
            self.page_label.setText("剪贴板中没有图片。请先截图或复制图片。")

    def compress_pdf(self):
        if not self.pages:
            path, _ = QFileDialog.getOpenFileName(self, "选择要压缩的 PDF", "", "PDF (*.pdf)")
            if not path:
                return
            self.import_files([path])
        if self.pages:
            self.export("office")

    def export(self, mode="lossless", selected=False):
        if not self.pages or self.busy:
            return False
        config = ExportDialog(self, len(self.pages), self.selected(), mode, selected)
        accepted = config.exec_()
        config.deleteLater()
        if not accepted:
            return False
        whole = config.indices == list(range(len(self.pages)))
        pages = [self.pages[i] for i in config.indices]
        source_bytes = sum(self.library.origin_bytes[key] for key in {p.source for p in pages})
        settings = config.settings
        preserve = config.keep_pdf.isChecked()
        data = self.run_job("export", (self.library.payload(pages), pages, preserve, settings))
        if not data:
            return False
        raw, baseline = data
        try:
            dlg = ResultDialog(
                self,
                raw,
                baseline,
                settings[3] if settings[0] == "target" else 0,
                source_bytes,
            )
            try:
                if not dlg.exec_():
                    return False
            finally:
                dlg.doc.close()
                dlg.deleteLater()
            stem = Path(pages[0].label).stem if len({p.source for p in pages}) == 1 else "合并文档"
            suffix = "提取" if not whole else "压缩" if settings[0] != "lossless" else "整理"
            path, _ = QFileDialog.getSaveFileName(
                self, "另存为 PDF", f"{stem}_{suffix}.pdf", "PDF (*.pdf)"
            )
            if not path:
                return False
            if not path.lower().endswith(".pdf"):
                path += ".pdf"
                if (
                    Path(path).exists()
                    and QMessageBox.question(self, "确认覆盖", "文件已存在，是否覆盖？")
                    != QMessageBox.Yes
                ):
                    return False
            atomic_write(path, raw)
            if whole:
                self.saved_state = self.state()
            self.update_actions()
            box = QMessageBox(self)
            box.setWindowTitle("导出完成")
            box.setText(
                f"已保存 {len(pages)} 页  ·  {len(raw) / 1000000:.2f} MB\n{Path(path).name}"
            )
            view = box.addButton("打开 PDF", QMessageBox.ActionRole)
            folder = box.addButton("打开文件夹", QMessageBox.ActionRole)
            box.addButton("完成", QMessageBox.AcceptRole)
            box.exec_()
            try:
                if box.clickedButton() == view:
                    os.startfile(path)
                elif box.clickedButton() == folder:
                    os.startfile(str(Path(path).parent))
            except OSError as exc:
                QMessageBox.warning(self, "文件已保存，但无法打开", str(exc))
            return whole
        except Exception as exc:
            QMessageBox.warning(
                self,
                "未能导出",
                f"请检查文件是否被占用，以及目标文件夹是否可写。\n{exc}",
            )
            return False

    def can_discard(self):
        if self.state() == self.saved_state:
            return True
        box = QMessageBox(self)
        box.setWindowTitle("保留整理结果")
        box.setText("当前文档还有未导出的更改。")
        save = box.addButton("导出 PDF", QMessageBox.AcceptRole)
        save.setEnabled(bool(self.pages))
        discard = box.addButton("放弃更改", QMessageBox.DestructiveRole)
        cancel = box.addButton("取消", QMessageBox.RejectRole)
        box.setEscapeButton(cancel)
        box.exec_()
        if box.clickedButton() == save:
            return self.export()
        return box.clickedButton() == discard

    def new_document(self):
        if self.can_discard():
            self.clear_page_copy()
            self.library.close()
            self.pages = []
            self.undo_stack.clear()
            self.redo_stack.clear()
            self.thumbnails.clear()
            self.preserve.blockSignals(True)
            self.preserve.setChecked(False)
            self.preserve.blockSignals(False)
            self.saved_state = self.state()
            self.rebuild()
            self.set_zoom("fit")

    def closeEvent(self, e):
        if self.busy or not self.can_discard():
            e.ignore()
            return
        self.closing = True
        self.clear_page_copy()
        self.render_timer.stop()
        self.thumb_timer.stop()
        if self.settings:
            self.settings.setValue("theme", self.theme)
            if not self.isMaximized():
                self.settings.setValue("sizeF", self.size())
        self.library.close()
        e.accept()

    def dragEnterEvent(self, e):
        if e.mimeData().hasUrls():
            e.acceptProposedAction()

    def dropEvent(self, e):
        self.import_files([u.toLocalFile() for u in e.mimeData().urls() if u.isLocalFile()])
        e.acceptProposedAction()


def main():
    configure_dpi()
    app = QApplication(sys.argv)
    configure_app(app)
    window = Window()
    window.show()
    paths = [p for p in sys.argv[1:] if Path(p).is_file()]
    if paths:
        QTimer.singleShot(0, lambda: window.import_files(paths))
    sys.exit(app.exec_())
