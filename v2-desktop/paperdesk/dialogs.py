"""Document dialogs. Cropping is non-destructive and uses source coordinates."""

import multiprocessing as mp

from PyQt5.QtCore import QPointF, QRectF, Qt, QTimer
from PyQt5.QtGui import QColor, QImage, QPainter, QPen, QPixmap
from PyQt5.QtWidgets import (
    QCheckBox,
    QComboBox,
    QDialog,
    QDoubleSpinBox,
    QFormLayout,
    QHBoxLayout,
    QLabel,
    QLineEdit,
    QMessageBox,
    QProgressBar,
    QPushButton,
    QSpinBox,
    QStyle,
    QStyleOptionSpinBox,
    QVBoxLayout,
    QWidget,
)

from .core import parse_pages, pdf, rotate_crop
from .jobs import OFFICE, SMALL, work


def label(text, name="quiet"):
    w = QLabel(text)
    w.setObjectName(name)
    return w


def chevron(painter, rect, up=False):
    x, y = rect.center().x(), rect.center().y()
    sign = -1 if up else 1
    painter.drawLine(QPointF(x - 3.2, y - 1.5 * sign), QPointF(x, y + 1.5 * sign))
    painter.drawLine(QPointF(x, y + 1.5 * sign), QPointF(x + 3.2, y - 1.5 * sign))


class ChoiceBox(QComboBox):
    """Keep the dropdown marker legible in both Qt themes and at fractional DPI."""

    def paintEvent(self, event):
        super().paintEvent(event)
        painter = QPainter(self)
        painter.setRenderHint(QPainter.Antialiasing)
        painter.setPen(QPen(self.palette().buttonText().color(), 1.3, Qt.SolidLine, Qt.RoundCap))
        chevron(painter, self.rect().adjusted(self.width() - 24, 0, 0, 0))


class SpinArrows:
    def paintEvent(self, event):
        super().paintEvent(event)
        option = QStyleOptionSpinBox()
        self.initStyleOption(option)
        painter = QPainter(self)
        painter.setRenderHint(QPainter.Antialiasing)
        painter.setPen(QPen(self.palette().buttonText().color(), 1.2, Qt.SolidLine, Qt.RoundCap))
        for action in (QStyle.SC_SpinBoxUp, QStyle.SC_SpinBoxDown):
            bounds = self.style().subControlRect(QStyle.CC_SpinBox, option, action, self)
            chevron(painter, bounds, action == QStyle.SC_SpinBoxUp)


class NumberBox(SpinArrows, QSpinBox):
    pass


class DecimalBox(SpinArrows, QDoubleSpinBox):
    pass


def controls(parent, layout, title):
    row = QHBoxLayout()
    row.addStretch()
    cancel = QPushButton("取消")
    cancel.clicked.connect(parent.reject)
    ok = QPushButton(title)
    ok.setObjectName("primary")
    ok.setDefault(True)
    ok.clicked.connect(parent.accept)
    row.addWidget(cancel)
    row.addWidget(ok)
    layout.addLayout(row)
    return ok


