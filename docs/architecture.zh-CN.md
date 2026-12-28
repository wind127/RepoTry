# RepoTry 0.1.0 技术说明

[首页](../README.zh-CN.md) · [产品规则](product.zh-CN.md) · [测试与计划](plan.zh-CN.md)

## 本地应用结构

Windows x64 单文件程序。使用 .NET Framework 4.8、C# 和原生 WPF。构建脚本直接调用 Windows Framework 编译器，将 XAML 与图标嵌入 EXE。无需 Node.js、WebView 服务、数据库和第三方 UI 运行库。使用会话内观测代替长期文件索引。旧版网页样例不参与构建。

| 文件 | 责任 |
| --- | --- |
| [Program.cs](../src/Program.cs) | 桌面入口、只读扫描入口、新建 JSON 报告 |
| [Main.xaml](../src/Main.xaml) 和 [Workspace.cs](../src/Workspace.cs) | 可排序明细、过滤、分组、复核窗口、异步扫描和 STA 回收线程 |
| [Model.cs](../src/Model.cs) | 每个产物目录的大小、文件数、最新写入时间、阻断原因、元数据签名 |
| [Scanner.cs](../src/Scanner.cs) | 遍历、识别项目依据、逐层检查、分类与单项目复核 |
| [GitGuard.cs](../src/GitGuard.cs) | 按仓库批量检查索引、HEAD、有效忽略规则 |
| [Recycle.cs](../src/Recycle.cs) | Windows Shell COM 操作、回调、取消与结果检查 |

## 界面取舍

2026-12-28 用 GitHub 查询 `topic:wpf stars:>5000 pushed:>2026-09-01` 和 `topic:fluent-design stars:>3000 pushed:>2026-09-01`。设计采用 UI UX Pro Max 的键盘焦点、对比度、确认和表格可读性指导。下列项目用于设计参考，界面代码为原生 XAML 实现，未引入其二进制或图标。

| 参考 | Star | 近期实质更新 | 借鉴的操作 |
| --- | ---: | --- | --- |
| [WPF UI](https://github.com/lepoco/wpfui) | 9,830 | [2026-11-16 修正窗口尺寸边框](https://github.com/lepoco/wpfui/commit/746ca36dcbc95b0dfeea7073d48b0000d7cf3783) | Wpf.Ui.Gallery 的左侧导航和控件状态，项目切换与操作分开 |
| [CompactGUI](https://github.com/IridiumIO/CompactGUI) | 9,787 | [2026-10-24 语言支持](https://github.com/IridiumIO/CompactGUI/commit/a71142fdc7945b51153862b7d2ba2ce4f46b5f03) | 按目录预览操作范围，先分析再确认 |
| [WinUI Gallery](https://github.com/microsoft/WinUI-Gallery) | 3,806 | [2026-12-17 v3.1.0](https://github.com/microsoft/WinUI-Gallery/releases/tag/v3.1.0) | 表格排序、行级信息和操作反馈 |

颜色辅助阅读，状态同时有文字。总览图只统计当前过滤结果，底栏统计所有勾选项。隐藏勾选有明确计数，确认窗口列出所有目标。键盘可用 Tab、空格、Enter 和 Esc。对话框默认焦点在取消或关闭按钮。

## 从目录到候选

1. 验证本地固定卷及路径各段。拒绝整盘、网络路径、设备路径、回收站、Git 元数据目录和重解析点。通过目录句柄核对最终路径，遍历时持有父目录句柄，跳过离线文件及可疑名称。
2. 以发现的 Git 仓库为范围。结合项目清单、锁文件和目录名分类。进入候选后单独汇总，候选内部的子目录不再重复列为新候选。发现嵌套版本库、硬链接或无法完整读取的内容时保护整项。
3. 用逻辑文件长度求和。对目录及子项按名称排序，记录文件系统身份、长度、属性、创建时间、写入时间和变更时间。用摘要比较两次元数据观测，避免读取全部构建产物。项目标记文件的名称、长度与时间也参与检查。摘要没有覆盖文件正文。
4. 同一仓库初扫共用一次 Git 批处理。只从 Git for Windows 的机器级注册位置或系统程序目录解析 Git，版本低于 2.43 或找不到程序时保护候选。拒绝部分特殊 Git 配置和共享工作树。子进程清理继承的 Git 环境变量，关闭可选写锁、全局配置、交互、文件系统监控及按需拉取。
5. [git ls-files](https://git-scm.com/docs/git-ls-files) 核对索引，[git ls-tree](https://git-scm.com/docs/git-ls-tree) 核对当前提交，捕捉已从索引移除但仍在 HEAD 中的路径。用 [git check-ignore](https://git-scm.com/docs/git-check-ignore) 的 NUL 分隔输入核对目录。任一步失败、错误输出、列表超过 32 MiB 或超时，相关候选保持不可选。Git 忽略是必要条件之一，并非所有被忽略的文件都能重建。

## 执行边界

用户确认后按顺序复查每个候选。重新发现所属项目、检测保留标记、内容与 Git 状态。路径、分类、签名、大小、计数或最新写入时间变化即跳过该项。系统操作错误则停止剩余队列。复核与系统移动之间仍有时间窗口，不能保证面对并发改写的原子性。用户应当暂停构建，仅处理可信的本地仓库。

系统回收通过 [IFileOperation](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nn-shobjidl_core-ifileoperation) 在 STA 线程逐项执行。采用[回收标志](https://learn.microsoft.com/en-us/windows/win32/api/shobjidl_core/nf-shobjidl_core-ifileoperation-setoperationflags)，在 PreDeleteItem 发现缺少回收标志、重试或路径异常时否决，检查 PostDeleteItem 的返回码、回收站对象和中止状态。没有第二条永久删除路径。系统策略、容量、文件锁和路径长度仍可能导致失败。遇到未确认结果时需同时核对原目录与系统回收站。

## 范围与限制

- 应用不会运行仓库中的构建命令或脚本。Git 本身会读取项目配置。此版本没有对恶意文件系统和不可信 Git 仓库提供安全沙箱。
- 默认不后台监控，不读取聊天记录，不上传数据。命令行报告需由用户指定仓库外的新 JSON 文件，按相对目录写入，不覆盖已有输出。
- 统计不扣除压缩、稀疏文件、重复硬链接或回收站占用。数值只能用于比较识别范围，不能当作实际可回收字节。未读项和长路径可能使部分目录不完整。
- 有保护项的目录整项保留。当前不会把混合输出中的个别文件挑出来，也不猜测任意 `tmp`、`temp` 或下载目录的用途。
