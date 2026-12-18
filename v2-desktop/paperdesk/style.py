import winreg

from PyQt5.QtCore import QPointF, QRectF, Qt
from PyQt5.QtGui import QColor, QIcon, QPainter, QPainterPath, QPen, QPixmap


def system_dark():
    try:
        with winreg.OpenKey(
            winreg.HKEY_CURRENT_USER,
            r"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
        ) as key:
            return winreg.QueryValueEx(key, "AppsUseLightTheme")[0] == 0
    except OSError:
        return False


def style(dark):
    bg, mid, end, glass, line, ink, muted, button, tint, blue, disabled, panel = (
        (
            "#17243a",
            "#182c3b",
            "#203042",
            "#24364a",
            "#394e65",
            "#eff5ff",
            "#aebfd0",
            "#31455c",
            "#244e75",
            "#8cc2ff",
            "#728398",
            "#192b3c",
        )
        if dark
        else (
            "#e6f1fd",
            "#e5f6f2",
            "#e5ebfb",
            "rgba(255,255,255,206)",
            "rgba(255,255,255,248)",
            "#1c3047",
            "#50667d",
            "rgba(255,255,255,193)",
            "#d1e6fd",
            "#1157ac",
            "#91a2b8",
            "#f8fbff",
        )
    )
    desk = "#192c40" if dark else "rgba(126,163,201,40)"
    return f"""
    QWidget {{font-family:'Microsoft YaHei UI','Microsoft YaHei','Segoe UI'; font-size:13px; color:{ink};}}
    QWidget#root {{background:qlineargradient(x1:0,y1:0,x2:1,y2:1,stop:0 {bg},stop:0.52 {mid},stop:1 {end});}}
    QDialog, QMessageBox, QMenu, QToolTip, QInputDialog, QComboBox QAbstractItemView {{background:{panel};color:{ink};}}
    QFrame#glass {{background:{glass};border:1px solid {line};border-radius:19px;}}
    QFrame#workspace {{background:{desk};border:1px solid {line};border-radius:19px;}}
    QFrame#tools {{background:{glass};border:1px solid {line};border-radius:14px;}}
    QLabel#brand {{font-size:18px;font-weight:700;}}
    QLabel#headline {{font-size:20px;font-weight:600;}}
    QLabel#subhead {{font-size:14px;font-weight:600;}}
    QLabel#quiet {{color:{muted};font-size:12px;}}
    QLabel#caption {{color:{muted};font-size:11px;}}
    QLabel#docTitle {{color:{muted};font-size:13px;}}
    QPushButton {{background:{button};border:1px solid {line};border-radius:10px;padding:6px 11px;min-height:18px;}}
    QPushButton#tool, QPushButton#small {{padding:4px 8px;min-height:19px;font-size:13px;}}
    QPushButton#iconTool {{padding:4px 3px;min-height:19px;min-width:19px;border-radius:9px;}}
    QPushButton#small {{padding:4px 7px;font-size:12px;}}
    QPushButton:focus {{border-color:#69a4ee;}}
    QPushButton:hover, QMenu::item:selected {{background:{tint};color:{blue};}}
    QPushButton:pressed {{background:#c6dfff;color:#205eae;}}
    QPushButton:checked {{background:{tint};color:{blue};border:1px solid #9ec6ff;}}
    QPushButton:disabled {{color:{disabled};background:transparent;border-color:transparent;}}
    QPushButton#primary {{color:white;background:#1b65d9;border:1px solid #4594f7;padding:7px 16px;font-weight:600;}}
    QPushButton#primary:hover {{background:#145dd5;}}
    QPushButton#primary:disabled {{background:#9fb6d4;border-color:#a7bed9;}}
    QPushButton#flat {{background:transparent;border:1px solid transparent;padding:4px 7px;font-size:12px;}}
    QPushButton#flat:hover {{background:{tint};}}
    QComboBox,QLineEdit,QSpinBox,QDoubleSpinBox {{background:{button};border:1px solid rgba(120,150,193,88);border-radius:8px;padding:4px 7px;}}
    QComboBox {{padding-right:19px;}}
    QComboBox::drop-down {{border:none;width:0px;}}
    QDialog QSpinBox, QDialog QDoubleSpinBox {{padding-right:22px;}}
    QSpinBox::up-button, QSpinBox::down-button, QDoubleSpinBox::up-button, QDoubleSpinBox::down-button {{border:none;width:21px;background:transparent;}}
    QSpinBox::up-button:hover, QSpinBox::down-button:hover, QDoubleSpinBox::up-button:hover, QDoubleSpinBox::down-button:hover {{background:{tint};border-radius:5px;}}
    QCheckBox {{spacing:5px;font-size:12px;}}
    QMenu {{padding:4px;border:1px solid rgba(123,149,179,85);}}
    QMenu::item {{padding:5px 12px 5px 24px;border-radius:6px;font-size:13px;}}
    QMenu::separator {{height:1px;background:rgba(123,149,179,65);margin:3px 8px;}}
    QListWidget {{background:transparent;border:none;outline:none;}}
    QScrollArea, QScrollArea > QWidget > QWidget {{background:transparent;border:none;}}
    QScrollBar:vertical {{width:8px;background:transparent;}}
    QScrollBar:horizontal {{height:8px;background:transparent;}}
    QScrollBar::handle {{background:#95aec7;border-radius:4px;min-width:15px;min-height:15px;}}
    QScrollBar::add-line,QScrollBar::sub-line {{height:0px;width:0px;}}
    QProgressBar {{border:none;background:{tint};min-height:10px;border-radius:5px;}}
    QProgressBar::chunk {{background:#257aee;border-radius:5px;}}
    QSplitter::handle {{background:transparent;}}
    """


