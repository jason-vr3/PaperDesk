# 轻页 Web v4.0-beta 验证记录

2026-12-18 在 Windows 10 x64 19045 上使用合成文件测试。没有使用真实用户文档或真实系统剪贴板。

- Chrome 与 Edge 各通过 83 项引擎检查，覆盖 120 页文件、中文检索、原尺寸、四方向页面、裁剪、压缩、取消、错误恢复及权限。另见 [引擎说明](ENGINE.md) 的具体数据和独立 PDF 校验。
- 在 Chrome 桌面和手机视口分别验证示例导入、选页、纸张、裁剪、旋转、复制、撤销、重做、范围导出、目标压缩、深色切换、离线重载与重新导出。断网测试只重开应用，编辑内容不持久化。
- 另测 320×568、360×640、375×667、390×844、430×932、768×1024、844×390、1024×768、1366×768 的首页、编辑器、导出框及合成触控多选和旋转。手机尺寸和触控由 Chrome 模拟。
- 完整界面测试将 36 页 PDF 和图片混排，从加密 PDF 先输错后输对密码，插入第 36、3 页，再旋转、裁剪、加 10 mm 边距并按范围输出。独立解析下载结果的页数、文字顺序与 A4 方向。第五页重新渲染后与浏览器预览缩放到同尺寸，三个颜色通道的平均绝对误差均低于 1（满量程 255）。
- 36 页模拟文件经办公压缩从 1,311,127 字节降到 152,139 字节，保留原尺寸和各页文字。样例只有一张高分辨率噪声图，不代表普通办公文件的压缩率。另测模拟图片粘贴、损坏文件跳过、全部删除后撤销及输入越界。
- 网页引擎测试外部请求计数为零，界面测试观察到的 HTTP 请求均为本机 GET。Nginx 1.30.9 Windows 便携版仅绑定回环端口，公开和密码模板通过 nginx -t，测试首页、脚本、清单与 WASM 的响应、访问控制、缓存策略、MIME 及两个站点内浏览器导出。测试使用临时凭据和本机 HTTP，未验证公网证书签发。
- Cloudflare Worker 的请求处理器由 Node.js 模拟绑定测试六条路径，覆盖缺少 Secret、非 HTTPS、错误凭据、合法凭据、方法限制和不向静态资源传递认证头。未实际登录 Cloudflare，未上线。Docker/NAS、真实域名和实体 iOS/Android 设备、相机授权及真实手机存储流程仍待目标环境实测。

## 复现

在独立目录安装开发测试用 Playwright、Chrome、Python、PyMuPDF 与 Pillow。普通用户无需安装测试依赖。测试资料只写入 qa/ 和 engine/tests/output/。

```sh
npm install --no-save --package-lock=false playwright@1.62.1
python -m pip install pymupdf Pillow
node tools/archive.cjs
node tools/serve.cjs
```

另一终端执行以下命令。

```sh
node tools/check.cjs
node tools/screens.cjs
python tools/fixtures.py
node tools/integration.cjs
python tools/fixtures.py verify
node tools/test-worker.mjs
node engine/tests/verify.mjs
```

Windows 上另可将官方 Nginx ZIP 解压至独立测试目录，示例运行 `node tools/verify-nginx.cjs qa/nginx/nginx-1.30.9`。该脚本临时使用回环端口 48635、48636，进程退出前关闭测试实例。不要将路径指向正在运行的生产实例。
