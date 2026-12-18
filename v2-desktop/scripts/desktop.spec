# -*- mode: python ; coding: utf-8 -*-
# Packaging recipe for a Windows raster-only QWidget application.
from pathlib import Path

root = Path(SPECPATH).parent
analysis = Analysis(
    [str(root / 'main.py')],
    datas=[(str(root/'assets'/'PaperDesk.ico'), 'assets'), (str(root/'assets'/'PaperDesk.png'), 'assets')],
    excludes=['PyQt5.QtNetwork','PyQt5.QtQml','PyQt5.QtQuick','PyQt5.QtOpenGL',
              'PyQt5.QtSql','PyQt5.QtTest','numpy','tkinter','PIL.AvifImagePlugin','PIL._avif'],
)

# QtGui's generic hook collects GPU and WebGL/QML stacks which this app never uses.
# Keep x64 Windows / offscreen plugins and the QIcon loader. Pillow reads documents.
def select_binary(name, source, kind):
    dst = Path(name)
    lower = dst.name.lower()
    if 'PyQt5' in dst.parts:
        if 'plugins' in dst.parts and lower not in {
            'qwindows.dll', 'qoffscreen.dll', 'qico.dll', 'qwindowsvistastyle.dll',
        }:
            return None
        if dst.parent.name == 'bin':
            if lower in {'msvcp140.dll', 'msvcp140_1.dll'}:
                # Let PyMuPDF's separate workers resolve these before Qt starts.
                return dst.name, source, kind
            if lower not in {'qt5core.dll','qt5gui.dll','qt5widgets.dll'}:
                return None
    return name, source, kind

analysis.binaries = [item for record in analysis.binaries if (item := select_binary(*record))]
analysis.datas = [item for item in analysis.datas if 'translations' not in Path(item[0]).parts]
pyz = PYZ(analysis.pure)
exe = EXE(
    pyz, analysis.scripts, [], exclude_binaries=True, name='PaperDesk-Desktop',
    console=False, upx=False, icon=str(root/'assets'/'PaperDesk.ico'),
)
coll = COLLECT(exe, analysis.binaries, analysis.datas, upx=False, name='PaperDesk-Desktop')
