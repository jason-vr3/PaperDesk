# PaperDesk Web 文档引擎

引擎把文件处理留在当前浏览器中。它只向同一站点读取 JavaScript 和 WebAssembly 等程序文件，导入的文件和密码存放在当前标签页内存中。引擎不发起文件上传，不写入本地数据库，不执行 PDF 文档脚本。预览、导出和压缩都能通过静态站点提供。

## 导入和导出

界面只需导入 `engine/index.js`。以下示例把加进来的图片放到最新一页，PDF 第一页旋转 90°。用户在界面点取消时调用 `controller.abort()`。

```js
import { addSource, renderPage, exportPDF, removeSource } from "./engine/index.js";

async function example(pdfFile, photoFile, controller, onProgress) {
  const { signal } = controller;
  const pdf = await addSource(pdfFile, "", signal);
  let photo;
  try {
    photo = await addSource(photoFile, "", signal);
    const preview = await renderPage(pdf.id, 0, 960);
    const file = await exportPDF([
      { sourceId: pdf.id, index: 0, rotation: 90, margin: 5, orientation: "auto" },
      { sourceId: photo.id, index: 0, orientation: "auto" }
    ], { preserve: false, quality: "office" }, onProgress, signal);
    return { preview, file };
  } finally {
    removeSource(pdf.id);
    if (photo) removeSource(photo.id);
  }
}
```

| 接口 | 行为 |
| --- | --- |
| `addSource(file, password = "", signal?)` | 异步返回 `{id, isImage, pages: [{width,height}]}`。PDF 用可见页面的点数，图片用像素。密码不正确或缺少修改权限时报 `error.code === "PASSWORD"`。有权限的用户可凭密码重新调用。 |
| `renderPage(id, index, maxSide = 1400)` | 异步返回指定原始可见页的 PNG Blob，不叠加用户编辑。页码从 0 开始。 |
| `renderBitmap(id, index, maxSide = 1400)` | 工作线程直接传递位图，若浏览器不支持则走 PNG 路径。调用者负责在绘制完成或缓存淘汰时调用 `close()`。 |
| `exportPDF(pages, options, onProgress?, signal?)` | 异步返回 PDF Blob，按给定列表排序。可混排、只传部分页或重复传同一页。进度回调收到 0 到 1 的数值和中文说明。取消时抛出 `AbortError`。 |
| `removeSource(id)` | 释放原文件引用。界面应在撤销和重做记录均不再使用它时调用。 |

单页对象的 `sourceId` 和 `index` 必填。可选的 `crop` 是相对于原始可见页的 `{x,y,w,h}`，坐标从左上角开始，四个值都在 0 到 1 之间。编辑器先按当前方向显示，应用时把选框逆变换回源坐标。导出按源坐标裁剪，再按 `rotation` 顺时针旋转 0、90、180 或 270 度。浏览器能读取的相机照片在此前已经应用 EXIF 方向。图片按一图一页排版，透明区域铺白底，动画和多帧图片只处理首帧。

默认纸张是 210 × 297 毫米的 A4。`orientation` 可设为 `auto`、`portrait` 或 `landscape`。自动方向取决于裁剪及旋转后内容的宽高，手动方向只改变纸张。`preserve: true` 时 PDF 按编辑后的原可见页面尺寸输出，忽略该页 A4 方向。图片始终使用 A4。内容在 `margin` 毫米边距内等比例居中。极小的原尺寸页面会限制最大边距。

## 压缩

| `quality` | 处理方式 |
| --- | --- |
| `lossless` | 默认选项。清理未使用对象、去重、压缩数据流。保留 PDF 原图，完整且无需 EXIF 校正的 JPEG 可直接嵌入。 |
| `office` | 对适合重编码的图片使用约 150 DPI 和 JPEG 质量 80。 |
| `small` | 约 80 DPI 和 JPEG 质量 50。 |
| `custom` | 读取 `dpi`、`jpeg`。引擎边界为 36 至 600 DPI 和质量 10 至 100，界面缩小范围方便日常使用。 |
| `target` | 传入 `targetBytes`。先尝试无损。超标后在 180/88、150/80、115/72、90/60、80/50、54/35 中二分试算，最多 4 轮（含无损）。没有可压图片时提前结束。优先保留已试算且满足目标的高清晰度档，达不到则保留试算中最小的有效结果。不同编码的大小不一定严格单调。界面需比较实际字节数。 |

引擎复用源页内容流、字体与矢量图形，压缩模式均保留原有文字层。内嵌图片按照所有引用中打印所需的最高分辨率处理，只在新图更小时替换。小图、1 位黑白图、蒙版、专色和部分特殊色彩空间会跳过。纯文字文件、已充分压缩的 PDF 或很小的文件可能略有增大。无损模式不会额外做有损压缩，但裁剪、铺白底、批注展平和页面重排等操作仍会改变文件内容。

