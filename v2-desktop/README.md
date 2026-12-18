# 轻页 PaperDesk Desktop v2.0-beta.2

作者 [jason-vr3](https://github.com/jason-vr3) · Windows x64 免安装版 · [AI 辅助开发说明](AI_ASSISTANCE.md)

面向办公文档的本地 PDF 工具。整页预览、拖放排序、粘贴截图、合并与压缩都在电脑上完成。无需注册、联网或安装 Python。

![31 页混合文档的实际窗口](assets/screenshot.png)

## 这次的界面更新

- Windows 125%、150% 和 175% 等缩放直接跟随系统。原先按整数倍保存的窗口尺寸会在首次启动新版时重新适配，主题偏好继续沿用。
- 文件操作位于右上角。撤销、重做、旋转、裁剪、复制、删除、A4 方向和边距合并成一排。缩窄窗口或拉宽左边栏后，部分按钮会以图标显示，鼠标停留可看功能与快捷键。
- 左侧列出页码、文件名、纸张和原页信息。底部可插入指定页。工作区下方可直接「提取所选」。边距数值会显示在状态栏，点击「边距」可查看当前值或更改。
- 导出时，选择「指定页码」「自定义图片质量」或「按目标体积压缩」后才显示对应输入框。预览使用屏幕像素密度，保存的 PDF 纸张尺寸独立于显示缩放。

## 开始

1. 将 `PaperDesk-Desktop-v2.0-beta.2-Windows-x64.zip` 完整解压到新目录。请保留 `_internal` 文件夹，避免与旧版混用。
2. 打开 `PaperDesk-Desktop.exe`。拖入 PDF 和图片，或按 Ctrl+V 粘贴截图。每张图片占一页，默认追加到末尾。可选 JPG、PNG、WebP、BMP、TIFF，多帧图片仅读第一帧。
3. 选中缩略图并拖动即可排序。按住 Ctrl 或 Shift 可多选，右键可在当前页之前或之后插入文件。选择「按页码插入 PDF」可指定页码和插入位置，例如 `1,3-5`。
4. 点击「导出 PDF」。确认范围与质量，生成后可翻页检查大小和清晰度，再选择另存路径。建议保留原件。

## 页面与纸张

- **A4 默认自动定向**。宽图排横纸，竖图排竖纸，旋转或裁剪会重新判断。点「纵向」「横向」锁定所选页的纸张。左转与右转改变的是内容方向。四边可留白 0、5、10 mm，或者自定 0–50 mm。
- 勾选「保留 PDF 原尺寸」（窄窗口显示「原尺寸」），原 PDF 沿用自身页宽高，图片仍用 A4。对 PDF 执行裁剪后，原尺寸以裁剪得到的可见范围计算。调整页边距和 A4 方向仅作用于使用 A4 的页面。
- 「裁剪」采用原始方向。拖四角改变范围，拖选区移动，可恢复，导出时再应用旋转。**裁剪只改变可见区域，无法安全删除敏感信息**。
- 支持最多 50 步撤销。单击右上角「…」可新建文档、切换跟随系统 / 浅色 / 深色，或查看快捷键与作者。

## 压缩与提取

打开应用后可直接选择「压缩 PDF」。有文件时该按钮处理当前文档。默认办公质量并保留原 PDF 尺寸，取消导出对话框中的保留选项即可按 A4 输出。「导出 PDF」默认无损优化，沿用工作区的尺寸设置。「提取所选」仅导出选中的页面。

| 质量 | 使用场景 |
| --- | --- |
| 无损优化 | 清理重复对象，图片不额外降采样。原 PDF 中表单等交互内容仍会变化。 |
| 办公质量 | 150 DPI，质量 85，适合常见扫描图。 |
| 小文件 | 100 DPI，质量 70，适合屏幕阅读。 |
| 自定义 | 可设置 60–600 DPI 和 25–100 的图片质量。 |
| 目标体积 | 从同一份无损结果尝试不同参数。优先保留较高清晰度，无法达到时展示最小候选。 |

一般文字与矢量图保持原有形态。程序不做 OCR。已优化的文档、仅含文字或黑白扫描件有时无法继续缩小。结果页区分原始文件总大小和按当前页码、尺寸重新生成的无损大小。体积按十进制 MB 计算。保存前请检查印章、小字和细线。

| 快捷键 | 操作 |
| --- | --- |
| Ctrl+O / Ctrl+V | 追加文件 / 粘贴截图或文件 |
| Ctrl+A / Ctrl+D / Delete | 全选 / 复制选中页 / 删除 |
| Ctrl+L / Ctrl+R | 左转 / 右转 90° |
| Alt+↑ / Alt+↓ | 移动页面 |
| Ctrl+Z / Ctrl+Y | 撤销 / 重做 |
| Page Up / Page Down / Ctrl+G | 上一页 / 下一页 / 跳页 |
| Ctrl+滚轮 / 双击 / 拖动预览 | 缩放 / 适合整页与宽度切换 / 平移 |
| Ctrl+S / Ctrl+Shift+S / Ctrl+N | 导出 / 提取选中页 / 新建 |

## 隐私与限制

- 本地进程处理文件。程序仅记住主题和窗口大小，不保存文件历史，不自动上传文档。生成结果后，另存会在目标文件夹短暂写入临时文件，然后替换目标。
- 含表单或批注的 PDF 尽量保留可见外观。重新组合会影响可编辑字段、书签、链接、数字签名、附件和文档结构。请勿用导出件替代签章原件。受保护的文档需提供合法密码与修改权限，导出件不继承密码。
- 多页文件按可见范围安排缩略图。读取和生成 PDF 使用独立进程，进度窗口支持取消。高分辨率图片、大文件或频繁操作仍需要较多内存。新建文档会清除历史并释放当前文档。
- 使用带图形桌面的 64 位 Windows。已验证 Windows 10 22H2。Windows Server 2016 1607 是兼容目标，**尚未在该系统实机确认**。未测试 Server Core、32 位或无桌面环境。此测试版使用旧版 Qt，请优先处理可信文件。应用未经代码签名。

## 启动异常

请先将整个压缩包重新解压到空目录。出现 QtCore 或 DLL 报错时，打开同目录的 `PaperDesk-Diagnostics.exe`，可离线查看和保存系统版本、DLL 相对路径和版本。此助手依赖 Windows 的 .NET Framework 4.x，独立于 Python、Qt。主程序能启动时也可在 PowerShell 中执行以下命令，诊断只在本地保存。

```powershell
.\PaperDesk-Desktop.exe --diagnose "$PWD\diagnose.json"
```

[验证范围和兼容性记录](VALIDATION.md)列出了已做的检查。不要从第三方 DLL 下载站替换系统文件。

## 从源码运行与构建

建议使用 Windows x64、CPython 3.12.10 x64。解压与此版本对应的 `PaperDesk-Desktop-v2.0-beta.2-source.zip`，在 `v2-desktop` 目录打开 PowerShell。开发运行只需下列命令。

```powershell
python -m venv .venv
.\.venv\Scripts\python.exe -m pip install -r requirements.txt
.\.venv\Scripts\python.exe main.py
```

打包需 .NET Framework 4.x 自带的 64 位 C# 编译器。运行 `.\build.ps1` 安装固定版本的构建依赖，执行测试，生成可携目录、两个 ZIP 和 SHA-256 清单，并在新目录解压后自检。首次安装依赖需要网络。也可逐步运行。

```powershell
.\.venv\Scripts\python.exe -m pip install -r requirements-build.txt
.\.venv\Scripts\python.exe -m unittest discover -v
.\.venv\Scripts\python.exe scripts/build.py
.\.venv\Scripts\python.exe scripts/verify.py
```

`dist/PaperDesk-Desktop` 可直接运行，`release` 是分发目录。自检仅使用合成文档与 Qt 离屏剪贴板，报告保存在 `tmp/verified`。构建流程固定了主要工具依赖，文件时间戳等可能导致每次构建的哈希不同。

## 项目结构与许可

`paperdesk/app.py` 管理窗口，`dialogs.py` 管理交互，`core.py` 负责页面与 PDF，`jobs.py` 负责进程任务与写入，`style.py` 提供样式和自绘图标。测试位于 `tests`，可携版自检位于 `paperdesk/selfcheck.py`。视觉参考 [Liquid Glass](https://liquidglass.onemorethink.dev/docs)，界面使用 Qt 自绘圆角、渐变和矢量线条。

本项目源代码按 [AGPL-3.0-or-later](LICENSE) 提供，第三方组件遵循[各自许可](THIRD_PARTY_NOTICES.md)。
