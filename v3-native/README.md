# 轻页 PaperDesk Native v3.0-beta.2

Windows x64 免安装桌面版。作者 [jason-vr3](https://github.com/jason-vr3)，项目由 OpenAI Codex 辅助开发和测试。软件在本机离线处理文件。

## 打开软件

1. 将 Windows x64 压缩包**完整解压**到本地文件夹，双击 PaperDesk.Native.exe。同目录的 DLL 和配置文件都要保留。
2. 系统需有交互式 Windows 桌面、.NET Framework 4.6.2 或更新版本及 WPF。软件无需管理员权限，不依赖 Python、Qt 或 WebView2。
3. Windows Server 2016 桌面环境（1607，14393）是兼容目标。此测试版在 Windows 10 x64 上验证过，尚未在目标远程系统上实测。没有桌面的 Server Core 无法使用 WPF 界面。

## 常用操作

- **组成 PDF**。直接拖入文件，或点「添加文件」。复制图片、截图后按 Ctrl+V。每张图片占一页，连续添加会追加到末尾。支持 PDF、PNG、JPG、JPEG、BMP、TIF、TIFF 和 GIF。多帧图片仅取第一帧，透明部分铺白底。
- **整理页面**。从左边选页，按住 Ctrl 或 Shift 可多选。拖动排序，或使用前移、后移。点「插入…」按页码导入，可插在当前页前后、末尾或指定页之前。页码可写 1,3-5，重复页码只取一次，也可以留空导入全部。
- **调整 A4**。「自动」根据页面可见内容的宽高选用横向或纵向纸张。左转、右转改变内容方向。「纵向」「横向」只固定纸张方向。勾选「保留 PDF 原尺寸」后，所有 PDF 使用原可见页尺寸，图片仍用 A4。「边距」可选 0、5、10 或自定义 0–60 毫米。
- **裁剪页面**。选中一张图片或一页 PDF，点击「裁剪」。窗口按当前旋转方向显示完整内容，已裁剪的地方会保留选框。拖动四角或使用比例预设，应用后可撤销。恢复完整页面不会取消旋转。开启「保留 PDF 原尺寸」后，PDF 采用裁剪后的可见尺寸。PDF 裁剪只改变可见区域，隐藏内容仍可能被提取。
- **查看与导出**。双击页面可收起或恢复工具栏及侧栏。用滚轮和 Ctrl 缩放，拖动放大的页面平移。点「导出 PDF」选择全部、所选页面或指定页码。建议保存到新文件并核对。通过右上角「…」切换外观、新建文档、提取页面或检查环境。
- **只压缩 PDF**。空白窗口点「压缩 PDF」选择文件，会保留 PDF 原页尺寸。已经打开文档时，此按钮压缩当前整理结果，请先检查页面方向和尺寸。

## 压缩如何选择

| 选项 | 用途 |
| --- | --- |
| 原始清晰度 | 保留图片分辨率，重组 PDF 结构。输出体积可能增加。 |
| 办公质量 | 约 150 DPI，JPEG 质量 80%，适合普通扫描文档。 |
| 小文件 | 约 80 DPI，JPEG 质量 50%，小字和细线可能变模糊。 |
| 自定义 | 50–600 DPI，图像质量 10–100%。 |
| 目标大小 | 输入 MB，逐级尝试压缩。若未达标，保留尝试中最小的结果并提示。 |

PDF 文字和矢量图形以原生内容嵌入，不将整页转成图片。仅尝试重采样可识别的 8 位 DeviceGray、DeviceRGB、CalRGB 嵌图，只有新图更小才替换。保留 ICCBased RGB、CMYK、带蒙版、特殊解码及行内图片，避免破坏颜色或透明度。内嵌图片按所选页上的实际显示尺寸估算分辨率，同一图片多处使用时按最大放置尺寸处理。无法可靠分析的 PDF 会保留内部图片。纯文字、已压缩的文件可能几乎不再缩小。压缩后请核对文字、颜色和印章。

## 快捷键

| 操作 | 快捷键 |
| --- | --- |
| 添加、粘贴、新建、导出 | Ctrl+O、Ctrl+V、Ctrl+N、Ctrl+S |
| 全选、复制页面、删除 | Ctrl+A、Ctrl+D、Delete |
| 向左、向右旋转 90° | Ctrl+L、Ctrl+R |
| 前移、后移 | Alt+↑、Alt+↓ |
| 撤销、重做 | Ctrl+Z、Ctrl+Y 或 Ctrl+Shift+Z |
| 首页、末页、上下翻页 | Home、End、Page Up、Page Down |
| 适合窗口、100%、放大缩小 | Ctrl+0、Ctrl+1、Ctrl+加号或减号 |
| 取消任务或退出专注预览 | Esc |

## 文件与隐私

- 文档会加载到内存。支持多页文档，实际容量取决于内存、文档复杂度和图片分辨率。单张导入图片限制在一亿像素以内。预览复用当前页面，滚动列表只加载可见区域附近的缩略图，缓存最多 48 张。超大文件建议分批处理。撤销历史最多 50 步，关闭窗口后不保留。
- 输出在目标目录中使用临时文件，校验页数和尺寸后再保存。取消时保留原目标文件，复杂页面可能需要等当前步骤完成。请给压缩任务预留足够空间。进程异常终止后，检查目录内是否有残留的 .paperdesk-*.tmp。
- 受保护的 PDF 需要有修改权限的密码。**导出文件没有密码保护**。软件重建文档，数字签名、书签、链接、交互表单等不会保留。可用的表单和部分批注会尝试转成可见内容。签章、复杂表单和批注务必逐页核对并保留原件。
- 页面裁切和删除不具备安全涂黑或脱敏功能。请勿将它们用于销毁敏感信息。

## 自检与源码构建

在解压后的程序目录打开 PowerShell，以下命令仅使用本机程序和合成测试文件。自检会在指定目录创建或替换同名样例，务必使用单独的空目录。

~~~powershell
Start-Process .\PaperDesk.Native.exe -ArgumentList '--diagnose','diagnosis.txt' -Wait
Get-Content .\diagnosis.txt -Encoding UTF8
Start-Process .\PaperDesk.Native.exe -ArgumentList '--self-check','native-check' -WindowStyle Hidden -Wait
Get-Content .\native-check\report.txt -Encoding UTF8
~~~

源码包在 Windows x64、.NET Framework 4.6.2+ 和 PowerShell 5.1+ 环境构建。在源码根目录执行下方命令。首次构建需访问 NuGet 和 PyPI 下载锁定版本的依赖，脚本在展开前校验 SHA-256。以后可复用 deps 中的原始 ZIP，在离线机器上复现构建步骤。

~~~powershell
.\build.ps1 -Check -Package
~~~

程序输出到 out\PaperDesk-Native，自检结果和测试截图在 test-output，便携包、源码包和 SHA256SUMS.txt 位于 artifacts。省略 -Package 只编译和检查，省略 -Check 则跳过自检。源码位于 src，测试入口位于 tests\SelfCheck.cs。构建依赖均在 build.ps1 声明，不要求额外安装 Python 或 Visual Studio。

本项目按 GNU AGPL v3 开源，详见 [LICENSE](LICENSE) 和 [NOTICE.md](NOTICE.md)。验证范围见 [VALIDATION.md](VALIDATION.md)。
