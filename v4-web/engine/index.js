// PaperDesk Web. User documents are held only in this tab, never in a cache or a URL.
const sources = new Map();
let nextId = 0;
let preview;
let importing = 0;

function abortError() {
  return new DOMException("已取消处理", "AbortError");
}

class EngineWorker {
  constructor() {
    this.pending = new Map();
    this.worker = new Worker(new URL("./worker.js", import.meta.url), { type: "module" });
    this.worker.onmessage = ({ data }) => {
      const item = this.pending.get(data.request);
      if (!item) return;
      if (data.progress) {
        item.onProgress?.(...data.progress);
        return;
      }
      this.pending.delete(data.request);
      if (data.error) {
        const e = new Error(data.error.message);
        e.code = data.error.code;
        item.reject(e);
      } else item.resolve(data.result);
    };
    this.worker.onerror = () => this.close(new Error("文档引擎加载失败，请检查网页资源和浏览器的 WebAssembly 支持。"));
    this.worker.onmessageerror = () => this.close(new Error("浏览器无法接收文档结果，请减少一次处理的页面数量。"));
  }

  call(action, args, onProgress) {
    return new Promise((resolve, reject) => {
      const request = ++nextId;
      this.pending.set(request, { resolve, reject, onProgress });
      try { this.worker.postMessage({ request, action, args }); }
      catch (error) {
        this.pending.delete(request);
        reject(error);
      }
    });
  }

  close(error = abortError()) {
    if (preview === this) preview = null;
    this.worker.terminate();
    for (const item of this.pending.values()) item.reject(error);
    this.pending.clear();
  }
}

export async function addSource(file, password = "", signal) {
  if (signal?.aborted) throw abortError();
  if (!(file instanceof Blob) || !file.size) throw new Error("文件为空或不可读。");
  const id = "source-" + ++nextId;
  const source = { id, file, password };
  const engine = preview ??= new EngineWorker();
  const cancel = () => engine.close();
  signal?.addEventListener("abort", cancel, { once: true });
  importing++;
  try {
    const info = await engine.call("inspect", source);
    sources.set(id, { ...source, ...info });
    return { id, ...info };
  } finally {
    importing--;
    signal?.removeEventListener("abort", cancel);
  }
}

export function renderPage(sourceId, index, maxSide = 1400) {
  return requestPreview(sourceId, index, maxSide, false);
}

// The caller owns the bitmap and must close it on eviction or dialog close.
export async function renderBitmap(sourceId, index, maxSide = 1400) {
  const result = await requestPreview(sourceId, index, maxSide, true);
  return result instanceof Blob ? createImageBitmap(result) : result;
}

async function requestPreview(sourceId, index, maxSide, transfer) {
  const source = sources.get(sourceId);
  if (!source) throw new Error("请重新添加原文件。");
  // Only send the requested page's metadata, including for a 1000-page source.
  const { id, file, password, isImage, pages } = source;
  const args = { source: { id, file, password, isImage }, size: pages[index], index, maxSide, transfer };
  try {
    return await (preview ??= new EngineWorker()).call("preview", args);
  } catch (error) {
    // Cancelling an import can also interrupt a queued preview in the shared worker.
    if (error.name !== "AbortError" || !sources.has(id)) throw error;
    return (preview ??= new EngineWorker()).call("preview", args);
  }
}

export function removeSource(id) {
  sources.delete(id);
  if (!preview) return;
  if (!sources.size && !importing) preview.close();
  else preview.call("release", { id }).catch(() => {});
}

export async function exportPDF(pages, options = {}, onProgress, signal) {
  if (signal?.aborted) throw abortError();
  if (!pages.length) throw new Error("请先选择需要导出的页面。");
  const inputs = [];
  for (const id of new Set(pages.map(p => p.sourceId))) {
    const source = sources.get(id);
    if (!source) throw new Error("文件已移除，请重新添加后导出。");
    inputs.push(source);
  }
  // The export worker owns its WASM heap. Terminating it interrupts even a long native
  // compression call, without discarding the user's preview, files, or undo history.
  const job = new EngineWorker();
  const cancel = () => job.close();
  signal?.addEventListener("abort", cancel, { once: true });
  try {
    return await job.call("export", { inputs, pages, options }, onProgress);
  } finally {
    signal?.removeEventListener("abort", cancel);
    job.close();
  }
}