class Progress(QDialog):
    def __init__(self, parent, kind, args):
        super().__init__(parent)
        self.setWindowTitle("正在处理")
        self.setFixedWidth(390)
        layout = QVBoxLayout(self)
        layout.setContentsMargins(23, 23, 23, 23)
        self.info = label("正在准备文档…", "subhead")
        layout.addWidget(self.info)
        self.bar = QProgressBar()
        self.bar.setTextVisible(False)
        layout.addWidget(self.bar)
        cancel = QPushButton("取消")
        cancel.clicked.connect(self.reject)
        layout.addWidget(cancel, alignment=Qt.AlignRight)
        self.result_data = None
        self.error = None
        self.conn, sender = mp.Pipe(duplex=False)
        self.proc = mp.Process(target=work, args=(sender, kind, args), daemon=True)
        self.proc.start()
        sender.close()
        self.poll = QTimer(self)
        self.poll.timeout.connect(self.read)
        self.poll.start(30)

    def read(self):
        try:
            while self.conn.poll():
                event = self.conn.recv()
                if event[0] == "progress":
                    self.bar.setValue(event[1])
                    self.info.setText(event[2])
                else:
                    if event[0] == "ok":
                        self.result_data = event[1]
                    else:
                        self.error = event[1]
                    self.poll.stop()
                    self.accept()
                    return
            if not self.proc.is_alive():
                self.error = "处理进程意外退出。请检查源文件与可用内存。"
                self.reject()
        except (EOFError, OSError):
            self.error = "处理进程中断，原始文件未修改。"
            self.reject()

    def wait(self):
        try:
            completed = self.exec_()
        finally:
            self.poll.stop()
            if self.proc.is_alive():
                self.proc.terminate()
            self.proc.join(2)
            self.conn.close()
        if self.error:
            QMessageBox.warning(self.parent(), "未能完成处理", self.error)
        return self.result_data if completed else None


class PositionDialog(QDialog):
    def __init__(self, parent, count, position, total):
        super().__init__(parent)
        self.setWindowTitle("选择插入页面")
        self.setMinimumWidth(400)
        body = QVBoxLayout(self)
        body.addWidget(label(f"已读取 {count} 页，可选择其中一部分", "subhead"))
        self.range = QLineEdit()
        self.range.setPlaceholderText("留空添加全部，或输入 1, 3-5")
        body.addWidget(self.range)
        self.position = NumberBox()
        self.position.setRange(1, total + 1)
        self.position.setValue(position + 1)
        self.position.setPrefix("插入后从第 ")
        self.position.setSuffix(" 页开始")
        body.addWidget(self.position)
        self.chosen = []
        controls(self, body, "插入")
        self.count = count

    def accept(self):
        try:
            self.chosen = parse_pages(self.range.text(), self.count)
        except ValueError:
            QMessageBox.warning(self, "页码有误", f"请输入 1 到 {self.count} 的页码，例如 1,3-5。")
            return
        super().accept()


