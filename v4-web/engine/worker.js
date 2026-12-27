// Install the listener before the first asynchronous WASM initialisation. Some
// browsers dispatch queued messages while a module's top-level await is pending.
let queue = Promise.resolve();
self.onmessage = ({ data }) => {
  // Native document handles and the LRU are confined to this serial worker.
  queue = queue.then(async () => {
    const { request, action, args } = data;
    const progress = (ratio, text) => self.postMessage({ request, progress: [ratio, text] });
    try {
      const { inspect, preview, release, exportDocument } = await import("./core.js");
      let result;
      if (action === "inspect") result = await inspect(args);
      else if (action === "preview") result = await preview(args);
      else if (action === "release") release(args.id);
      else if (action === "export") result = await exportDocument(args, progress);
      else throw new Error("无法识别的文档操作。");
      if (typeof ImageBitmap !== "undefined" && result instanceof ImageBitmap) {
        try { self.postMessage({ request, result }, [result]); }
        catch {
          result.close();
          self.postMessage({ request, result: await preview({ ...args, transfer: false }) });
        }
      } else self.postMessage({ request, result });
    } catch (error) {
      let message = error?.message || "文件无法读取，请确认格式正确、文件完整。";
      if (/out of memory|cannot allocate|memory access|allocation failed/i.test(message)) {
        message = "浏览器可用内存不足，请关闭其他标签或分批处理文件。";
      }
      self.postMessage({ request, error: { code: error?.code, message } });
    }
  });
};
