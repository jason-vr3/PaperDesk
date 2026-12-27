// SPDX-License-Identifier: AGPL-3.0-or-later
// No browser storage, remote fonts, telemetry, document uploads or PDF scripting.
import * as mu from "./vendor/mupdf.js";

const POINT = 72 / 25.4;
const A4 = [210 * POINT, 297 * POINT];
const openPdfs = new Map();
const RGB = mu.ColorSpace.DeviceRGB;
const clamp = (x, lo, hi) => Math.max(lo, Math.min(hi, x));
const pdfNumber = value => String(Number(value.toFixed(7)));
const matrixString = m => m.map(pdfNumber).join(" ");
const isPDF = file => file.type === "application/pdf" || /\.pdf$/i.test(file.name || "");
const errorWith = (code, message) => Object.assign(new Error(message), { code });

function validSize(width, height) {
  if (![width, height].every(n => Number.isFinite(n) && n > 0))
    throw new Error("原文件中有无效的页面尺寸。");
  return { width, height };
}

async function openSource(source) {
  const bytes = new mu.Buffer(await source.file.arrayBuffer());
  let doc;
  try {
    doc = new mu.PDFDocument(bytes);
    const protectedDocument = doc.needsPassword();
    const auth = protectedDocument || source.password ? doc.authenticatePassword(source.password || "") : 0;
    if (protectedDocument && !auth) throw errorWith("PASSWORD", "请输入正确的 PDF 密码。");
    if (!doc.hasPermission("edit") && !(auth & 4))
      throw errorWith("PASSWORD", "此文件限制修改，请输入有修改权限的密码。");
    if (!doc.countPages()) throw new Error("PDF 中没有可导入的页面。");
    return doc;
  } catch (error) {
    doc?.destroy();
    if (error.code || /PDF 中/.test(error.message)) throw error;
    throw new Error("无法打开 PDF，请确认文件完整且没有损坏。");
  } finally {
    bytes.destroy();
  }
}

export function release(id) {
  const entry = openPdfs.get(id);
  if (!entry) return;
  openPdfs.delete(id);
  entry.doc.destroy();
  mu.shrinkStore(35);
}

async function previewDocument(source) {
  const entry = openPdfs.get(source.id);
  if (entry) {
    openPdfs.delete(source.id);
    openPdfs.set(source.id, entry);
    return entry.doc;
  }
  let bytes = source.file.size;
  for (const previous of openPdfs.values()) bytes += previous.bytes;
  while (openPdfs.size && (openPdfs.size >= 3 || bytes > 64 * 1024 * 1024)) {
    const first = openPdfs.keys().next().value;
    bytes -= openPdfs.get(first).bytes;
    release(first);
  }
  const doc = await openSource(source);
  openPdfs.set(source.id, { doc, bytes: source.file.size });
  return doc;
}

// Images may have an EXIF orientation. A browser image bitmap corrects all eight
// EXIF cases. Plain JPEGs are passed through when no crop/resampling is needed.
function jpegNeedsTransform(bytes) {
  const d = new DataView(bytes.buffer, bytes.byteOffset, bytes.byteLength);
  if (d.byteLength < 4 || d.getUint16(0) !== 0xffd8) return false;
  try {
    let ptr = 2;
    while (ptr + 4 < d.byteLength && bytes[ptr] === 0xff) {
      const marker = bytes[ptr + 1];
      if (marker === 0xda || marker === 0xd9) break;
      const len = d.getUint16(ptr + 2);
      if (len < 2) break;
      if (marker === 0xe1 && d.getUint32(ptr + 4) === 0x45786966) {
        const tiff = ptr + 10;
        const le = d.getUint16(tiff) === 0x4949;
        const dir = tiff + d.getUint32(tiff + 4, le);
        const count = d.getUint16(dir, le);
        for (let i = 0; i < count; i++) {
          const tag = dir + 2 + 12 * i;
          if (d.getUint16(tag, le) === 274) return d.getUint16(tag + 8, le) !== 1;
        }
      }
      ptr += 2 + len;
    }
  } catch { return true; }
  return false;
}

async function bitmapFor(file) {
  if (typeof createImageBitmap === "undefined" || typeof OffscreenCanvas === "undefined") return null;
  try { return await createImageBitmap(file, { imageOrientation: "from-image" }); }
  catch { return null; }
}

async function withImage(source, fn) {
  const buf = new mu.Buffer(await source.file.arrayBuffer());
  let image;
  try {
    image = new mu.Image(buf);
    return fn(image);
  } catch (error) {
    if (image) throw error;
    throw new Error("此浏览器无法解码该图片，请改用 JPEG 或 PNG。");
  } finally {
    image?.destroy();
    buf.destroy();
  }
}

