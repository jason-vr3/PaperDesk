# 参与贡献

欢迎通过 [Issues](https://github.com/jason-vr3/PaperDesk/issues) 反馈问题和建议。请注明版本、系统、复现步骤、预期与实际结果。网页版请补充浏览器和部署方式。请使用自行制作的最小样例，隐去文件名、个人资料和站点信息。敏感问题请参阅[安全反馈](SECURITY.md)。

## 本地开发

在相应子目录执行命令。每个版本的 README 都列出了依赖与构建方式。

| 目录 | 环境 | 验证入口 |
| --- | --- | --- |
| [v2-desktop](v2-desktop/) | Windows x64、Python 3.12、虚拟环境 | `.\.venv\Scripts\python.exe -m unittest discover -v`，涉及布局再运行 `.\.venv\Scripts\python.exe scripts/check_scales.py` |
| [v3-native](v3-native/) | Windows x64、.NET Framework 4.6.2+、PowerShell | `.\build.ps1 -Check` |
| [v4-web](v4-web/) | Node.js 22.14+ | `node tools/archive.cjs` 与 `node tools/test-worker.mjs`，前端及引擎测试见[验证记录](v4-web/VALIDATION.md) |

`v1-legacy/` 保存历史源码。`.github/workflow-templates/windows-check.yml.example` 是可选的 Desktop 检查示例，默认不执行。

## 提交更改

- 每个 Pull Request 请说明涉及版本、用户可见变化和实际跑过的检查。页面处理改动请核对导出结果，界面改动请提供无隐私的截图。使用 AI 辅助时请说明范围并自行审查。
- 更新版本、命令或下载入口时，请同步更新对应的 README、验证记录和打包清单。发布前检查完整解压的成品和源码构建。
- 请勿提交个人文档、虚拟环境、测试输出、账号、凭据或私钥。保留原作者、第三方许可及对应源码信息。请确保有权按[相应版本的许可](THIRD_PARTY_NOTICES.md)提交贡献。
