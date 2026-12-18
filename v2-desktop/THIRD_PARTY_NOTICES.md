# 第三方组件与源码

PaperDesk Desktop 原创代码按 AGPL-3.0-or-later 提供。可携包的 `licenses` 目录包含随依赖提供的许可及声明，源码包的 `legal` 目录另附 GPLv3 和 LGPLv3。程序以独立文件动态加载 Qt 库，允许按适用许可证替换库并调试替换版本。下列链接对应源代码、版本及项目说明。

| 组件 | 版本与出处 | 许可与用途 |
| --- | --- | --- |
| CPython | [3.12.10](https://www.python.org/downloads/release/python-31210/) | PSF 许可及发行版内声明，解释器和标准库 |
| PyQt5 | [5.15.11](https://pypi.org/project/PyQt5/5.15.11/#files) | [GNU GPL v3](https://www.riverbankcomputing.com/software/pyqt/intro)，Qt 绑定 |
| Qt | [5.15.2](https://download.qt.io/archive/qt/5.15/5.15.2/single/) | [PyQt5-Qt5 5.15.2](https://pypi.org/project/PyQt5-Qt5/5.15.2/) 的 LGPL v3 动态库及插件 |
| PyQt5-sip | [12.20.1](https://pypi.org/project/PyQt5-sip/12.20.1/#files) | BSD-2-Clause，绑定支持库 |
| PyMuPDF / MuPDF | [PyMuPDF 1.26.7](https://pypi.org/project/PyMuPDF/1.26.7/#files) 和 [MuPDF 源码](https://mupdf.com/releases/) | GNU AGPL v3，PDF 解析、合成与图片优化 |
| Pillow | [13.0.0](https://pypi.org/project/pillow/13.0.0/#files) | MIT-CMU 及其附随声明，图像解码与方向校正 |
| PyInstaller | [6.22.3](https://pypi.org/project/pyinstaller/6.22.3/#files) | GPL 及随附引导程序例外，构建和启动 |
| Microsoft Visual C++ 运行库 | CPython、Qt 对应的可再发行 DLL | Microsoft 许可，原生动态库支持 |

同版本源码包随便携版一同提供。依赖版本固定在 requirements.txt 和 requirements-build.txt。发布者分发修改版本时，应同时提供相应源码、构建说明及第三方组件许可，并检查适用的源码提供义务。