export async function inspect(source) {
  if (!isPDF(source.file)) {
    const bitmap = await bitmapFor(source.file);
    try {
      const size = bitmap ? validSize(bitmap.width, bitmap.height)
        : await withImage(source, image => validSize(image.getWidth(), image.getHeight()));
      return { isImage: true, pages: [size] };
    } finally { bitmap?.close(); }
  }
  const doc = await previewDocument(source);
  const pages = [];
  try {
    const count = doc.countPages();
    for (let i = 0; i < count; i++) {
      const page = doc.loadPage(i);
      try {
        const [x, y, x1, y1] = page.getBounds();
        pages.push(validSize(x1 - x, y1 - y));
      } finally { page.destroy(); }
    }
    return { isImage: false, pages };
  } catch (error) {
    release(source.id);
    throw error;
  }
}

function drawImage(image, width, height, crop, space = RGB) {
  const pix = new mu.Pixmap(space, [0, 0, width, height], false);
  const dev = new mu.DrawDevice(mu.Matrix.identity, pix);
  try {
    pix.clear(255);
    const sx = width / crop.w, sy = height / crop.h;
    dev.fillImage(image, [sx, 0, 0, sy, -crop.x * sx, -crop.y * sy], 1);
    dev.close();
    return pix;
  } catch (error) {
    pix.destroy();
    throw error;
  } finally { dev.destroy(); }
}

const whole = { x: 0, y: 0, w: 1, h: 1 };

async function imageBytes(source, crop, width, height, jpeg = null, transfer = false) {
  const bitmap = await bitmapFor(source.file);
  if (bitmap) {
    let canvas;
    try {
      canvas = new OffscreenCanvas(width, height);
      const context = canvas.getContext("2d", { alpha: false });
      if (!context) throw new Error("浏览器图片处理内存不足，请减少图片尺寸。");
      context.fillStyle = "white";
      context.fillRect(0, 0, width, height);
      context.imageSmoothingQuality = "high";
      context.drawImage(bitmap, bitmap.width * crop.x, bitmap.height * crop.y,
        bitmap.width * crop.w, bitmap.height * crop.h, 0, 0, width, height);
      if (transfer && canvas.transferToImageBitmap) {
        try { return canvas.transferToImageBitmap(); } catch { /* use the PNG fallback */ }
      }
      let blob = await canvas.convertToBlob(jpeg === null
        ? { type: "image/png" } : { type: "image/jpeg", quality: jpeg / 100 });
      // A flat screenshot can be smaller (and clearer) as a lossless PNG.
      if (jpeg !== null && source.file.type === "image/png" && source.file.size < blob.size * 4) {
        const png = await canvas.convertToBlob({ type: "image/png" });
        if (png.size < blob.size) blob = png;
      }
      return new Uint8Array(await blob.arrayBuffer());
    } finally { bitmap.close(); if (canvas) canvas.width = canvas.height = 1; }
  }
  return withImage(source, image => {
    const pix = drawImage(image, width, height, crop);
    try { return jpeg === null ? pix.asPNG() : pix.asJPEG(jpeg); }
    finally { pix.destroy(); }
  });
}

// The app can transfer a bitmap from the worker instead of encoding and
// decoding a full PNG. Keep the Blob path for API callers and older browsers.
function opaqueBitmap(pix) {
  const width = pix.getWidth(), height = pix.getHeight(), stride = pix.getStride();
  const rgb = pix.getPixels(), data = new ImageData(width, height);
  const rgba = data.data;
  for (let y = 0, dest = 0; y < height; y++) {
    for (let x = 0, src = y * stride; x < width; x++) {
      rgba[dest++] = rgb[src++]; rgba[dest++] = rgb[src++];
      rgba[dest++] = rgb[src++]; rgba[dest++] = 255;
    }
  }
  return createImageBitmap(data);
}