def icon(name, color="#3b72ae"):
    pm = QPixmap(44, 44)
    pm.fill(Qt.transparent)
    p = QPainter(pm)
    p.setRenderHint(QPainter.Antialiasing)
    p.scale(2, 2)
    p.setPen(QPen(QColor(color), 1.7, Qt.SolidLine, Qt.RoundCap, Qt.RoundJoin))

    def stroke(*pairs):
        path = QPainterPath(QPointF(*pairs[0]))
        for pt in pairs[1:]:
            path.lineTo(*pt)
        p.drawPath(path)

    if name in ("left", "right"):
        if name == "right":
            p.translate(22, 0)
            p.scale(-1, 1)
        stroke((3, 3), (3, 9), (9, 9))
        arc = QPainterPath(QPointF(3, 9))
        arc.cubicTo(6, -1, 20, 1, 20, 11)
        arc.cubicTo(20, 20, 8, 23, 4, 15)
        p.drawPath(arc)
    elif name in ("undo", "redo"):
        if name == "redo":
            p.translate(22, 0)
            p.scale(-1, 1)
        stroke((7, 3), (3, 7), (7, 11))
        path = QPainterPath(QPointF(3, 7))
        path.lineTo(13, 7)
        path.cubicTo(21, 7, 21, 18, 13, 18)
        p.drawPath(path)
    elif name == "copy":
        p.drawRoundedRect(QRectF(7, 7, 12, 13), 2, 2)
        stroke((14, 4), (14, 2), (3, 2), (3, 15), (4, 15))
    elif name == "crop":
        stroke((6, 2), (6, 16), (20, 16))
        stroke((2, 6), (16, 6), (16, 20))
    elif name == "delete":
        stroke((3, 6), (19, 6))
        stroke((8, 4), (8, 2), (14, 2), (14, 4))
        stroke((5, 7), (6, 19), (16, 19), (17, 7))
        stroke((9, 9), (9, 15))
        stroke((13, 9), (13, 15))
    elif name == "plus":
        stroke((3, 11), (19, 11))
        stroke((11, 3), (11, 19))
    elif name == "paste":
        p.drawRoundedRect(QRectF(4, 4, 14, 16), 2, 2)
        p.drawRoundedRect(QRectF(8, 2, 6, 4), 1, 1)
        stroke((8, 11), (14, 11))
        stroke((8, 15), (12, 15))
    elif name == "save":
        stroke((11, 2), (11, 14))
        stroke((6, 9), (11, 14), (16, 9))
        stroke((3, 14), (3, 19), (19, 19), (19, 14))
    elif name == "more":
        for x in (5, 11, 17):
            p.drawEllipse(QPointF(x, 11), 1, 1)
    elif name in ("prev", "next"):
        if name == "next":
            p.translate(22, 0)
            p.scale(-1, 1)
        stroke((14, 4), (7, 11), (14, 18))
    elif name == "compress":
        stroke((3, 3), (8, 8))
        stroke((3, 8), (8, 8), (8, 3))
        stroke((19, 19), (14, 14))
        stroke((19, 14), (14, 14), (14, 19))
        stroke((3, 19), (8, 14))
        stroke((3, 14), (8, 14), (8, 19))
        stroke((19, 3), (14, 8))
        stroke((19, 8), (14, 8), (14, 3))
    p.end()
    return QIcon(pm)
