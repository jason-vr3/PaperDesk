// SPDX-License-Identifier: AGPL-3.0-or-later
// A local, self-contained browser test. Only synthetic documents are generated.
import { createServer } from "node:http";
import { existsSync, readFileSync } from "node:fs";
import { mkdir, writeFile } from "node:fs/promises";
import { createRequire } from "node:module";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { runTests } from "./suite.mjs";

const require = createRequire(import.meta.url);
const { chromium } = require(process.env.PLAYWRIGHT_PATH || "playwright");
const executablePath = [process.env.CHROME_PATH, chromium.executablePath(),
  "C:/Program Files/Google/Chrome/Application/chrome.exe",
  "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"].find(p => p && existsSync(p));
const base = fileURLToPath(new URL("../../", import.meta.url));
const manifest = JSON.parse(readFileSync(join(base, "engine/manifest.json")));
const resources = new Map(manifest.map(file => ["/" + file, readFileSync(join(base, file))]));
const output = join(base, "engine/tests/output");
const server = createServer((req, res) => {
  res.setHeader("Content-Security-Policy", "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; worker-src 'self'");
  if (req.url === "/") {
    res.setHeader("Content-Type", "text/html");
    res.end('<!doctype html><html><head><title>Engine test</title></head><body></body></html>');
  } else if (resources.has(req.url)) {
    res.setHeader("Content-Type", req.url.endsWith(".wasm") ? "application/wasm" : "text/javascript");
    res.end(resources.get(req.url));
  } else {
    res.writeHead(req.url === "/favicon.ico" ? 204 : 404).end();
  }
});
await new Promise(resolve => server.listen(0, "127.0.0.1", resolve));
const origin = "http://127.0.0.1:" + server.address().port;
let browser;
try {
  await mkdir(output, { recursive: true });
  browser = await chromium.launch({ headless: true, executablePath });
  console.log("Chromium", browser.version());
  const context = await browser.newContext();
  const outside = [];
  await context.route("**/*", route => {
    if (new URL(route.request().url()).origin === origin) return route.continue();
    outside.push(route.request().url());
    return route.abort();
  });
  const page = await context.newPage();
  page.on("pageerror", e => console.error("Browser exception", e.message.slice(0, 400)));
  page.on("console", msg => console.log("Browser", msg.type(), msg.text().slice(0, 400)));
  await page.exposeFunction("saveSample", async (name, base64) => {
    if (!/^[a-z0-9-]+\.(pdf|png)$/.test(name)) throw new Error("Invalid fixture name");
    await writeFile(join(output, name), Buffer.from(base64, "base64"));
  });
  await page.goto(origin);
  const timer = setTimeout(() => browser.close(), 120000);
  timer.unref();
  const summary = await page.evaluate(runTests);
  clearTimeout(timer);
  if (outside.length) throw new Error("Unexpected external requests " + outside.join(", "));
  console.log("PASS", summary, "External requests", outside.length);
} catch (e) {
  console.error(String(e.stack || e.message).slice(0, 1500));
  process.exitCode = 1;
} finally {
  await browser?.close();
  server.close();
}