export async function preview({ source, size, index, maxSide, transfer = false }) {
  const limit = clamp(Number(maxSide) || 1400, 16, 4600);
  if (!size) throw new Error("预览页码超出范围。");
  const scale = limit / Math.max(size.width, size.height);
  if (source.isImage) {
    const w = Math.max(1, Math.round(size.width * Math.min(1, scale)));
    const h = Math.max(1, Math.round(size.height * Math.min(1, scale)));
    const result = await imageBytes(source, whole, w, h, null, transfer);
    return result instanceof Uint8Array ? new Blob([result], { type: "image/png" }) : result;
  }
  const doc = await previewDocument(source);
  const page = doc.loadPage(index);
  let pix;
  try {
    pix = page.toPixmap(mu.Matrix.scale(scale, scale), RGB, false, true);
    if (transfer && typeof createImageBitmap === "function" && typeof ImageData === "function" &&
        pix.getNumberOfComponents() === 3) {
      try { return await opaqueBitmap(pix); } catch { /* fall back to PNG */ }
    }
    return new Blob([pix.asPNG()], { type: "image/png" });
  } finally {
    pix?.destroy();
    page.destroy();
    mu.shrinkStore(40);
  }
}

// Coordinates before rotation use the source's visible, top-left based page.
// The final transform converts those coordinates to the new PDF's bottom-left origin.
export function layout(source, item, preserve) {
  const { width, height } = source.pages[item.index];
  const crop = item.crop || whole;
  if (![crop.x, crop.y, crop.w, crop.h].every(Number.isFinite) || crop.w <= 0 || crop.h <= 0 ||
      crop.x < -1e-6 || crop.y < -1e-6 || crop.x + crop.w > 1.000001 || crop.y + crop.h > 1.000001)
    throw new Error("裁剪区域无效，请重新选取。");
  const cw = width * crop.w, ch = height * crop.h;
  const angle = (((item.rotation || 0) % 360) + 360) % 360;
  const [rw, rh] = angle % 180 ? [ch, cw] : [cw, ch];
  const rot = { 0: [1, 0, 0, 1, 0, 0], 90: [0, 1, -1, 0, ch, 0],
    180: [-1, 0, 0, -1, cw, ch], 270: [0, -1, 1, 0, 0, cw] }[angle];
  if (!rot) throw new Error("只支持以 90° 为单位旋转。");
  const landscape = item.orientation === "landscape" || (item.orientation !== "portrait" && rw > rh);
  const [pw, ph] = preserve && !source.isImage ? [rw, rh] : landscape ? [A4[1], A4[0]] : A4;
  const requested = Math.max(0, Number(item.margin || 0)) * POINT;
  if (!Number.isFinite(requested)) throw new Error("页边距无效，请检查设置。");
  const margin = Math.min(requested, Math.max(0, (Math.min(pw, ph) - 1) / 2));
  const scale = Math.min((pw - 2 * margin) / rw, (ph - 2 * margin) / rh);
  const dw = rw * scale, dh = rh * scale;
  const dx = (pw - dw) / 2, dy = (ph - dh) / 2;
  const dest = mu.Matrix.concat(rot, [scale, 0, 0, -scale, dx, ph - dy]);
  return { crop, width, height, cw, ch, pw, ph, scale, dest, clip: [dx, dy, dw, dh] };
}

function appendPdfPage(out, entry, index, box) {
  const raw = entry.doc.loadPage(index);
  try {
    const [left, top] = raw.getBounds();
    const translate = mu.Matrix.translate(-left - box.crop.x * box.width, -top - box.crop.y * box.height);
    const matrix = mu.Matrix.concat(mu.Matrix.concat(raw.getTransform(), translate), box.dest);
    const position = out.countPages();
    entry.map.graftPage(-1, entry.doc, index);
    const p = out.findPage(position);
    const old = p.get("Contents");
    const prefix = "q\n" + matrixString(box.clip) + " re W n\n" + matrixString(matrix) + " cm\n";
    const segments = [out.addStream(prefix, {})];
    if (old.isArray()) old.forEach(stream => segments.push(stream));
    else if (old.isStream()) segments.push(old);
    segments.push(out.addStream("\nQ\n", {}));
    p.put("Contents", segments);
    p.put("MediaBox", [0, 0, box.pw, box.ph]);
    p.put("CropBox", [0, 0, box.pw, box.ph]);
    p.put("Rotate", 0);
    for (const key of ["TrimBox", "BleedBox", "ArtBox", "UserUnit"]) p.delete(key);
  } finally { raw.destroy(); }
}

async function photoResource(out, source, crop, w, h, fullSize, setting) {
  let bytes;
  if (setting) bytes = await imageBytes(source, crop, w, h, setting.jpeg);
  if (fullSize && (!bytes || source.file.size < bytes.length)) {
    const header = new Uint8Array(await source.file.slice(0, 131072).arrayBuffer());
    if (header[0] === 255 && header[1] === 216 && !jpegNeedsTransform(header))
      bytes = new Uint8Array(await source.file.arrayBuffer());
  }
  if (!bytes) bytes = await imageBytes(source, crop, w, h);
  const buf = new mu.Buffer(bytes);
  let image;
  try {
    image = new mu.Image(buf);
    return out.addImage(image);
  } finally { image?.destroy(); buf.destroy(); }
}

