# 开源声明

Copyright © 2026 jason-vr3。轻页 PaperDesk Native v3.0-beta.3 使用 GNU Affero General Public License version 3，按现状提供，无任何担保。代码、界面和测试由 OpenAI Codex 辅助完成。应用图标沿用 PaperDesk 项目。

## 随包组件

- [iTextSharp 5.5.13.7](https://www.nuget.org/packages/iTextSharp/5.5.13.7)，用于 PDF 导入和输出。© iText Group NV。GNU AGPL v3 及随库附加条款，见 licenses/iText。应用保留 iText 生成的 PDF Producer 信息。iText 5 是旧版维护分支，后续发布应继续评估更新和替代方案。
- [BouncyCastle.Cryptography 2.7.0](https://www.nuget.org/packages/BouncyCastle.Cryptography/2.7.0)，iTextSharp 读取受保护文档的依赖，许可及版权见 licenses/BouncyCastle。
- [PDFium](https://pdfium.googlesource.com/pdfium/) 159.0.8149.0，PDF 预览引擎。Windows x64 二进制取自 [pypdfium2 5.15.2](https://pypi.org/project/pypdfium2/5.15.2/)，只使用 pdfium.dll，不包含 Python 运行时。组件版权、许可证和版本信息见 licenses/PDFium。

可执行包随附上述许可文本。源码包的构建脚本会下载各组件并展开许可文本。再分发时请保留本声明、许可证和相应源代码获取方式，项目源码包为同版本的 PaperDesk-Native-v3.0-beta.3-source.zip。