class ExportDialog(QDialog):
    def __init__(self, parent, total, selected, mode="lossless", selection=False):
        super().__init__(parent)
        self.setWindowTitle("压缩 PDF" if mode != "lossless" else "导出 PDF")
        self.setMinimumWidth(450)
        self.total, self.selected = total, selected
        body = QVBoxLayout(self)
        body.setSpacing(11)
        body.setContentsMargins(20, 18, 20, 18)
        body.addWidget(label("选择页面与文件质量", "headline"))
        form = QFormLayout()
        self.form = form
        form.setSpacing(8)
        body.addLayout(form)
        self.scope = ChoiceBox()
        self.scope.addItems([f"全部 {total} 页", f"选中的 {len(selected)} 页", "指定页码"])
        self.scope.model().item(1).setEnabled(bool(selected))
        self.scope.setCurrentIndex(int(bool(selection and selected)))
        form.addRow("导出范围", self.scope)
        self.range = QLineEdit()
        self.range.setPlaceholderText("例如 1, 3-5, 8")
        form.addRow("页码", self.range)
        self.kind = ChoiceBox()
        self.kind.addItems(
            [
                "无损优化",
                f"办公质量 · {OFFICE[0]} DPI",
                f"小文件 · {SMALL[0]} DPI",
                "自定义图片质量",
                "按目标体积压缩",
            ]
        )
        self.kind.setCurrentIndex(1 if mode == "office" else 0)
        form.addRow("文件质量", self.kind)
        self.dpi = NumberBox()
        self.dpi.setRange(60, 600)
        self.dpi.setValue(OFFICE[0])
        self.dpi.setSuffix(" DPI")
        self.quality = NumberBox()
        self.quality.setRange(25, 100)
        self.quality.setValue(OFFICE[1])
        self.quality.setSuffix(" %")
        self.target = DecimalBox()
        self.target.setRange(0.1, 4096)
        self.target.setDecimals(1)
        self.target.setValue(5)
        self.target.setSuffix(" MB")
        form.addRow("分辨率", self.dpi)
        form.addRow("图片质量", self.quality)
        form.addRow("目标体积", self.target)
        self.keep_pdf = QCheckBox("保留 PDF 原尺寸，忽略 A4 方向和页边距")
        self.keep_pdf.setChecked(mode == "office" or parent.preserve.isChecked())
        self.keep_pdf.setEnabled(any(not page.is_image for page in parent.pages))
        body.addWidget(self.keep_pdf)
        self.help = label("")
        self.help.setWordWrap(True)
        body.addWidget(self.help)
        controls(self, body, "生成并预览")
        self.kind.currentIndexChanged.connect(self.sync)
        self.scope.currentIndexChanged.connect(self.sync)
        self.sync()

    def sync(self):
        idx = self.kind.currentIndex()
        for field, visible in (
            (self.range, self.scope.currentIndex() == 2),
            (self.target, idx == 4),
            (self.dpi, idx == 3),
            (self.quality, idx == 3),
        ):
            field.setVisible(visible)
            self.form.labelForField(field).setVisible(visible)
        if idx in (1, 2):
            dpi, quality = OFFICE if idx == 1 else SMALL
            self.dpi.setValue(dpi)
            self.quality.setValue(quality)
        self.help.setText(
            [
                "保留图像质量，清理重复对象。已优化过的 PDF 可能不会进一步缩小。",
                f"适合普通办公和打印。图片质量 {OFFICE[1]}，保留原有文字与矢量内容。",
                f"适合发送和屏幕阅读。图片质量 {SMALL[1]}，请检查印章、小字或细线。",
                "按所选分辨率与质量优化内嵌图片。较低的数值可能损失细节。",
                "试算接近目标的清晰度。无法达到时会展示尝试中最小的结果。",
            ][idx]
        )
        if self.isVisible():
            self.layout().activate()
            self.resize(self.width(), self.sizeHint().height())

    def accept(self):
        try:
            if self.scope.currentIndex() == 2 and not self.range.text().strip():
                raise ValueError()
            self.indices = (
                self.selected
                if self.scope.currentIndex() == 1
                else parse_pages(
                    self.range.text() if self.scope.currentIndex() == 2 else "",
                    self.total,
                )
            )
        except ValueError:
            QMessageBox.warning(self, "页码有误", f"请输入 1 到 {self.total} 范围内的有效页码。")
            return
        self.settings = (
            ["lossless", "office", "small", "custom", "target"][self.kind.currentIndex()],
            self.dpi.value(),
            self.quality.value(),
            int(self.target.value() * 1000000),
        )
        super().accept()


def to_pixmap(p):
    # Borrow MuPDF's RGB buffer only until Qt owns the converted pixels.
    image = QImage(p.samples_mv, p.width, p.height, p.stride, QImage.Format_RGB888)
    return QPixmap.fromImage(image.convertToFormat(QImage.Format_RGB32))