async function appendImage(out, source, box, setting, cache) {
  const { cw, ch, crop, scale, pw, ph, dest } = box;
  const factor = setting ? Math.min(1, scale * setting.dpi / 72) : 1;
  const w = Math.max(1, Math.round(cw * factor));
  const h = Math.max(1, Math.round(ch * factor));
  const full = crop.x === 0 && crop.y === 0 && crop.w === 1 && crop.h === 1;
  const key = [source.id, crop.x, crop.y, crop.w, crop.h, w, h].join("|");
  if (!cache.has(key))
    cache.set(key, await photoResource(out, source, crop, w, h, full && factor === 1, setting));
  const resource = cache.get(key);
  const matrix = mu.Matrix.concat([cw, 0, 0, -ch, 0, ch], dest);
  const content = "q " + matrixString(matrix) + " cm /Photo Do Q\n";
  out.insertPage(-1, out.addPage([0, 0, pw, ph], 0, { XObject: { Photo: resource } }, content));
  return resource.asIndirect();
}

// Account for the same graphic being drawn many times, including in nested forms.
// Preserve the highest resolution actually needed by any visible placement.
function collectImageUsage(doc, pages) {
  const usage = new Map();
  const device = new mu.Device({
    fillImage(image, m) {
      const width = Math.hypot(m[0], m[1]), height = Math.hypot(m[2], m[3]);
      const previous = usage.get(image.pointer) || [0, 0];
      usage.set(image.pointer, [Math.max(width, previous[0]), Math.max(height, previous[1])]);
      image.destroy();
    }
  });
  try {
    for (const index of pages) {
      const p = doc.loadPage(index);
      try { p.runPageContents(device, mu.Matrix.identity); }
      finally { p.destroy(); }
    }
    device.close();
  } finally { device.destroy(); }
  return usage;
}

// Only change the image stream, never turn the complete PDF page into a bitmap.
// Leave stencils, transparency, 1-bit scans, spot colours, and tiny assets alone.
function optimizeImages(doc, setting, standalone, pdfIndices, onProgress) {
  if (!pdfIndices.length) return false;
  const usage = collectImageUsage(doc, pdfIndices);
  let eligible = false;
  const n = doc.countObjects();
  for (let i = 1; i < n; i++) {
    if (standalone.has(i)) continue;
    const ref = doc.newIndirect(i);
    let image, pix;
    try {
      if (!ref.isStream() || ref.get("Subtype").asName() !== "Image") continue;
      const color = ref.get("ColorSpace");
      // Chromium and many phones embed an ICC profile even for standard RGB JPEGs.
      // DrawDevice converts supported Gray/RGB profiles to the output colour space.
      const standard = ["DeviceGray", "DeviceRGB"].includes(color.asName()) ||
        (color.isArray() && color.get(0).asName() === "ICCBased" &&
          [1, 3].includes(color.get(1, "N").asNumber()));
      if (ref.get("ImageMask").asBoolean() || !ref.get("SMask").isNull() ||
          ref.get("SMaskInData").asNumber() || !ref.get("Decode").isNull() ||
          !ref.get("Mask").isNull() || ref.get("BitsPerComponent").asNumber() !== 8 ||
          !standard) continue;
      const length = ref.get("Length").asNumber();
      if (length < 4096) continue;
      image = doc.loadImage(ref);
      const draw = usage.get(image.pointer);
      const width = image.getWidth(), height = image.getHeight();
      if (!draw || !width || !height) continue;
      eligible = true;
      const factor = Math.min(1, Math.max(draw[0] / width, draw[1] / height) * setting.dpi / 72);
      const w = Math.max(1, Math.round(width * factor)), h = Math.max(1, Math.round(height * factor));
      if (w * h > 40_000_000) continue;
      // An 8-bit gray scan needs one channel, not three. Keep ICC inputs
      // on the RGB conversion path and never discard color from a color scan.
      const gray = color.asName() === "DeviceGray";
      pix = drawImage(image, w, h, whole, gray ? mu.ColorSpace.DeviceGray : RGB);
      const jpeg = pix.asJPEG(setting.jpeg);
      if (jpeg.length >= length) continue;
      const buffer = new mu.Buffer(jpeg);
      try {
        ref.writeObject({ Type: "XObject", Subtype: "Image", Filter: "DCTDecode",
          ColorSpace: gray ? "DeviceGray" : "DeviceRGB", BitsPerComponent: 8, Width: w, Height: h });
        ref.writeRawStream(buffer);
      } finally { buffer.destroy(); }
    } finally {
      pix?.destroy();
      image?.destroy();
      ref.destroy();
    }
    onProgress(i / n);
  }
  return eligible;
}

