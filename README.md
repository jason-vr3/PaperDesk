<p align="center">
  <img src="v4-web/icon-192.png" width="76" height="76" alt="轻页图标">
</p>
<h1 align="center">轻页 PaperDesk</h1>
<p align="center"><strong>把截图、照片和 PDF 整理成一份可以直接打印或发送的文件。</strong></p>
<p align="center">Windows · Web · 本地处理</p>
<p align="center">
  <a href="https://github.com/jason-vr3/PaperDesk/releases/tag/2026.12.27-2">全部下载</a> ·
  <a href="v4-web/DEPLOY.md">部署指南</a> ·
  <a href="CHANGELOG.md">更新</a> ·
  <a href="https://github.com/jason-vr3/PaperDesk/issues">反馈</a>
</p>

## 选哪个版本？

**日常 Windows 办公推荐 v3**。点版本名查看截图，点右侧链接下载。

| 版本与用途 | 下载 |
| --- | --- |
| **[v2 桌面版](#desktop)** · v2.0-beta.4<br>Windows x64<br>裁剪 PDF 和图片，预览压缩效果，支持 WebP | [免安装][desktop]<br>41.8&nbsp;MB |
| **[v3 原生版](#native)** · v3.0-beta.3<br>Windows x64<br>轻量离线办公，可裁剪 PDF 和图片，无需 Qt | [免安装][native]<br>7.6&nbsp;MB |
| **[v4 网页版](#web)** · v4.0-beta.3<br>电脑与手机<br>适合自建网站，可公开分享或设置访问密码 | [公开站][public]<br>[部署包][deploy] |

Windows 版请**完整解压**后运行，保留同目录的文件。Web 版请查看[部署步骤](v4-web/DEPLOY.md)。三个版本均为 Beta。

## 三个版本都能做什么？

**复制旋转或裁剪过的页面**　选中一页或多页，按 Ctrl+C，点选目标页，再按 Ctrl+V。副本会插入目标页之后，保留复制时的旋转、裁剪、A4 方向和边距。可以连续粘贴，每份副本都能单独编辑。

想直接在原页后创建副本，点工具栏「复制」或按 Ctrl+D。复制的页面只能在当前窗口或标签页内粘贴，新建文档后失效。详见[更新记录](CHANGELOG.md)和[实测记录](VALIDATION.md)。

- **把图片和 PDF 合在一起**　粘贴截图或导入文件，一张图片一页。可以按页码插入另一份 PDF 的部分页面。
- **调整顺序和方向**　移动、复制、删除、提取选中页，左右旋转 90°。默认按内容自动选用横向或纵向 A4，也能单独固定纸张方向，或保留 PDF 原尺寸。
- **压缩和导出**　默认无损导出。需要压缩时，日常打印可选「办公质量」（约 150 DPI、质量 80），发小附件可选「小文件」（约 80 DPI、质量 50）。也可指定目标体积。扫描件通常更有压缩空间，已优化的文件可能无法达到目标。导出后请检查小字和印章。

<a id="desktop"></a>
## v2 · Desktop 桌面版

**v2.0-beta.4**　适合处理扫描件、截图和版式混合的文档。可以裁去 PDF 白边、调整边距，再翻页检查压缩效果。工具栏随窗口宽度收起部分文字，适合小屏和高缩放显示器。

[下载 Windows x64][desktop] · [使用说明与源码](v2-desktop/) · [首页](v2-desktop/assets/start.png) · [深色界面](docs/screenshots/desktop-dark.png)

![Desktop 在紧凑工具栏下预览 31 页横纵混排的示例月报](v2-desktop/assets/screenshot.png)

运行 `PaperDesk-Desktop.exe`。如果提示 QtCore 或 DLL 加载失败，先确认完整解压，再运行随附的 `PaperDesk-Diagnostics.exe` 检查环境，也可以试用 v3。

<a id="native"></a>
## v3 · Native 原生版

**v3.0-beta.3**　适合在 Windows 上快速整理附件、粘贴截图和压缩 PDF。支持 PDF 和图片裁剪，双击预览可以收起工具栏及侧栏。使用 Windows 自带的 WPF，无需 Python、Qt 或 WebView2。

[下载 Windows x64][native] · [使用说明与源码](v3-native/) · [首页](docs/screenshots/native-home.png) · [深色界面](docs/screenshots/native-dark.png)

![Native 浅色界面中将季度报告与附件图片合并为四页](docs/screenshots/native.png)

运行 `PaperDesk.Native.exe`。需要带图形桌面的 Windows x64 和 .NET Framework 4.6.2 或更高版本。两个 Windows 版本均未做代码签名。Windows Server 2016 桌面环境仍需在目标机器上验证。

<a id="web"></a>
## v4 · Web 网页版

**v4.0-beta.3**　部署后用浏览器打开，点「用示例体验」即可试用。手机上可以选照片、双指缩放和调整页序。文档处理在浏览器中完成，服务器只需提供网页资源和可选的访问认证。

[公开站 ZIP · 10 MB][public] · [完整部署套件 · 25 MB][deploy] · [部署指南](v4-web/DEPLOY.md) · [使用说明与源码](v4-web/) · [电脑首页](docs/screenshots/web-home.png)

![网页版在电脑浏览器中预览项目进度简报](docs/screenshots/web.png)

<p align="center">
  <img src="docs/screenshots/web-mobile-home.png" width="36%" alt="手机首页左上角显示版本号与示例 IP，可选文件或拍照">
  &nbsp;&nbsp;
  <img src="docs/screenshots/web-mobile.png" width="36%" alt="手机编辑页，底部为横向缩略图栏">
</p>

| 使用方式 | 如何开始 |
| --- | --- |
| Cloudflare Pages 公开站 | 在直接上传项目中新建生产部署，上传[公开站 ZIP][public]。保存当前文件后关闭旧标签页，重新打开并在首页左上角核对版本。 |
| VPS、Nginx、Docker、NAS 或 Cloudflare Workers | 下载[部署套件][deploy]，按[指南](v4-web/DEPLOY.md)选择公开站或密码站。密码站需另配服务端认证，单独上传 `private-dist/` 不会限制访问。 |
| 先在本机体验 | 在 Windows 上解压[部署套件][deploy]，双击 `Launch-Web.cmd`。需要 Node.js 22.14+ 或 Python 3 启动器。 |

## 文件与隐私

轻页不主动上传文档或 PDF 密码。网页版会向部署方请求应用资源。首页通过本站的 Cloudflare 诊断接口显示访问 IP，使用 VPN 或代理时显示出口地址。应用不保存 IP，离线或无法获取时自动隐藏。请使用信任的站点，并在关闭或刷新网页前下载结果。

请保留原件。导出的 PDF 不继承原密码和数字签名，书签、附件、表单和链接可能发生变化。**裁剪仅改变可见区域，不能用于隐去敏感信息。** 软件不提供 OCR 或正文编辑。

## 源码与验证

[本次发布][release]提供三份独立源码和 [SHA-256 校验清单][checksums]。在 Windows PowerShell 里运行 `Get-FileHash .\文件名.zip -Algorithm SHA256`，将结果与清单中的同名条目比较。

| 项目与开发环境 | 源码与验证记录 |
| --- | --- |
| **[Desktop](v2-desktop/)**<br>Python · PyQt5 · PyMuPDF | [v2.0-beta.4 ZIP][source2]<br>[界面与缩放](v2-desktop/VALIDATION.md) |
| **[Native](v3-native/)**<br>C# · WPF · PDFium · iTextSharp | [v3.0-beta.3 ZIP][source3]<br>[原生窗口与导出](v3-native/VALIDATION.md) |
| **[Web](v4-web/)**<br>JavaScript · WebAssembly · MuPDF.js | [v4.0-beta.3 ZIP][source4]<br>[浏览器与部署](v4-web/VALIDATION.md) |

历史版本可下载 [2026.12.27 首次发布](https://github.com/jason-vr3/PaperDesk/releases/tag/2026.12.27)、[2026.12.18 三版合集](https://github.com/jason-vr3/PaperDesk/releases/tag/2026.12.18)、[v1.1](https://github.com/jason-vr3/PaperDesk/releases/tag/v1.1) 和 [v1.0](https://github.com/jason-vr3/PaperDesk/releases/tag/v1.0)。[v1 源码](v1-legacy/)已归档。

## 作者与开源

作者 [jason-vr3](https://github.com/jason-vr3) 负责需求、产品设计和使用验证。本项目由 OpenAI Codex [辅助开发和测试](AI_ASSISTANCE.md)。截图使用示例文档和示例 IP，手机画面取自浏览器模拟视口。

[GNU AGPL v3](LICENSE) · [各版本许可和第三方组件](THIRD_PARTY_NOTICES.md) · [参与贡献](CONTRIBUTING.md) · [行为准则](CODE_OF_CONDUCT.md) · [安全反馈](SECURITY.md)

[release]: https://github.com/jason-vr3/PaperDesk/releases/tag/2026.12.27-2
[desktop]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.27-2/PaperDesk-Desktop-v2.0-beta.4-Windows-x64.zip
[native]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.27-2/PaperDesk-Native-v3.0-beta.3-Windows-x64.zip
[public]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.27-2/PaperDesk-Web-v4.0-beta.3-public.zip
[deploy]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.27-2/PaperDesk-Web-v4.0-beta.3-deploy.zip
[source2]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.27-2/PaperDesk-Desktop-v2.0-beta.4-source.zip
[source3]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.27-2/PaperDesk-Native-v3.0-beta.3-source.zip
[source4]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.27-2/PaperDesk-Web-v4.0-beta.3-source.zip
[checksums]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.27-2/SHA256SUMS.txt
