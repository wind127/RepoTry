# 多项目构建之后，哪些文件可以回收？

同一个输出目录里，可能同时放着可重建的编译中间文件、排查故障要用的测试报告，以及刚签名、准备交付的安装包。清理前，开发者需要知道这些文件属于哪个仓库、有什么用途、哪些必须保留。对 RepoTry 最有价值的检验，是看它能否在每轮构建后减少人工核对，又保住交付物。

## 调研方法

2026-12-28 通过 GitHub 搜索公开仓库，用 GitHub API 核对 Star 数、提交和发布记录。下面是可复查的检索样例。先筛选高星项目，再降低门槛寻找直接覆盖 Windows 开发场景的工具。

```text
macos clean stars:>10000 pushed:>2026-01-01
node_modules stars:>300 pushed:>2026-01-01
build artifacts clean stars:>30 pushed:>2026-01-01
developer cleaner windows stars:>5 pushed:>2026-01-01
git repositories cleanup stars:>5 pushed:>2026-01-01
```

表中 Star 为查询时的快照。日期按 UTC 记录，指向功能改动、修复或正式版本，跳过仅修改文档、贡献者列表等提交。Mole 以 Windows 分支为准。以下能力来自项目文档、提交及发布说明，未安装或运行竞品。操作入口用于复查，部分工具执行清理时会永久删除文件。

## 七款工具的使用路径

| 工具 | Star | 实质更新 | 目标用户、演示和上手入口 |
| --- | ---: | --- | --- |
| [Mole](https://github.com/tw93/Mole) | 79,302 | [2026-12-27 运行 mise 时保留其缓存](https://github.com/tw93/Mole/commit/601dcf888cc7282ec27eb5c91bd1a94594a1973c) | 需要兼顾系统维护和项目清理的用户。按 [Windows CLI 示例](https://github.com/tw93/Mole/tree/windows#purge)用 Scoop 安装，运行 `mo purge --dry-run` 预览。可指定扫描目录并按项目选择，初始无勾选。正式执行 purge 会永久删除。 |
| [npkill](https://github.com/voidcosmos/npkill) | 9,859 | [2026-11-16 切换选项时清空旧选择](https://github.com/voidcosmos/npkill/commit/ca908483869c51ccf81dcde05a717c165b053785) | 经常切换 Node 项目的开发者。在项目父目录运行 `npx npkill`，按 README 示例筛选路径、查看详情和多选。默认扫描 Node 相关目录，还能切换配置查找其他构建产物。 |
| [Kondo](https://github.com/tbillington/kondo) | 2,643 | [2026-01-28 移除对 Python 虚拟环境的默认清理](https://github.com/tbillington/kondo/commit/1d351ca80b3d3adfad9bbe7db872c27359190210) | 维护多种技术栈的开发者。Windows 可用 `winget install kondo` 或安装 kondo-ui。README 展示如何指定多个项目目录，以及按最近修改时间筛出闲置项目。 |
| [dev-cleaner](https://github.com/jemishavasoya/dev-cleaner) | 382 | [2026-09-07 合入旧版 Claude Code 清理功能](https://github.com/jemishavasoya/dev-cleaner/commit/f4cb7bd40a160e69239bfd6a8c32c95eb9afd2bc) | 需要一起处理 IDE 缓存和构建残留的用户。Windows 版提供 PowerShell 脚本，先用 `-Help` 查看参数。README 示范用 `-VsDir` 指定 .NET 项目目录，覆盖 `bin`、`obj` 和 `.vs`。 |
| [Jharu](https://github.com/riponcm/Jharu) | 97 | [2026-10-30 v1.0.0](https://github.com/riponcm/Jharu/releases/tag/v1.0.0) | 希望在桌面界面检查开发缓存和构建目录的用户。Windows 有 MSI 安装包。对照 README 的 Build folders 页面查看目录、项目活跃时间、风险和重建命令，选中的构建目录移入回收站。 |
| [dev-prune](https://github.com/Life-Experimentalist/dev-prune) | 13 | [2026-12-09 v1.25.0](https://github.com/Life-Experimentalist/dev-prune/releases/tag/v1.25.0) | 有大量闲置 Git 仓库、关心依赖能否重建的用户。可用 npm 安装，登记仓库后运行 `devp run --dry-run`。README 演示候选清单、跳过原因、锁文件校验和依赖恢复。 |
| [Kruftle](https://github.com/dizitart/kruftle) | 11 | [2026-12-15 v0.2.20](https://github.com/dizitart/kruftle/releases/tag/v0.2.20) | 维护多语言嵌套项目的开发者。从 Microsoft Store 或 Releases 安装，按手册选择父目录、检查工具链、预览项目清单。执行时优先调用 `dotnet clean` 等原生工具。 |

## 对 RepoTry 设计的影响

**先看 Jharu 和 Kruftle。** Jharu 对 `dist`、`build` 等目录结合忽略规则与构建命令判断，还会跳过正在使用的目录。Kruftle 支持嵌套项目，缺少 SDK 时才允许另行勾选直接删除的后备方案，检查 Git 跟踪状态并在执行前复核。按项目选择、图形界面、预览和回收站都已有先例。

**把保留原因写进预览。** [Kondo 的维护者](https://github.com/tbillington/kondo/pull/182)提到，用户有时会专门配置虚拟环境，重建成本很高。同样，发布目录即使被 Git 忽略，也可能有唯一的签名包。[Git 的忽略规则](https://github.com/git/git/blob/master/Documentation/gitignore.adoc)只说明如何对待未跟踪文件。需要分别检查[忽略状态](https://github.com/git/git/blob/master/Documentation/git-check-ignore.adoc)和[索引中的已跟踪项](https://github.com/git/git/blob/master/Documentation/git-ls-files.adoc)，并单独保护发布产物。

RepoTry 的设计假设是，Windows 开发者能在一个 C# / WPF 窗口内，按仓库和用途区分构建、测试、打包及发布文件。默认只预览。用户选中可回收项后，再核对路径、用途和保留原因，明确确认才送入回收站。父目录包含受保护文件时，整目录不能被一并移走。回收站不可用时停止，不能自动改为永久删除。

## 如何验证这个假设

1. **准备相同的工作区。** 用合成仓库放入已忽略的编译缓存、未忽略的手写文件、已跟踪的测试样本、待查的测试报告和签名包。让两个仓库都含有 `build` 目录，但只有一个需要清理。提前标出每项预期处理方式。
2. **比较同一任务。** 交替使用 RepoTry、Jharu、Kruftle 和 Mole 的预览功能，允许各自使用推荐配置。要求用户只选指定仓库的可重建文件。隔一轮构建后再做一次，记录首次配置和重复核对耗时、漏选与误选数。
3. **验证确认边界。** 在隔离样例中取消确认、在预览后加入发布包、模拟回收站不可用。检查文件是否原样保留。正常确认时，核对实际移入的条目和可恢复性，分开记录候选大小、移入量和磁盘可用空间变化。

如果重复核对并未更快，或首次配置成本抵消了节省的时间，就不能主张更省事。任一受保护文件被移动、跨仓库误选后仍执行、取消后发生写入或静默永久删除，都算安全验收失败。这些是拟议的对照测试，尚无实测结果。
