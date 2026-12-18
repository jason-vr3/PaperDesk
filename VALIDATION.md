# 版本验证

2026-12-18 在 Windows 10 x64 19045 上使用合成样例验证，作者另已反馈三个版本使用正常。下表区分本机检查与尚需在目标设备上确认的情况。

| 版本 | 已完成 | 仍待目标环境确认 |
| --- | --- | --- |
| [Desktop v2.0-beta.2](v2-desktop/VALIDATION.md) | 48 项测试，100%、125%、150%、175%、200% 各 10 项布局检查，121 页样例，免安装包诊断与导出 | Windows Server 2016 实机和不同系统补丁组合 |
| [Native v3.0-beta](v3-native/VALIDATION.md) | WPF 自检 32 项，包括 110 页往返、旋转、裁剪、压缩、文字与导出检查 | Windows Server 2016 实机与不同桌面组件组合 |
| [Web v4.0-beta](v4-web/VALIDATION.md) | Chrome 和 Edge 各 83 项引擎检查，120 页样例，模拟手机触控与桌面界面，本机 Nginx 和 Worker 模拟测试 | 实体手机与相机、Cloudflare 线上环境、Docker / NAS、公网证书 |

## 发布前复核

从待发布源码重新运行桌面版测试、原生版构建与自检、Web 引擎与 Worker 测试。网页公开包、部署套件和源码包重新构建后与本次交付的 SHA-256 一致。Windows 包以实际发布文件的校验值为准，构建时间和环境可能改变二进制结果。

本次[发布页](https://github.com/jason-vr3/PaperDesk/releases/tag/2026.12.18)附七个 ZIP 的 SHA-256 清单。桌面程序未经代码签名。页数样例用于功能验证，实际容量受设备内存、图片分辨率和文件结构影响。

[v1.1 历史验证记录](v1-legacy/VALIDATION.md)
