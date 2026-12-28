[English](README.md) · [简体中文](README.zh-CN.md)

# RepoTry

经常下载 GitHub 项目做选型？再贴一次仓库链接，就能找回上次测试的版本、失败原因和下一步，即使本地目录已经移走。

**当前是交互原型。** 离线演示采用虚构仓库，Windows 桌面版尚在设计中。

![同一条仓库链接找回两次试用。最近一次有两张表格失败，下一步优先复测 04 和 07。](assets/trials-zh.png)

## 快速开始

```text
请按 https://github.com/wind127/RepoTry 的快速开始在本机运行离线演示，模拟移走 papergrid 目录后用同一链接找回记录，返回试用次数和优先复测的两个样例编号。
```

右键将[单个 HTML 文件](https://raw.githubusercontent.com/wind127/RepoTry/main/demo/index.html)另存为本地文件，用启用了 JavaScript 的现代浏览器打开，点击 **简体中文**。无需服务器、账号、API Key 或安装程序。

也可以在空目录下使用 Git 和 PowerShell 运行以下命令。

```powershell
git clone --depth 1 https://github.com/wind127/RepoTry.git
Set-Location RepoTry
Invoke-Item ./demo/index.html
```

1. 打开 **papergrid**，展开 **上次试用**。比较两次结果，第一次 10 张表格通过 6 张，第二次通过 8 张。
2. 选择 **占用与风险 → 模拟目录已移走**。样例索引从 4.0 GiB 降至 1.5 GiB，实际释放的磁盘空间仍然未知。
3. 保持链接不变，点击 **查找记录**。应看到 **2 次试用**、**仅有记录**，优先复测 **04 和 07**。点击 **生成交接记录** 预览 Markdown。
4. 切换到 **pixelpress**，未提交的补丁会阻止模拟移走。点击 **重置演示** 或刷新页面恢复初始数据。

只能搜索三个内置样例。页面不联网、不扫描目录、不修改文件。样例命令仅作展示，浏览器限制剪贴板访问时可手动复制。

## 想验证什么

[try](https://github.com/tobi/try) 能快速开始一个实验，[dev-cli](https://github.com/daviddwlee84/dev-cli) 已能搜索试用历史并管理目录，[Handoff-CLI](https://github.com/kdev1966/Handoff-CLI) 能跨提交交接上下文。源码移走之后，判断一项测试是否值得再跑，还需要花多少工夫？

RepoTry 计划按用途、版本和环境分开保存历次结果。同一个工具可能适合提取正文，却保不住表格版式。下次再看到链接时，即使换了一个 Agent，也能先从上次失败的两个样例开始。

计划中的 v0.1 Windows 桌面版将索引选定目录，用独立 SQLite 数据库保存记录，比较测试条件，预览风险，并在外部操作后复扫空间。首版不克隆、不删除、不执行仓库命令、不调用 AI 服务。试用记录无法恢复未提交的工作。

## 项目文档

| 文档 | 内容 |
| --- | --- |
| [产品功能](docs/product.zh-CN.md) | 核心流程、版本比较、首版与后续边界 |
| [竞品与差异化](docs/landscape.zh-CN.md) | 六个项目、源码依据和对照任务 |
| [技术方案](docs/architecture.zh-CN.md) | Rust、Tauri、SQLite、目录身份和 Git 信任边界 |
| [开发计划](docs/plan.zh-CN.md) | 六周排期、缓冲时间、十二个验收场景和试点标准 |

可选用 Node.js 22 执行 `node --test tests/demo.test.cjs` 检查演示逻辑。这组测试仅覆盖原型。

[MIT 许可证](LICENSE)