**导出前请注意以下限制。**

- PDF 裁剪只限制可见区域，原有文字仍可能被提取。请勿将裁剪用于遮盖机密信息。
- 导出的是未加密的新文件。可见批注和表单会尽量转为固定外观，不保留原数字签名、书签、附件、交互链接或可编辑控件。应保留原件。
- 不提供 OCR。只有原本含文字层且字体映射有效的 PDF 才能继续检索文字。
- 浏览器的图片解码器和画布能力因设备而异。超大图像或文档超出内存时，请分批导出。大幅降采样会影响扫描页小字清晰度。

## 部署和维护

`engine/manifest.json` 列出运行时所需的六个文件，路径以网页根目录为基准。构建脚本另行复制许可证。请通过 HTTP 或 HTTPS 提供文件。JS 模块应返回 JavaScript 类型，WASM 应返回 `application/wasm`。网页和 Worker 的内容安全策略须允许同源脚本、同源 Worker、同源资源请求以及 `'wasm-unsafe-eval'`。直接双击本地 HTML 无法正常加载该模块。

界面的预览和缩略图共享位图缓存，桌面布局上限 36 MiB，手机布局 16 MiB，超预算的单张只绘制不缓存。滑出预加载区域的缩略图清空像素，显示尺寸和清晰度保持不变。预览 Worker 按最近使用顺序保留最多三份 PDF。源文件合计超过 64 MiB 时优先释放旧文档，单份较大的文档仍可打开。这是缓存预算，实际占用还包括解码像素和工作内存。导出使用独立 Worker，完成或取消时终止。这样即使压缩期间原生代码正在运行，网页仍能响应取消。

使用 [MuPDF.js 1.28.6 的 npm 发行包](https://registry.npmjs.org/mupdf/-/mupdf-1.28.6.tgz)，版权所有 © 2004–2026 Artifex Software, Inc.，采用 [AGPL-3.0-or-later](engine/vendor/LICENSE)。[对应上游源码](https://github.com/ArtifexSoftware/mupdf/tree/da5f5eb890d7b3fb76903160b5f7f48ba1301492) 的提交与 npm 的 `gitHead`、Git 标签 `1.28.6` 一致。上游 WASM 源码和构建脚本在 `platform/wasm` 下。源代码包在 `engine/vendor/` 保留原始 LICENSE、README.md、package.json 和以下三个未经改动的 dist 文件。

| 文件 | SHA-256 |
| --- | --- |
| `mupdf.js` | `5d237eadcb9640584e0050f6f958e547887b7a54d80a04043e12be9420931076` |
| `mupdf-wasm.js` | `44048fd1374dc17677947d8434338d0620f9e2581ab5f371904a931388dc531b` |
| `mupdf-wasm.wasm` | `931bc5fd7bda904582289e4f1428d0c89d95a90d2bba0be99a773cdbb446e027` |

## 可复现的验证

在 `v4-web` 目录运行。Node.js 和 Playwright 仅用于开发测试。可以用 `PLAYWRIGHT_PATH` 指定已有的 Playwright 模块目录，用 `CHROME_PATH` 指定 Chrome 或 Edge 可执行文件。

```sh
npm install --no-save --package-lock=false playwright@1.62.1
npx playwright install chromium
node engine/tests/verify.mjs
```

测试只监听随机回环端口，使用内存生成的合成文件，拦截外部访问。浏览器测试通过后可再使用独立解析器验证实际输出，并生成供人工检查的预览图。

```sh
python -m pip install pypdf==7.4.2 pymupdf==1.26.7 Pillow==13.0.0
python engine/tests/check_output.py
```

本次在 Windows 上以 Node.js 24.24.0、Playwright 1.62.1 分别运行 Chrome 159.0.8154.113 和 Edge 159.0.4402.78。两次都通过 89 项检查，外部请求计数均为零。覆盖密码及权限、中文与英文检索、批注外观、图片 EXIF、旋转裁剪后颜色位置、A4 和原尺寸、空白页、边距、混排、同一素材多次引用、120 页文档、取消导入和导出、重新预览、各档压缩及目标无法达到时的有效输出。另用 pypdf 严格解析，PyMuPDF 渲染 13 页并检查 `engine/tests/output/review.png`。没有在实体手机上验证此脚本。

两页合成扫描样本重复引用一张带噪声的彩色 JPEG，并含独立可检索文字。以下结果只说明该样本的表现。

| 模式 | 字节数 |
| --- | ---: |
| 源文件 | 2,010,759 |
| 无损优化并旋转第二页 | 2,011,306 |
| 办公质量 | 170,223 |
| 小文件 | 13,393 |
| 自定义 72 DPI、质量 35 | 7,618 |
| 目标 200,000 字节 | 170,223 |