async function compose(inputs, pages, options, setting, progress) {
  const sourceMap = new Map(inputs.map(source => [source.id, source]));
  const active = new Map(), last = new Map();
  const out = new mu.PDFDocument();
  const pdfIndices = [], standalone = new Set();
  const photos = new Map();
  pages.forEach((p, i) => last.set(p.sourceId, i));
  function closeSource(id) {
    const entry = active.get(id);
    if (!entry) return;
    entry.map.destroy();
    entry.doc.destroy();
    active.delete(id);
  }
  try {
    for (let i = 0; i < pages.length; i++) {
      const item = pages[i], source = sourceMap.get(item.sourceId);
      if (!source?.pages[item.index]) throw new Error("无法读取所选页面，请重新导入文件。");
      const box = layout(source, item, options.preserve);
      if (source.isImage) {
        standalone.add(await appendImage(out, source, box, setting, photos));
      } else {
        if (!active.has(source.id)) {
          const doc = await openSource(source);
          active.set(source.id, { doc, map: out.newGraftMap() });
          doc.bake(true, true);
        }
        appendPdfPage(out, active.get(source.id), item.index, box);
        pdfIndices.push(i);
        if (last.get(source.id) === i) closeSource(source.id);
      }
      progress((i + 1) / pages.length * (setting ? 0.65 : 0.9),
        "正在整理第 " + (i + 1) + " / " + pages.length + " 页");
      if (i % 8 === 7) mu.shrinkStore(35);
    }
    let hasImages = standalone.size > 0;
    if (setting) {
      progress(0.66, "正在优化 PDF 中的图片");
      hasImages = optimizeImages(out, setting, standalone, pdfIndices,
        fraction => progress(0.66 + fraction * 0.25, "正在压缩内嵌图片")) || hasImages;
    }
    progress(0.93, "正在生成 PDF");
    out.setMetaData("info:Creator", "PaperDesk Web v4.0-beta.3 / jason-vr3");
    const saved = out.saveToBuffer("compress,compress-images,compress-fonts,garbage=deduplicate");
    try { return { file: new Blob([saved.asUint8Array()], { type: "application/pdf" }), hasImages }; }
    finally { saved.destroy(); }
  } finally {
    for (const id of active.keys()) closeSource(id);
    for (const resource of photos.values()) resource.destroy();
    out.destroy();
    mu.emptyStore();
  }
}

export async function exportDocument({ inputs, pages, options = {} }, onProgress = () => {}) {
  if (!pages.length) throw new Error("请先选择需要导出的页面。");
  const modes = {
    lossless: [null], original: [null], office: [{ dpi: 150, jpeg: 80 }],
    small: [{ dpi: 80, jpeg: 50 }],
    custom: [{ dpi: clamp(Math.round(Number(options.dpi) || 150), 36, 600),
      jpeg: clamp(Math.round(Number(options.jpeg) || 85), 10, 100) }],
    target: [null, { dpi: 180, jpeg: 88 }, { dpi: 150, jpeg: 80 },
      { dpi: 115, jpeg: 72 }, { dpi: 90, jpeg: 60 }, { dpi: 80, jpeg: 50 }, { dpi: 54, jpeg: 35 }]
  };
  const attempts = modes[options.quality] || modes.lossless;
  // Try the lossless master first. Then bisect the quality ladder, always
  // using the source, never the JPEG from a previous round. Sizes may tie
  // or be non-monotonic, so only keep results that were actually measured.
  const rounds = 1 + Math.ceil(Math.log2(attempts.length));
  let best = null, low = 1, high = attempts.length - 1;
  for (let round = 0; round === 0 || low <= high; round++) {
    const index = round === 0 ? 0 : Math.floor((low + high) / 2);
    const progress = (ratio, text) => {
      const label = attempts.length > 1 ? "第 " + (round + 1) + " 轮 · " : "";
      onProgress((round + ratio) / rounds, label + text);
    };
    const { file, hasImages } = await compose(inputs, pages, options, attempts[index], progress);
    const fits = file.size <= options.targetBytes;
    if (fits || !best || file.size < best.size) best = file;
    if (round === 0) {
      if (fits) break;
    } else if (!hasImages) break;
    else if (fits) high = index - 1;
    else low = index + 1;
  }
  onProgress(1, "已完成");
  return best;
}
