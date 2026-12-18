<p align="center">
  <img src="v4-web/icon-192.png" width="76" height="76" alt="轻页图标">
</p>
<h1 align="center">轻页 PaperDesk</h1>
<p align="center"><strong>把截图、照片和 PDF 整理成一份可以直接打印或发送的文件。</strong></p>
<p align="center">Windows 免安装 · 电脑与手机浏览器 · 文档在本机处理</p>
<p align="center">
  <a href="https://github.com/jason-vr3/PaperDesk/releases/tag/2026.12.18">全部下载</a> ·
  <a href="v4-web/DEPLOY.md">Web 部署指南</a> ·
  <a href="CHANGELOG.md">更新记录</a> ·
  <a href="https://github.com/jason-vr3/PaperDesk/issues">反馈问题</a>
</p>

## 选哪个版本？

三个版本可以独立使用。**日常 Windows 办公先选 v3**，需要裁剪 PDF 页面或处理 WebP 图片时选 v2，想用手机或给团队搭建网站时选 v4。

| 版本 | 适合的场景 | 直接下载 |
| --- | --- | --- |
| [v2 桌面版](#desktop) | Windows x64，裁剪 PDF 和图片，预览压缩结果 | [免安装包 · 41.7 MB][desktop] |
| [v3 原生版](#native) | Windows x64，轻量离线办公，无需 Qt | [免安装包 · 7.6 MB][native] |
| [v4 网页版](#web) | 手机、平板、电脑，公开分享或密码访问 | [公开站 · 10 MB][public] / [部署套件 · 25 MB][deploy] |

Windows 用户请**完整解压**后运行，保留同目录的文件。Web 用户可直接查看[部署步骤](v4-web/DEPLOY.md)。本次发布保留各版本的 Beta 标识，文件大小按十进制取近似值。

## 三个版本都能做什么？

- **把图片和 PDF 合在一起**　粘贴截图或导入文件，一张图片一页。可以按页码插入另一份 PDF 的部分页面。
- **调整顺序和方向**　移动、复制、删除、提取选中页，左右旋转 90°。默认按内容自动选用横向或纵向 A4，也能单独固定纸张方向，或保留 PDF 原尺寸。
- **压缩和导出**　按清晰度或目标体积尝试压缩。扫描件通常更有压缩空间，已优化的文件可能无法达到目标。导出后请检查小字和印章。

<a id="desktop"></a>
## v2 · Desktop 桌面版

**v2.0-beta.2**　适合处理扫描件、截图和版式混合的文档。可以裁去 PDF 白边、调整边距，再翻页检查压缩效果。工具栏随窗口宽度收起部分文字，适合小屏和高缩放显示器。

[下载 Windows x64][desktop] · [使用说明与源码](v2-desktop/) · [深色界面](docs/screenshots/desktop-dark.png)

![Desktop 在紧凑工具栏下预览 31 页横纵混排的示例月报](v2-desktop/assets/screenshot.png)

运行 `PaperDesk-Desktop.exe`。如果提示 QtCore 或 DLL 加载失败，先确认完整解压，再运行随附的 `PaperDesk-Diagnostics.exe` 检查环境，也可以试用 v3。

<a id="native"></a>
## v3 · Native 原生版

**v3.0-beta**　适合在 Windows 上快速整理附件、粘贴截图和压缩 PDF。支持图片裁剪，双击预览可以收起工具栏及侧栏。使用 Windows 自带的 WPF，无需 Python、Qt 或 WebView2。

[下载 Windows x64][native] · [使用说明与源码](v3-native/) · [深色界面](docs/screenshots/native-dark.png)

![Native 浅色界面中将季度报告与附件图片合并为四页](docs/screenshots/native.png)

运行 `PaperDesk.Native.exe`。需要带图形桌面的 Windows x64 和 .NET Framework 4.6.2 或更高版本。两个 Windows 版本均未做代码签名。Windows Server 2016 桌面环境仍需在目标机器上验证。

<a id="web"></a>
## v4 · Web 网页版

**v4.0-beta**　部署后用浏览器打开，点「用示例体验」即可试用。手机上可以选照片、双指缩放和调整页序。文档处理在浏览器中完成，服务器只需提供网页资源和可选的访问认证。

[公开站 ZIP][public] · [完整部署套件][deploy] · [部署指南](v4-web/DEPLOY.md) · [使用说明与源码](v4-web/)

![网页版在电脑浏览器中预览项目进度简报](docs/screenshots/web.png)

<p align="center">
  <img src="docs/screenshots/web-mobile-home.png" width="36%" alt="手机首页，可选文件或拍照">
  &nbsp;&nbsp;
  <img src="docs/screenshots/web-mobile.png" width="36%" alt="手机编辑页，底部为横向缩略图栏">
</p>

| 使用方式 | 如何开始 |
| --- | --- |
| Cloudflare Pages 公开站 | 直接上传[公开站 ZIP][public]。首次在线加载并缓存完成后可离线使用。 |
| VPS、Nginx、Docker、NAS 或 Cloudflare Workers | 下载[部署套件][deploy]，按[指南](v4-web/DEPLOY.md)选择公开站或密码站。密码站需另配服务端认证，单独上传 `private-dist/` 不会限制访问。 |
| 先在本机体验 | 在 Windows 上解压[部署套件][deploy]，双击 `Launch-Web.cmd`。需要 Node.js 22.14+ 或 Python 3 启动器。 |

## 文件与隐私

轻页不主动上传文档或 PDF 密码。网页版会向部署方请求应用资源，请使用信任的站点，并在关闭或刷新网页前下载结果。

请保留原件。导出的 PDF 不继承原密码和数字签名，书签、附件、表单和链接可能发生变化。**裁剪仅改变可见区域，不能用于隐去敏感信息。** 软件不提供 OCR 或正文编辑。

## 源码与验证

[本次发布][release]提供三份独立源码和 [SHA-256 校验清单][checksums]。在 Windows PowerShell 里运行 `Get-FileHash .\文件名.zip -Algorithm SHA256`，将结果与清单中的同名条目比较。

| 项目 | 开发环境 | 对应源码 | 验证记录 |
| --- | --- | --- | --- |
| [Desktop](v2-desktop/) | Python · PyQt5 · PyMuPDF | [v2.0-beta.2 ZIP][source2] | [界面与缩放](v2-desktop/VALIDATION.md) |
| [Native](v3-native/) | C# · WPF · PDFium · iTextSharp | [v3.0-beta ZIP][source3] | [原生窗口与导出](v3-native/VALIDATION.md) |
| [Web](v4-web/) | JavaScript · WebAssembly · MuPDF.js | [v4.0-beta ZIP][source4] | [浏览器与部署](v4-web/VALIDATION.md) |

旧版仍可下载 [v1.1](https://github.com/jason-vr3/PaperDesk/releases/tag/v1.1) 和 [v1.0](https://github.com/jason-vr3/PaperDesk/releases/tag/v1.0)。[v1 源码](v1-legacy/)已归档。

## 作者与开源

作者 [jason-vr3](https://github.com/jason-vr3) 负责需求、产品设计和使用验证。本项目由 OpenAI Codex [辅助开发和测试](AI_ASSISTANCE.md)。截图均来自示例文档，手机画面取自浏览器模拟视口。

[GNU AGPL v3](LICENSE) · [各版本许可和第三方组件](THIRD_PARTY_NOTICES.md) · [参与贡献](CONTRIBUTING.md) · [行为准则](CODE_OF_CONDUCT.md) · [安全反馈](SECURITY.md)

[release]: https://github.com/jason-vr3/PaperDesk/releases/tag/2026.12.18
[desktop]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.18/PaperDesk-Desktop-v2.0-beta.2-Windows-x64.zip
[native]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.18/PaperDesk-Native-v3.0-beta-Windows-x64.zip
[public]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.18/PaperDesk-Web-v4.0-beta-public.zip
[deploy]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.18/PaperDesk-Web-v4.0-beta-deploy.zip
[source2]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.18/PaperDesk-Desktop-v2.0-beta.2-source.zip
[source3]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.18/PaperDesk-Native-v3.0-beta-source.zip
[source4]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.18/PaperDesk-Web-v4.0-beta-source.zip
[checksums]: https://github.com/jason-vr3/PaperDesk/releases/download/2026.12.18/SHA256SUMS.txt