class ResultDialog(QDialog):
    def __init__(self, parent, data, baseline, goal, original):
        super().__init__(parent)
        self.setWindowTitle("检查导出结果")
        box = QVBoxLayout(self)
        box.setContentsMargins(20, 18, 20, 18)
        self.doc = pdf.open(stream=data, filetype="pdf")
        size = lambda n: f"{n / 1_000_000:.2f} MB" if n >= 100000 else f"{n / 1000:.1f} KB"
        box.addWidget(label(f"{len(self.doc)} 页   ·   {size(len(data))}", "headline"))
        box.addWidget(label(f"原始文件共 {size(original)}   ·   本次排版无损版 {size(baseline)}"))
        if goal and len(data) > goal:
            box.addWidget(QLabel("未达到指定体积。已保留尝试结果中最小的版本。"))
        elif len(data) >= original:
            box.addWidget(label("导出大小未低于源文件总大小，可取消并保留原件。"))
        self.image = QLabel()
        self.image.setAlignment(Qt.AlignCenter)
        self.image.setMinimumSize(340, 240)
        box.addWidget(self.image, 1)
        self.page = NumberBox()
        self.page.setRange(1, len(self.doc))
        self.page.setSuffix(f" / {len(self.doc)} 页")
        self.page.valueChanged.connect(self.render)
        box.addWidget(self.page, alignment=Qt.AlignCenter)
        controls(self, box, "另存为 PDF")
        self.resize(480, min(660, parent.screen().availableGeometry().height() - 55))
        self.render()

    def render(self):
        page = self.doc[self.page.value() - 1]
        z = min(
            max(100, self.image.width() - 10) / page.rect.width,
            max(100, self.image.height() - 10) / page.rect.height,
        )
        dpr = self.devicePixelRatioF()
        pix = to_pixmap(page.get_pixmap(matrix=pdf.Matrix(z * dpr, z * dpr), alpha=False))
        pix.setDevicePixelRatio(dpr)
        self.image.setPixmap(pix)

    def resizeEvent(self, e):
        super().resizeEvent(e)
        if hasattr(self, "page"):
            self.render()


class CropCanvas(QWidget):
    def __init__(self, pix, crop):
        super().__init__()
        self.pix = pix
        self.setMinimumSize(360, 220)
        self.setMouseTracking(True)
        self.crop = QRectF(crop[0], crop[1], crop[2] - crop[0], crop[3] - crop[1])
        self.mode = None
        self.ratio = 0.0

    def frame(self):
        sz = self.pix.size().scaled(
            max(20, self.width() - 30), max(20, self.height() - 30), Qt.KeepAspectRatio
        )
        return QRectF(
            (self.width() - sz.width()) / 2,
            (self.height() - sz.height()) / 2,
            sz.width(),
            sz.height(),
        )

    def rect_for_crop(self):
        f, c = self.frame(), self.crop
        return QRectF(
            f.left() + c.left() * f.width(),
            f.top() + c.top() * f.height(),
            c.width() * f.width(),
            c.height() * f.height(),
        )

    def paintEvent(self, e):
        p = QPainter(self)
        p.setRenderHint(QPainter.SmoothPixmapTransform)
        f, c = self.frame(), self.rect_for_crop()
        p.drawPixmap(f, self.pix, QRectF(self.pix.rect()))
        p.fillRect(f, QColor(7, 22, 43, 148))
        p.setClipRect(c)
        p.drawPixmap(f, self.pix, QRectF(self.pix.rect()))
        p.setClipping(False)
        p.setPen(QPen(QColor(255, 255, 255, 160), 1))
        for q in (1 / 3, 2 / 3):
            p.drawLine(
                QPointF(c.left() + q * c.width(), c.top()),
                QPointF(c.left() + q * c.width(), c.bottom()),
            )
            p.drawLine(
                QPointF(c.left(), c.top() + q * c.height()),
                QPointF(c.right(), c.top() + q * c.height()),
            )
        p.setPen(QPen(QColor("#2981ff"), 2))
        p.drawRect(c)
        p.setBrush(Qt.white)
        for pt in (c.topLeft(), c.topRight(), c.bottomLeft(), c.bottomRight()):
            p.drawEllipse(pt, 5, 5)

    def apply_ratio(self, r):
        f = self.frame()
        self.ratio = r
        if not r:
            return
        ratio = r * f.height() / f.width()
        w, h = min(1.0, ratio), min(1.0, 1.0 / ratio)
        self.crop = QRectF((1 - w) / 2, (1 - h) / 2, w, h)
        self.update()

    def mousePressEvent(self, e):
        f, c = self.frame(), self.rect_for_crop()
        self.start = QPointF(e.pos())
        self.initial = c
        for a, b in [
            (c.topLeft(), c.bottomRight()),
            (c.topRight(), c.bottomLeft()),
            (c.bottomLeft(), c.topRight()),
            (c.bottomRight(), c.topLeft()),
        ]:
            if (self.start - a).manhattanLength() < 19:
                self.mode = "size"
                self.anchor = b
                return
        if c.contains(self.start):
            self.mode = "move"
        elif f.contains(self.start):
            self.mode = "size"
            self.anchor = self.start

    def mouseMoveEvent(self, e):
        f = self.frame()
        pt = QPointF(e.pos())
        if self.mode == "move":
            r = self.initial.translated(pt - self.start)
            r.moveLeft(max(f.left(), min(r.left(), f.right() - r.width())))
            r.moveTop(max(f.top(), min(r.top(), f.bottom() - r.height())))
        elif self.mode == "size":
            x = max(f.left(), min(pt.x(), f.right())) - self.anchor.x()
            y = max(f.top(), min(pt.y(), f.bottom())) - self.anchor.y()
            if self.ratio:
                w = min(abs(x), abs(y) * self.ratio)
                x, y = (1 if x > 0 else -1) * w, (1 if y > 0 else -1) * w / self.ratio
            r = QRectF(self.anchor, self.anchor + QPointF(x, y)).normalized()
            if min(r.width(), r.height()) < 8:
                return
        else:
            c = self.rect_for_crop()
            self.setCursor(Qt.SizeAllCursor if c.contains(pt) else Qt.CrossCursor)
            return
        self.crop = QRectF(
            (r.x() - f.x()) / f.width(),
            (r.y() - f.y()) / f.height(),
            r.width() / f.width(),
            r.height() / f.height(),
        )
        self.update()

    def mouseReleaseEvent(self, e):
        self.mode = None


