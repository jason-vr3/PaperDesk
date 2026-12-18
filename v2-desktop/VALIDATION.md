# Desktop v2.0-beta.2 验证记录

2026-12-18 在 Windows 10 x64，内部版本 19045，使用 CPython 3.12.10、Qt 5.15.2、PyMuPDF 1.26.7。测试资料由脚本生成，未读取实际办公文件或系统剪贴板。

## 已完成

- 48 项单元与界面测试，其中 10 项专门验证新版布局。在独立的离屏测试进程分别模拟 100%、125%、150%、175%、200% 缩放，每档再跑这 10 项。每次检查 12 种窗口尺寸，范围从 760×450 到 1400×900，并测试拉宽缩略图栏、长文件名、边距菜单、多选及导出参数联动。
- Windows 原生 Qt 隐藏窗口测得此机器的显示比例为 150%（144 DPI）。旧版取整为 200%，新版按 150% 运行。在相同 1160×760 窗口与离屏 100% 环境比较，原工具栏为两排各 50 个逻辑像素，新版一排 41 个逻辑像素。预览区高度由 476 增至 553，同一页的横向 A4 预览由 648×458 增至 757×535。此处比较预览显示，导出文件仍为 A4。
- 自动化测试覆盖旋转、自动与锁定方向、原 PDF 尺寸、裁剪后坐标和文字方向、留白、排序与撤销、混合导入、粘贴追加、选择提取、加密文档、取消处理、保存失败保护、目标无法达到时的回退。121 页独立文字页导出后检查页数和多处文字。
- 对可携程序执行 Windows Qt 平台加载检查。自检时清空 Python / Qt 路径变量，PATH 仅保留系统目录；另用 Qt offscreen 模式验证真实窗口、对话框、剪贴板、导入导出进程及 PDF 重读。已检查 1160×760 与 830×575 两种窗口、亮色和深色主题、整页预览滚动条。
- 30 页含可选文字和矢量图表的 PDF 加 1 张 2200×1350 JPEG，横纵向混排。生成的无损版约 3.52 MB，目标 1 MB，压缩版约 0.91 MB。重读检查 31 页、方向和首屏文字，渲染首屏。不同源文件的压缩效果会有差异。
- 脚本对 Windows 可携包及源码包分别核对 SHA-256 和 ZIP 完整性，在含中文和空格的新目录解压运行。独立诊断助手能列出所需 DLL 及版本。验证报告位于构建目录下的 tmp/verified，目录未随软件分发。

## 复现缩放测试

在解压后的源码根目录用 PowerShell 执行。测试仅在独立进程使用离屏插件，使用合成文件，并核对 Qt 实际报告的设备缩放值。

```powershell
.\.venv\Scripts\python.exe -m unittest discover
.\.venv\Scripts\python.exe scripts\check_scales.py
```

## Windows Server 2016

旧版本使用 Qt 6。对旧包的 Qt6Core.dll 静态检查发现它直接依赖 KERNEL32 中的 SetThreadDescription。[微软说明](https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-setthreaddescription)指出 Server 2016 与 Windows 10 1607 需要在运行时从 KernelBase.dll 动态解析此函数。这是旧错误的一条具体线索。

本版改用 Qt 5.15.2 和 PyQt5，保留 Windows 桌面与离屏两个平台插件。检查可携包的 EXE、DLL、PYD 常规导入表，未见直接导入 SetThreadDescription 或 GetThreadDescription。检查所需 MSVCP140 与 VCRUNTIME140 符号均能由随包组件提供。

**仍未验证** Windows Server 2016 1607 内部版本 14393.3986 的真实远程桌面、系统补丁和组策略。静态检查不覆盖系统的全部 API、动态解析或第三方安全软件限制。本机通过不代表远端必然通过。也未测试数百 MB 的典型用户扫描文件、损坏文件的所有变体或无桌面 Windows。

## 远端复测建议

完整解压到独立目录，先启动 PaperDesk-Desktop.exe。导入一张横图与普通 PDF，测试导出和重新打开。若未启动，可独立运行 PaperDesk-Diagnostics.exe，保存 DLL 清单并核对系统版本。报告不会自动发送。
