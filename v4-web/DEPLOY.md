# 轻页 Web 部署指南

适用于 PaperDesk Web v4.0-beta.3。下文命令从解压后的 `PaperDesk-Web-v4.0-beta.3-deploy.zip` 根目录执行。只有源码包时，先按 [README](README.md) 构建。部署包同时收录两个站点的成品目录、配置和源码。

| 使用场景 | 选择 | 访问方式 |
| --- | --- | --- |
| 公开分享，少维护 | Cloudflare Pages 直接上传 `public.zip` 或 Workers 静态资源 | 任何人可用，支持离线 |
| 个人或小组，已有 VPS | Nginx + `private-dist/` + HTTP Basic 密码 + HTTPS | 必须先验证身份 |
| 个人或小组，不想维护服务器 | Cloudflare Worker 脚本 + `private-dist/` + Secrets | 必须先验证身份，动态请求有配额 |
| 自有服务器、NAS | Docker Compose + Nginx，再由可信 HTTPS 反向代理提供域名 | 公开或密码二选一 |

**只把指定的站点目录作为 Web 根目录。** `private-dist/` 只关闭离线缓存，单独上传它没有密码保护。密码由 Nginx 或 Worker 执行。请使用新的独立域名或子域名根路径，避免和旧版公开 PWA 共用同一来源。公开站已缓存的代码不能靠后来加密码远程收回。不要把部署套件整体拖进公开网站，不要把 htpasswd、配置备份或私钥放入站点目录。

网站没有上传 PDF 的接口，无需 PHP、数据库及后端 PDF 软件。达到压缩目标所需的内存与耗时由访问者设备和文件决定。私密站的登录密码保护网页的访问。下载的文档仍由访问者自行保管。

## 已部署站点如何升级