class CropDialog(QDialog):
    def __init__(self, parent, item, library):
        super().__init__(parent)
        self.setWindowTitle("裁剪图片" if item.is_image else "裁剪 PDF 可见区域")
        self.resize(min(800, parent.width() - 40), min(650, parent.height() - 50))
        layout = QVBoxLayout(self)
        row = QHBoxLayout()
        row.addWidget(label("拖动四角调整范围，拖动选区移动", "subhead"))
        row.addStretch()
        ratios = ChoiceBox()
        ratios.addItems(["自由比例", "A4 纵向", "A4 横向", "1 : 1", "4 : 3", "16 : 9"])
        row.addWidget(ratios)
        reset = QPushButton("恢复原图")
        row.addWidget(reset)
        layout.addLayout(row)
        page = library.source(item)[item.number]
        # page.rect and get_pixmap already account for the PDF's own /Rotate.
        # Only the additional rotation requested in the editor is applied here.
        self.rotation = item.rotation
        w, h = page.rect.width, page.rect.height
        if self.rotation % 180:
            w, h = h, w
        z = min(1600 / w, 1300 / h)
        matrix = pdf.Matrix(z, z).prerotate(self.rotation)
        pix = to_pixmap(page.get_pixmap(matrix=matrix, alpha=False))
        self.canvas = CropCanvas(pix, rotate_crop(item.crop, self.rotation))
        layout.addWidget(self.canvas, 1)
        ratios.currentIndexChanged.connect(
            lambda i: self.canvas.apply_ratio([0, 210 / 297, 297 / 210, 1, 4 / 3, 16 / 9][i])
        )

        def restore():
            ratios.setCurrentIndex(0)
            self.canvas.crop = QRectF(0, 0, 1, 1)
            self.canvas.update()

        reset.clicked.connect(restore)
        layout.addWidget(
            label("按当前方向裁剪。裁剪仅改变可见范围，不能用于遮盖敏感信息。")
        )
        controls(self, layout, "应用裁剪")

    def value(self):
        c = self.canvas.crop
        return rotate_crop((c.left(), c.top(), c.right(), c.bottom()), -self.rotation)
