# 再次打开一个仓库时，能找回上次的试用结论吗？

一个月前试过三个同类项目。今天又看到了其中一个的链接，代码目录可能还在，也可能早已清走。此时最有用的答案是上次为什么试它、哪个版本卡在哪一步、这次是否值得重跑。RepoTry 需要先证明自己能让人更快做出这个决定。

## 调研范围

2026-12-28 查询 GitHub。先用 Star 和推送日期寻找活跃工具，再取消 Star 门槛查找直接解决同一问题的项目。可在 GitHub 仓库搜索中复查以下查询。

```text
"fresh directories" stars:>100 pushed:>2026-01-01
"temporary experiments" stars:>100 pushed:>2026-01-01
node_modules stars:>300 pushed:>2026-01-01
"task and worktree" pushed:>2026-12-01
```

Star 取自查询时的仓库页面。更新日期按 UTC 记录，链接指向核实过的近期功能、修复或构建改动。推送时间仅用于筛选。以下判断来自公开文档和源码，尚未进行安装实测或用户测试。

| 项目 | Star | 实质更新与依据 | 适用场景、演示和上手入口 |
| --- | ---: | --- | --- |
| [try](https://github.com/tobi/try) | 4,086 | [2026-08-13 支持原生编译](https://github.com/tobi/try/commit/b031dc2e03916afafab842744278a702c46f9049) | 经常做小实验的开发者可看 README 的终端演示。安装 `gem install try-cli` 并初始化 Shell 后，用 `try <URL>` 创建带日期的目录，再按关键词和最近访问找回。 |
| [try-rs](https://github.com/tassiovirginio/try-rs) | 293 | [2026-11-26 修复切换目录后的提示符刷新](https://github.com/tassiovirginio/try-rs/commit/ea458e32b9fdf0125e0f7d59eaffad5cc079c138) | Windows 用户可从 Releases 获取程序，加入 PATH 后运行 `try-rs <URL>`。按 README 的快捷键示例预览文件、查看磁盘面板或打开编辑器。 |
| [npkill](https://github.com/voidcosmos/npkill) | 9,859 | [2026-11-16 修复切换选项后保留旧选择的问题](https://github.com/voidcosmos/npkill/commit/ca908483869c51ccf81dcde05a717c165b053785) | 磁盘吃紧时，可在项目父目录运行 `npx npkill`。README 示范了筛选、详情和多选。默认扫描 Node 相关目录，其他配置可覆盖更多构建产物和缓存。 |
| [dev-cli](https://github.com/daviddwlee84/dev-cli) | 0 | [2026-12-18 增加多仓库目录和重复克隆检查](https://github.com/daviddwlee84/dev-cli/commit/c5f756357b4988462b4dd13a210a24e5ea410f23) | 适合跨仓库管理任务、试验和工作树。README 有任务列表示例及 Windows Scoop 安装步骤。用 `dev try --clone <URL>` 开始，再从终端界面的 TRY 页管理试用。 |
| [Handoff-CLI](https://github.com/kdev1966/Handoff-CLI) | 8 | [2026-10-19 增加工具适配](https://github.com/kdev1966/Handoff-CLI/commit/c3c44abaf00c1e3f7e499a60ce7d017d09685825) | 面向跨 Agent 接力的开发者。按 README 配置后用 `handoff show` 查看最近的交接，用 `handoff where` 核对项目归属。它已经记录提交并提示分歧。 |
| [GitSession](https://github.com/vasilytoosilly/GitSession) | 0 | [2026-11-25 v2.0](https://github.com/vasilytoosilly/GitSession/commit/734195df00ac0f80cd201baea2d7789a62d5290e) | Windows 用户下载发布目录后从菜单选择临时仓库或受保护仓库。README 有终端菜单预览。它也会在清理前检查本地改动。 |

## 有哪些实际需求

[GitHub 社区的讨论](https://github.com/orgs/community/discussions/216620)中有人专门用 Markdown 记录收藏某个仓库的理由。[Codex 的目录迁移反馈](https://github.com/openai/codex/issues/11022)说明路径变化可能让人失去任务入口。[Orca 用户的经历](https://github.com/stablyai/orca/issues/19962)说明另一个 Agent 可能仍需要已移除目录里的本地文档。这三类反馈支持保留用途、独立索引和清理前核对。它们无法证明同一个人需要全部功能，更不能据此估算用户规模。

## 最值得对测的是 dev-cli

它已经能把目录、历史、空间和任务放在一起管理。仅按 Star 选对手会漏掉这条最接近的使用路径。

- **记录与查找**　[Try 命令](https://github.com/daviddwlee84/dev-cli/blob/599ab665ccf25971bd90b1b14e2958fe47af4aba/internal/cli/tries.go)可用 `mark` 更新一条摘要并加标签。[搜索字段](https://github.com/daviddwlee84/dev-cli/blob/599ab665ccf25971bd90b1b14e2958fe47af4aba/internal/experiment/service.go#L161-L170)包含来源 URL、远端标识、笔记和路径。仓库还可另存多条 Markdown 笔记。
- **历史与占用**　`dev tries list --all --sizes` 可列出历史记录，并为可测的目录统计工作区及 Git 数据的逻辑大小。共享对象、硬链接和回收站都会影响可用空间，列表数字不能直接当作能腾出的容量。
- **归档与恢复**　归档会把目录移到本机的隐藏存储区，之后可以恢复。若已移入系统回收站，需要先从系统取回目录，再由工具[核验并重新关联](https://github.com/daviddwlee84/dev-cli/blob/599ab665ccf25971bd90b1b14e2958fe47af4aba/internal/cli/tries_delete.go#L212-L240)。保留历史也不等于备份了未提交的修改。
- **工作进度**　[任务视图与存储说明](https://github.com/daviddwlee84/dev-cli/blob/599ab665ccf25971bd90b1b14e2958fe47af4aba/README.md)覆盖任务状态、下一步和上下文。对测时应允许用户利用这些字段，不能只拿一个目录名做比较。

因此，支持 Windows、按日期建目录、按 URL 搜笔记、标记下一步、统计占用和归档恢复，都不足以单独说明为什么要换工具。可以借鉴 try 的短入口、try-rs 的预览和 npkill 的占用明细，把演示时间留给第二次访问。

例如，开发者第一次为了评估导入功能克隆仓库，第二次为了验证修复又试了新版本。两次的发现都值得保留。若只显示最近一次编辑的笔记，旧版失败的原因容易丢失。若只列出两个同名目录，读者仍要逐个打开才能判断哪个版本值得继续。

## 用同一组试用记录检验差异

**待验证的假设**是，用户再次粘贴链接时，直接显示按版本区分的历次结论和下一步，能让人少翻历史、少做一次无用的克隆。以下是对测设计，尚无实测结果。

1. **准备两次结果不同的试用。** 用合成仓库的两个提交。第一次记录“导入失败”，第二次记录“导入成功，待验导出”。另加一个同名但归属不同的仓库。两款工具使用相同信息，允许各自采用推荐的记录方式，分别计时。
2. **隔天只给仓库链接。** 让参与者找出第二次的版本、结论和下一步，再决定继续还是重拉。分别测试原目录仍在和仅保留记录两种情况。交替安排工具顺序，使用等价样例，避免第二轮直接背出答案。
3. **模拟空间告急。** 加入可再生成的依赖、未提交修改和未推送提交。要求指出哪些目录值得检查、哪些工作必须保留。只比较预览和判断，不执行删除。

记录从粘贴链接到答对三项信息的时间、额外操作数、无用克隆次数和首次记录耗时。若找回时省下的时间被填写记录抵消，或 dev-cli 同样容易找回，就应放弃“更省事”的主张。误配同名仓库、混淆版本或把本地独有工作列为可直接清理，均判为失败。
