// Invoked inside Chromium by verify.mjs. No dependencies other than our public engine.
export async function runTests() {
  const engine = await import("/engine/index.js");
  const mu = await import("/engine/vendor/mupdf.js");
  console.log("Local WASM module initialized");
  let checks = 0;
  const assert = (condition, description) => {
    if (!condition) throw new Error(description);
    checks++;
  };
  const box = (info, w, h, tolerance = .05) =>
    assert(Math.abs(info.width - w) < tolerance && Math.abs(info.height - h) < tolerance,
      "Expected " + [w, h] + " but got " + JSON.stringify(info));
  const save = async (name, blob) => {
    const data = new FileReader();
    const read = new Promise(resolve => { data.onload = () => resolve(data.result.split(",")[1]); });
    data.readAsDataURL(blob);
    await window.saveSample(name, await read);
  };
  const make = (bytes, name, type = "application/pdf") => new File([bytes], name, { type });
  const source = new mu.PDFDocument();
  const fonts = { Font: { F: source.addSimpleFont(new mu.Font("Helvetica")) } };
  const markup = "1 0 0 rg 0 400 100 100 re f 0 0 1 rg 200 0 100 100 re f " +
    "0 0 0 rg BT /F 20 Tf 20 240 Td (Searchable) Tj ET";
  source.insertPage(-1, source.addPage([0, 0, 300, 500], 0, fonts, markup));
  const annotation = source.loadPage(0).createAnnotation("Square");
  annotation.setRect([105, 100, 195, 165]);
  annotation.setInteriorColor([0, 1, 0]);
  annotation.update();
  source.insertPage(-1, source.addPage([0, 0, 300, 500], 90, fonts, markup));
  source.findPage(1).put("CropBox", [10, 15, 280, 480]);
  source.insertPage(-1, source.addPage([0, 0, 300, 500], 0, {}, ""));
  const pdf = make(source.saveToBuffer("compress").asUint8Array(), "测试.pdf");
  const locked = make(source.saveToBuffer("encrypt=aes-256,user-password=read,owner-password=own").asUint8Array(), "protected.pdf");
  const restricted = make(source.saveToBuffer("encrypt=aes-256,user-password=read,owner-password=own,permissions=4").asUint8Array(), "readonly.pdf");
  source.destroy();
  console.log("Checking password prompts");
  for (const pwd of ["", "wrong"]) {
    let reason;
    try { await engine.addSource(locked, pwd); } catch (error) { reason = error.code; }
    assert(reason === "PASSWORD", "Incorrect password not reported");
  }
  const opened = await engine.addSource(locked, "own");
  box(opened.pages[0], 300, 500);
  const reader = await engine.addSource(locked, "read");
  box(reader.pages[1], 465, 270);
  let editPermission = true;
  try { await engine.addSource(restricted, "read"); }
  catch (e) { editPermission = e.code !== "PASSWORD"; }
  assert(!editPermission, "Restricted PDF accepted with read-only password");
  box((await engine.addSource(restricted, "own")).pages[0], 300, 500);
  const doc = await engine.addSource(pdf);
  assert(!doc.isImage && doc.pages.length === 3, "Bad PDF metadata");
  box(doc.pages[0], 300, 500);
  box(doc.pages[1], 465, 270);
  const first = await engine.renderPage(doc.id, 0, 400);
  box(await createImageBitmap(first), 240, 400, 1.1);
  await save("preview.png", first);
  const direct = await engine.renderBitmap(doc.id, 0, 400);
  const decoded = await createImageBitmap(first);
  const pixels = input => {
    const canvas = new OffscreenCanvas(input.width, input.height);
    const ctx = canvas.getContext("2d");
    ctx.drawImage(input, 0, 0);
    return ctx.getImageData(0, 0, input.width, input.height).data;
  };
  const before = pixels(decoded), after = pixels(direct);
  assert(before.length === after.length && before.every((v, i) => v === after[i]), "Preview pixels changed");
  direct.close(); decoded.close();

  const canvas = new OffscreenCanvas(500, 300);
  const ctx = canvas.getContext("2d");
  ctx.fillStyle = "red";
  ctx.fillRect(0, 0, 160, 100);
  ctx.fillStyle = "blue";
  ctx.fillRect(340, 200, 160, 100);
  const png = make(await canvas.convertToBlob(), "横向.png", "image/png");
  const photo = await engine.addSource(png);
  assert(photo.isImage && photo.pages.length === 1, "Bad image metadata");
  box(photo.pages[0], 500, 300);
  const jpeg = new Uint8Array(await (await canvas.convertToBlob({ type: "image/jpeg" })).arrayBuffer());
  const exif = new Uint8Array([255,225,0,34,69,120,105,102,0,0,73,73,42,0,8,0,0,0,
    1,0,18,1,3,0,1,0,0,0,6,0,0,0,0,0,0,0]);
  const rotatedPhoto = await engine.addSource(new File([jpeg.slice(0, 2), exif, jpeg.slice(2)], "手机.jpg", {type: "image/jpeg"}));
  box(rotatedPhoto.pages[0], 300, 500);
  box(await createImageBitmap(await engine.renderPage(rotatedPhoto.id, 0, 100)), 60, 100);
  for (const input of [photo, rotatedPhoto]) {
    const direct = await engine.renderBitmap(input.id, 0, 250);
    const png = await createImageBitmap(await engine.renderPage(input.id, 0, 250));
    const left = pixels(direct), right = pixels(png);
    assert(left.length === right.length && left.every((v,i) => v === right[i]), "Image preview mismatch");
    direct.close(); png.close();
  }
  const item = (src, index = 0, extra = {}) => ({ sourceId: src.id, index, ...extra });
  const crop = { x: 0, y: 0, w: .5, h: .5 };
  const mixed = [item(doc), item(opened, 0, { rotation: 90 }), item(doc, 1),
    item(doc, 1, { rotation: 270 }), item(photo), item(photo, 0, { rotation: 90 }),
    item(doc, 0, { crop, rotation: 180 }), item(photo, 0, { crop, rotation: 270 }),
    item(doc, 2), item(rotatedPhoto)];
  const file = await engine.exportPDF(mixed, { preserve: true, quality: "lossless" });
  await save("mixed.pdf", file);
  const check = await engine.addSource(make(file, "mixed.pdf"));
  assert(check.pages.length === mixed.length, "Missing pages");
  const A = 210 * 72 / 25.4, B = 297 * 72 / 25.4;
  [[300, 500], [500, 300], [465, 270], [270, 465], [B, A], [A, B],
    [150, 250], [A, B], [300, 500], [A, B]].forEach(([w,h], i) => box(check.pages[i], w, h));
  const textAt = (d, i) => d.loadPage(i).toStructuredText().asText();
  const mixedDoc = new mu.PDFDocument(await file.arrayBuffer());
  for (const i of [0,1,2,3]) assert(textAt(mixedDoc, i).includes("Searchable"), "Lost text " + i);
  function pixel(d, i, x, y, color) {
    const p = d.loadPage(i);
    const pix = p.toPixmap(mu.Matrix.identity, mu.ColorSpace.DeviceRGB, false, true);
    const offset = (Math.floor(y * pix.getHeight()) * pix.getWidth() + Math.floor(x * pix.getWidth())) * 3;
    const rgb = [...pix.getPixels().slice(offset, offset + 3)];
    assert(color.every((v, k) => Math.abs(v - rgb[k]) < 15), "Wrong colour " + [i,x,y,rgb]);
    pix.destroy();
    p.destroy();
  }
  const red = [255,0,0], white = [255,255,255], blue = [0,0,255];
  pixel(mixedDoc,0,.1,.1,red);
  pixel(mixedDoc,0,.5,.26,[0,255,0]);
  assert(!mixedDoc.loadPage(0).getAnnotations().length, "Interactive annotation in flattened result");
  pixel(mixedDoc,1,.9,.1,red);
  pixel(mixedDoc,2,.9,.1,red);
  pixel(mixedDoc,3,.1,.1,red);
  pixel(mixedDoc,4,.1,.15,red);
  pixel(mixedDoc,4,.9,.85,blue);
  pixel(mixedDoc,4,.5,.5,white);
  pixel(mixedDoc,5,.85,.1,red);
  pixel(mixedDoc,6,.9,.9,red);
  pixel(mixedDoc,7,.15,.9,red);
  pixel(mixedDoc,8,.1,.1,white);
  pixel(mixedDoc,9,.85,.1,red);
  mixedDoc.destroy();
  const a4 = await engine.exportPDF([item(doc, 0, { margin: 15 }), item(doc, 1),
    item(photo, 0, { orientation: "portrait" })], { quality: "office" });
  const standard = await engine.addSource(make(a4, "standard.pdf"));
  [[A,B],[B,A],[A,B]].forEach(([w,h], i) => box(standard.pages[i], w, h));
  const a4Doc = new mu.PDFDocument(await a4.arrayBuffer());
  pixel(a4Doc,0,.1,.03,white);
  pixel(a4Doc,0,.2,.1,red);
  pixel(a4Doc,2,.1,.05,white);
  pixel(a4Doc,2,.1,.35,red);
  a4Doc.destroy();
  const chinese = new mu.PDFDocument();
  const cjk = { Type: "Font", Subtype: "Type0", BaseFont: "Heiti", Encoding: "UniGB-UTF16-H",
    DescendantFonts: [chinese.addObject({ Type: "Font", Subtype: "CIDFontType0", BaseFont: "Heiti",
      CIDSystemInfo: { Registry: "(Adobe)", Ordering: "(GB1)", Supplement: 5 },
      FontDescriptor: chinese.addObject({ Type: "FontDescriptor", FontName: "(Heiti)",
        FontBBox: [-200,-200,1200,1200], Flags: 4, ItalicAngle: 0, Ascent: 1000, Descent: -200, StemV: 80 }) })] };
  chinese.insertPage(-1, chinese.addPage([0, 0, 300, 400], 0, { Font: { C: chinese.addObject(cjk) } },
    "BT /C 24 Tf 30 300 Td <529E516C65874EF6> Tj ET"));
  const cnSource = await engine.addSource(make(chinese.saveToBuffer("compress").asUint8Array(), "中文.pdf"));
  const cnExport = await engine.exportPDF([item(cnSource, 0, { rotation: 90 })], { quality: "small" });
  const cnResult = new mu.PDFDocument(await cnExport.arrayBuffer());
  assert(textAt(cnResult, 0).includes("办公文件"), "Chinese text not found");
  await save("chinese.pdf", cnExport);
  cnResult.destroy();
  chinese.destroy();
  console.log("Layout, EXIF, text, encryption, previews OK");
  const scanCanvas = new OffscreenCanvas(1500, 2250);
  const scanCtx = scanCanvas.getContext("2d");
  const noise = scanCtx.createImageData(1500,2250);
  let seed = 0;
  for (let i = 0; i < noise.data.length; i += 4) {
    seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0;
    noise.data[i] = noise.data[i+1] = noise.data[i+2] = 170 + (seed >>> 26);
    noise.data[i+3] = 255;
  }
  scanCtx.putImageData(noise,0,0);
  scanCtx.fillStyle = "red";
  scanCtx.fillRect(0,0,450,450);
  const scanImage = await scanCanvas.convertToBlob({type: "image/jpeg", quality: .96});
  const scan = new mu.PDFDocument();
  const scanRef = scan.addImage(new mu.Image(await scanImage.arrayBuffer()));
  const resources = { XObject: { I: scanRef }, Font: { F: scan.addSimpleFont(new mu.Font("Helvetica")) } };
  for (let i = 0; i < 2; i++) {
    scan.insertPage(-1, scan.addPage([0, 0, 400, 600], 0, resources,
      "q 400 0 0 600 0 0 cm /I Do Q BT /F 24 Tf 100 300 Td (Searchable scan) Tj ET"));
  }
  const scans = make(scan.saveToBuffer("compress").asUint8Array(), "scan.pdf");
  scan.destroy();
  const id = await engine.addSource(scans);
  const sizes = { original: scans.size };
  for (const quality of ["lossless", "office", "small", "custom", "target"]) {
    const progress = [];
    const optim = await engine.exportPDF([item(id), item(id, 1, { rotation: 90 })],
      { preserve: true, quality, dpi: 72, jpeg: 35, targetBytes: 200000 }, n => progress.push(n));
    sizes[quality] = optim.size;
    console.log("Compression", quality, optim.size);
    assert(progress.at(-1) === 1 && progress.every((n, i) => n >= (progress[i-1] || 0)), "Invalid progress");
    const result = new mu.PDFDocument(await optim.arrayBuffer());
    assert(textAt(result,1).includes("Searchable scan"), "Lost text after compression");
    pixel(result,0,.1,.1,red);
    pixel(result,1,.9,.1,red);
    result.destroy();
    if (quality === "small") await save("compressed.pdf", optim);
  }
  assert(sizes.small < sizes.office && sizes.office < sizes.lossless / 2, "Scanned PDF compression ineffective");
  assert(sizes.custom < sizes.small && sizes.target < 200000, "Failed target/custom compression");
  const tightRounds = new Set();
  const tiny = await engine.exportPDF([item(id), item(id, 1, { rotation: 90 })],
    { preserve: true, quality: "target", targetBytes: 1 }, (_, label) => {
      if (label.startsWith("第 ")) tightRounds.add(label.split(" · ")[0]);
    });
  assert(tightRounds.size <= 4 && tiny.size < sizes.small, "Target search did not reach the smallest preset");
  const exact = await engine.exportPDF([item(id), item(id, 1, { rotation: 90 })],
    { preserve: true, quality: "target", targetBytes: sizes.office });
  assert(exact.size === sizes.office, "Target search missed the exact office size");
  const rounds = new Set();
  const oversize = await engine.exportPDF([item(doc)], { quality: "target", targetBytes: 1 },
    (_, label) => { if (label.startsWith("第 ")) rounds.add(label.split(" · ")[0]); });
  assert(rounds.size === 2, "Repeated unnecessary compression for a text/vector page");
  assert(oversize.size > 1 && textAt(new mu.PDFDocument(await oversize.arrayBuffer()), 0).includes("Searchable"),
    "Unattainable target should still return a valid PDF");
  for (const bad of [{ crop: { x: .5, y: .5, w: 1, h: 1 } }, { rotation: 30 }, { index: 5 }]) {
    let failed = false;
    try { await engine.exportPDF([item(doc, 0, bad)]); } catch { failed = true; }
    assert(failed, "Invalid page transform accepted");
  }
  const importing = new AbortController();
  const loading = engine.addSource(pdf, "", importing.signal);
  importing.abort();
  let aborted = false;
  try { await loading; } catch(e) { aborted = e.name === "AbortError"; }
  assert(aborted, "Import not cancelled");
  assert((await engine.renderPage(doc.id, 0, 120)).size > 100, "Preview did not recover after import cancellation");
  const many = Array.from({ length: 120 }, (_, i) => item(doc, i % 2, {rotation: (i % 4)*90}));
  const controller = new AbortController();
  let cancelled = false;
  try { await engine.exportPDF(many, {}, () => controller.abort(), controller.signal); }
  catch (error) { cancelled = error.name === "AbortError"; }
  assert(cancelled, "Cancellation did not interrupt export");
  const long = await engine.exportPDF(many);
  const longInfo = await engine.addSource(make(long, "large.pdf"));
  assert(longInfo.pages.length === many.length, "Missing page in large PDF");
  assert((await engine.renderPage(longInfo.id, 119, 100)).size > 100, "Last preview failed");
  engine.removeSource(doc.id);
  let removed = false;
  try { await engine.renderPage(doc.id, 0); } catch { removed = true; }
  assert(removed, "Removed file retained");
  return { checks, sizes, longPages: longInfo.pages.length, cancelled };
}