- **Pages 直接上传**　进入原 Pages 项目，选择「Create a new deployment」和「Production」。拖入 `PaperDesk-Web-v4.0-beta.3-public.zip`，确认部署。ZIP 第一层直接包含 `index.html`。不要上传完整部署套件、源码包或外层文件夹。使用 Git 集成的 Pages 项目请走原构建流程，见[官方直接上传说明](https://developers.cloudflare.com/pages/get-started/direct-upload/)。
- **Workers**　使用 `PaperDesk-Web-v4.0-beta.3-deploy.zip`，解压后沿用原有 Worker 名称、路由和认证配置。原来用密码模式的站点继续使用 `private-dist/` 和密码 Worker，保留 Secrets，按第 2 节重新部署。不要用公开站 ZIP 覆盖密码站。
- **验证更新**　先保存未导出的文档。公开站点上线后联网打开一次，让浏览器获取新离线资源，关闭所有轻页标签页和已安装的轻页窗口后重新打开。在首页左上角核对 `v4.0-beta.3`，用示例尝试右转、裁剪、Ctrl+C、Ctrl+V 和导出。旧版在其他标签页中仍运行时，浏览器可能延后启用新缓存。

### 首页访问 IP

在 HTTPS 站点上，应用通过相同域名的 [Cloudflare 诊断接口](https://developers.cloudflare.com/fundamentals/reference/cdn-cgi-endpoint/) `/cdn-cgi/trace` 读取 `ip=`。Pages 直接上传包无需添加函数、密钥或其他服务。访问 `https://你的域名/cdn-cgi/trace` 可核对显示的地址。以 Cloudflare 看到的本次请求为准，VPN、代理及共享网络通常显示出口 IP。

页面加载或恢复联网时查询一次，不轮询、不将响应加入离线缓存。应用只显示 IP，进入编辑区后自动隐藏。站点不支持该接口、网络离线、接口返回异常或超时会自动略过，不影响编辑与导出。对外分享首页截图前请留意是否需要遮盖 IP。

## 1　Cloudflare Pages 公开站

1. 进入 Workers & Pages，创建 Pages 项目，选择直接上传静态资源。使用交付中的 `PaperDesk-Web-v4.0-beta.3-public.zip`，或选取 `dist/` 目录。ZIP 的第一层应当能看到 index.html、sw.js 和 engine/。
2. 填写项目名并部署，打开平台给出的 HTTPS 网址。确认「用示例体验」可以生成 PDF，等到「已可离线使用」再试断网刷新。
3. 可另加自定义域名。更新时选择同一项目创建新部署，重新上传完整资源。无需填写运行时环境变量。

Pages 的控制台可直接接受 ZIP 或单个文件夹。当前免费计划允许的单文件上限为 25 MiB，包里最大的 WASM 约 10 MB。用户选择的 PDF 不在此上传限额内。[直接上传说明](https://developers.cloudflare.com/pages/get-started/direct-upload/) 和 [Pages 限制](https://developers.cloudflare.com/pages/platform/limits/)。

要私密访问，建议直接使用下文密码 Worker 或密码 Nginx。仅限制 Pages 的预览网址不能保证生产域名和自定义域名都受保护，详见 [预览站点说明](https://developers.cloudflare.com/pages/configuration/preview-deployments/)。

## 2　Cloudflare Workers

使用安装 Node.js 的管理电脑，登录自己的 Cloudflare 账号。配置样例的两个 name 可改为自己账户内互不冲突的新项目名。先确认没有同名生产服务。脚本未使用用户数据存储服务。

### 公开站

```sh
npx wrangler@4 login
npx wrangler@4 deploy --config deploy/public.toml
```

仅提供静态资源，可以使用免费计划。静态资源和动态 Worker 的计费与限制不同，参考 [静态资源费用与限制](https://developers.cloudflare.com/workers/static-assets/billing-and-limitations/) 和 [静态站点入门](https://developers.cloudflare.com/workers/static-assets/get-started/)。

### 密码站

```sh
npx wrangler@4 login
npx wrangler@4 deploy --config deploy/private.toml
npx wrangler@4 secret put PAPERDESK_USER --config deploy/private.toml
npx wrangler@4 secret put PAPERDESK_PASSWORD --config deploy/private.toml
```

命令提示时分别输入用户名和长随机密码。建议使用不含冒号的英文用户名，使用密码管理器生成密码。首次部署在两个 Secret 都设置完成前返回 503，凭据不正确返回 401。下载入口、程序文件和 WASM 也受保护。请保留 `run_worker_first = true`。脚本禁用预览网址，拒绝明文 HTTP，同时只允许通过验证的 GET、HEAD 访问资源。不要另外将同一目录放在公开 Pages 上。站点规模较大或有多人权限管理要求时，建议改用组织的身份认证和登录限流。

私密版每个资源请求都先经过 Worker，应关注账户免费用量。平台配额和规则可能调整。参考 [Worker 执行顺序](https://developers.cloudflare.com/workers/static-assets/routing/worker-script/)、[Secrets](https://developers.cloudflare.com/workers/configuration/secrets/) 和 [预览 URL](https://developers.cloudflare.com/workers/versions-and-deployments/version-urls/)。

## 3　VPS 上直接使用 Nginx

以下示例适用新建的 Debian 或 Ubuntu 站点。域名先指向服务器，确认 A / AAAA 正确，允许外网访问 80、443。已有 HTTPS 反向代理的机器请沿用现有证书和入口，避免争用这些端口。用下方变量替换示例域名。命令仅在该站点尚未存在时初始化，升级请先备份原配置。

### 准备独立域名和证书

```sh
DOMAIN=pdf.example.com
sudo apt-get update
sudo apt-get install -y nginx certbot apache2-utils
sudo install -d /var/www/paperdesk-acme /srv/paperdesk
sed "s/pdf.example.com/$DOMAIN/g" deploy/bootstrap.conf | sudo tee /etc/nginx/conf.d/paperdesk.conf >/dev/null
sudo nginx -t && sudo systemctl reload nginx
sudo certbot certonly --webroot -w /var/www/paperdesk-acme -d "$DOMAIN"
```

### 在公开或密码模式中二选一

公开版执行以下命令。

```sh
SITE=deploy/site.conf
sudo cp -a dist/. /srv/paperdesk/
```

密码版执行以下命令。初次创建账户文件并输入新密码。已有文件时去掉 `-c`，避免覆盖其他用户。此处使用 Debian 默认 Nginx 组 www-data，其他系统请按实际运行组调整。

```sh
SITE=deploy/site.private.conf
sudo cp -a private-dist/. /srv/paperdesk/
sudo htpasswd -cB /etc/nginx/paperdesk.htpasswd paperdesk
sudo chown root:www-data /etc/nginx/paperdesk.htpasswd
sudo chmod 640 /etc/nginx/paperdesk.htpasswd
```

### 在同一终端启用 HTTPS

下方脚本将站点模板的 80 端口替换为 HTTPS，在 80 端口只保留证书验证与跳转。不要通过仅有 HTTP 的公网入口输入密码。

```sh
sudo chmod -R a+rX /srv/paperdesk
{
  sed '/^server {$/,/^}$/!d' deploy/proxy-https.conf | sed '/^}$/q'
  sed -e 's/listen 80;/listen 443 ssl;/' \
      -e 's/server_name _;/server_name pdf.example.com;/' \
      -e '/server_name pdf.example.com;/a\
    ssl_certificate /etc/letsencrypt/live/pdf.example.com/fullchain.pem;\
    ssl_certificate_key /etc/letsencrypt/live/pdf.example.com/privkey.pem;\
    ssl_protocols TLSv1.2 TLSv1.3;' "$SITE"
} | sed "s/pdf.example.com/$DOMAIN/g" | sudo tee /etc/nginx/conf.d/paperdesk.conf >/dev/null
sudo nginx -t && sudo systemctl reload nginx
sudo certbot renew --dry-run
```

检查系统已有的续签定时器和成功续签后的 reload 钩子。若证书目录含后缀，请按 `sudo certbot certificates` 显示的真实路径调整。站点认证由 server 块统一处理，不要只保护首页。参考 [Nginx 密码访问模块](https://nginx.org/en/docs/http/ngx_http_auth_basic_module.html)。

## 4　Docker Compose 与 NAS

容器仅绑定宿主机 `127.0.0.1:8787`，外部设备通过宿主机 HTTPS 入口访问。以下命令选择一个模式，不要同时启动两个。初次部署需要 Docker Compose v2 和拉取 Nginx 镜像的网络条件。静态文件以只读方式挂载。

公开模式使用以下命令。

```sh
docker compose -f deploy/compose.yaml up -d
docker compose -f deploy/compose.yaml exec web nginx -t
```

密码模式先生成供容器读取的凭据文件，保存在站点目录外。示例使用官方 Nginx Alpine 镜像的 nginx 用户组，请核实实际 GID。已有账户文件时去掉 `-c`。

```sh
htpasswd -cB deploy/paperdesk.htpasswd paperdesk
NGINX_GID=$(docker run --rm nginx:stable-alpine id -g nginx)
sudo chgrp "$NGINX_GID" deploy/paperdesk.htpasswd
sudo chmod 640 deploy/paperdesk.htpasswd
docker compose -f deploy/compose.private.yaml up -d
docker compose -f deploy/compose.private.yaml exec web nginx -t
```

宿主机运行 Nginx 的情况，按第 3 节取得证书后，改用下方代理配置。此时由容器管理静态文件和站点密码，宿主机只做 TLS 和转发。

```sh
sed "s/pdf.example.com/$DOMAIN/g" deploy/proxy-https.conf | sudo tee /etc/nginx/conf.d/paperdesk.conf >/dev/null
sudo nginx -t && sudo systemctl reload nginx
```

NAS 可在容器管理器中部署 Compose 项目，保留整个部署目录结构。把 NAS 的 HTTPS 反向代理目标设为宿主机的 `127.0.0.1:8787`，转发 Authorization 请求头，关闭对密码站的代理缓存。若代理也在容器中，两个容器应使用同一私有网络并通过服务名访问 `web:80`，不要在代理容器里使用宿主机的 localhost。没有域名时可先通过 SSH 端口转发在自己电脑试用。

```sh
ssh -N -L 8787:127.0.0.1:8787 user@your-vps
```

在本机浏览器打开 [本地隧道](http://127.0.0.1:8787/)。手机访问要使用受信任的 HTTPS 地址，手机的 127.0.0.1 指向手机本身。

## 5　上线核对与更新

将示例域名替换成你的站点。密码不要写进命令或截图。

```sh
curl -I https://pdf.example.com/
curl -I https://pdf.example.com/app.js
curl -I https://pdf.example.com/engine/vendor/mupdf-wasm.wasm
curl -I -u paperdesk https://pdf.example.com/engine/vendor/mupdf-wasm.wasm
```

- 公开站前三条应为 200。密码站无凭据时前三条均应为 401，最后一条输入正确密码后应为 200，WASM 类型为 `application/wasm`。请在新的隐私窗口复核访问控制。HTTP Basic 的认证可能在浏览器会话中持续，公共电脑使用后请关闭所有隐私窗口。
- 无法加载引擎时先检查 WASM 是否误返回 HTML、JS 类型、CSP 和代理缓存。保留模板里的 `worker-src 'self'` 和 `'wasm-unsafe-eval'`，避免第三方脚本注入、自动改写 JS 和跨版本混用。
- 在网络面板中核查导入、编辑和下载。只应有同站程序资源和上述访问 IP 查询，无上传文档的 POST 请求。手机测试选择照片、裁剪、旋转和另存。公开版应可离线打开示例，私密版不会注册离线缓存。
- 更新时保留上版 ZIP、凭据文件和服务器配置。先在新目录展开完整站点，核对后整体切换。在 Cloudflare 可回退到上一个部署，VPS 切回旧目录。保存文档并关闭全部旧标签页，再重新打开以激活新的离线版本。清理站点缓存前务必先下载文档。

以上模板在本地验证的范围见 [测试记录](VALIDATION.md)。交付时未改动任何 VPS、NAS、域名或 Cloudflare 账户。
