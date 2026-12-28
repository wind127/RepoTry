# RepoTry v0.1 技术设计

本文描述计划中的 Windows 10 22H2 / Windows 11 x64 桌面版，尚未实现。首版要让用户在离线时回答三个问题。这个仓库试过吗？当时测的是哪次提交？本地哪一份工作目录还需要保留？

用户明确选择本机目录后，RepoTry 才能只读索引。粘贴 GitHub 地址只查本地记录。用户在应用外完成克隆、安装、测试和移除，应用负责记录、预览和复核。首版无账号、AI、同步、远端校验或通用命令执行入口。独立的静态演示只用样例数据，不接触磁盘索引，也不打入桌面安装包。

## 进程与信任边界

React 和 TypeScript 负责交互，Tauri 2 承载本地页面，Rust 管理目录授权、扫描、Git 探针、查询和导出。复用系统浏览器引擎可以缩小安装包，部署时需检查 [WebView2 运行时](https://v2.tauri.app/distribute/windows-installer/#webview2-installation-options)。SQLite 支持本地事务、关联查询和单机备份，比逐仓保存笔记更适合跨副本检索。首版接受单写入队列的限制，不提供后台常驻服务。

按 [Tauri 权限模型](https://v2.tauri.app/security/capabilities/)只向主窗口开放必要接口。前端不能提交任意文件路径、SQL 或程序参数。禁止远程页面和外部资源加载，仓库名、分支、命令及笔记均按纯文本显示。即使仓库内含操作指令，应用也不会自动采纳。

## 数据与身份

所有表用内部 ID 关联。时间存 UTC，显示时转换到本地。试用记录保存在用户选定的仓库外数据目录，允许放在非系统盘。拒绝与扫描根目录重叠的位置。工作目录消失不会级联删除试用记录。

| 实体 | 关键字段和约束 |
| --- | --- |
| Source | 逻辑来源、显示名、匹配键及人工确认的别名。匹配键允许重复 |
| Checkout | 来源、授权根、相对路径、卷和目录文件 ID、首次及最近见到的时间、当前状态、用户保留标记 `keep`。复扫不改标记，同路径新目录不继承 |
| Trial | 来源、可空的副本 ID、时间、目的、完整提交 SHA 或未知、当时的修改状态、运行时、样例集与最小失败样例、脱敏命令、预期与实际结果、结论、理由、复测触发条件和下一步 |
| Observation | 扫描批次、副本、目录身份、Git 证据、各类字节数、覆盖范围、失败原因 |
| Review | 选中的副本、预览依据、阻断原因、前后两次观测及各卷可用空间 |

新建待继续记录只要求目的，其他结论需理由，有条件复测还需触发条件。三个状态独立维护。试用结论为 `pending` 待继续、`adopt` 采用、`pass` 放弃或 `revisit` 有条件复测。目录状态为 `present`、`missing` 或 `unknown`。预览为 `blocked`、`unknown` 或 `review`。放弃某个版本不代表可以移除目录，采用某个版本也不代表所有副本都要保留。

### 地址命中只产生候选

1. 识别 [GitHub HTTPS 和 SSH 地址](https://docs.github.com/en/get-started/git-basics/about-remote-repositories)，支持 `owner/repo` 简写以及 [Git 文档中的 SSH URI 和 SCP 风格写法](https://git-scm.com/docs/git-clone#_git_urls)。SSH 用户限定为 `git`。仅接受精确主机、标准端口与两段合法路径。拒绝密码、查询串、片段、编码分隔符和路径穿越。原始地址不落库、不写日志。
2. 去掉尾斜线和一层 `.git`，将主机、所有者和仓库名按 ASCII 小写生成搜索键，另存保留大小写的显示名。各 remote 独立标注，优先展示 origin。仅 upstream 相同的两个 Fork 仍分开。无 remote 时先建本地记录。
3. 展示候选来源下全部副本和离线历史。地址复用、[改名](https://docs.github.com/en/repositories/creating-and-managing-repositories/renaming-a-repository)、别名或多个匹配均不能证明同一身份。由用户确认关联，保留原关联以便撤回。相同目录名、相同 SHA 都不足以合并两个来源。

同一路径的目录 ID 改变时创建新候选，旧记录保留。跨卷移动、文件 ID 不可用或曾经缺失后重新出现都要复核。试用时冻结 SHA，复扫只更新当前观测。两者不同标注「不同提交」，不推断新旧顺序。任何一方未知都显示「无法比较」。即使 SHA 相同，未提交的改动和环境差异也可能改变结果。

## 只读扫描与 Git 证据

通过原生选择器授予本地目录访问权。拒绝网络位置及设备路径。按目录句柄逐层枚举，检查最终位置与卷身份，不用字符串前缀判断边界。跳过符号链接、联接点等[重解析点](https://learn.microsoft.com/en-us/windows/win32/fileio/reparse-points)，不唤醒离线文件。遇到拒绝访问、目录被替换或取消授权时停止相应分支，标出未覆盖范围。

默认仅由 Rust 限量解析常规 `.git` 目录中的 HEAD、直接引用、packed-refs 和本地 remote 字段。禁用配置包含、变量展开及外部路径引用。按 [Git 仓库布局](https://git-scm.com/docs/gitrepository-layout)识别 `.git` 指针文件、关联 worktree、子模块和共享对象库。分别列出副本，不沿指针越出授权范围。无法独立判断的共享关系阻断整目录移除预览。

[Git 的安全说明](https://git-scm.com/docs/git#_security)指出不可信的 Git 元数据可触发命令执行。选中目录不代表信任其配置。仅在用户单独确认某个普通副本的元数据可信后，才允许使用已核对来源和版本的 Git for Windows。身份或配置变化后重新确认。

- 使用受信安装位置的程序和固定参数，不经 shell。隔离继承的 Git 环境、系统和用户配置，禁用 hooks、fsmonitor、交互、协议和按需拉取。拒绝[过滤器](https://git-scm.com/docs/gitattributes)、配置包含、外部对象库及未识别的执行设置。缺少所需选项或所有权检查失败时退出探测，不绕过检查。
- 用 [`--no-optional-locks` 和 `--no-lazy-fetch`](https://git-scm.com/docs/git) 配合 [`status --porcelain=v2 -z`](https://git-scm.com/docs/git-status) 检查暂存、修改、冲突和未跟踪文件，另列被忽略内容。查本地各分支、stash 和远端跟踪引用，检查只在本地可见的提交。无上游、浅历史、探针超时或输出截断均保留未知。跟踪引用只是上次本地记录，无法证明远端已有备份。

## 占用、预览与复扫

按 Git 元数据、依赖、构建产物和其他文件互斥分类，嵌套仓库单列，不重复汇总。目录名仅供分类。分别累计[逻辑长度与分配大小](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_standard_info)，在同一批次按[卷和文件 ID](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_id_info)去重。硬链接有其他引用、稀疏文件、压缩文件及身份不明的条目单列不确定量。读取不全时只报已测部分，不把缺失值填成零。

每个副本独立预览，先列所有原因，再按下表从上往下取首个命中状态。

| 状态 | 触发条件 |
| --- | --- |
| `blocked` | 用户标记保留、存在本地改动或独有提交、未跟踪或被忽略的内容尚待核对、stash、嵌套仓库或共享布局 |
| `unknown` | 没有充分证据，包括未授权探针、访问不全、观测过期或无法确认历史 |
| `review` | 已完成检查且未发现上述问题，仍需人工检查本地配置、忽略文件与备份 |

预览没有删除按钮。用户在外部操作后发起复扫。只有原卷在线、父目录可读且确认路径不存在，才记为 `missing`。断盘、失权或路径被替换单独提示。并列展示已索引目录的占用变化与[该卷对当前用户的可用空间变化](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-getdiskfreespaceexw)。回收站、同卷移动和其他进程写入都可能影响结果，不承诺具体释放量。应用只能恢复已备份的记录，无法找回源码、环境或未提交的工作。

## 接口、性能与交接

| Rust 接口草案 | 结果 |
| --- | --- |
| `pick_root() → root_id`、`scan(root_id) → job_id` | 原生选目录，异步报告进度，允许 `cancel(job_id)` |
| `search(text, filters)` | 按来源键、目的、命令、结果、结论和下一步分页查找，同目的按试用时间倒序，包含已缺失副本的记录 |
| `save_trial(draft)`、`export_md(trial_id, include_commands=false)` | 先预览脱敏内容，确认后分别保存记录或导出 Markdown |
| `set_keep(checkout_id, keep)`、`compare(trial_id, target)` | 仅用户能变更保留标记。目标可为当前副本或手填条件。先区分目的，再依次判断证据不足、已知差异和已记录条件一致 |
| `preview(checkout_ids)`、`recheck(review_id)` | 分副本返回依据、观测时间、未检查项及前后差量 |

每卷限制并发，分批写入带批次号的暂存表。取消、崩溃或磁盘写满时保留上一份完整观测，禁止据不完整批次推断目录消失。缓存只加速历史展示，明确扫描时间。单靠父目录修改时间无法判定深层文件未变，预览和复核均重新遍历目标。扫描前后若 HEAD、索引或目录身份变化，本轮结果标为未知。普通扫描无法保证整个文件系统处在同一时刻的状态。

用户手填环境和命令。保存前在内存中遮盖凭据、私有地址及本机路径，提示人工复核漏项。离线交接默认只带所选试用的必要字段，标明历史 SHA、未验证项与复测条件。命令按代码块转义，导出时再次预览，不附原始日志或自动启动其他工具。SQLite 和导出文件均按明文管理。

## 迁移与验收

以 SQLite [`user_version`](https://www.sqlite.org/pragma.html#pragma_user_version) 管理版本。升级前停写，使用 [Backup API](https://www.sqlite.org/backup.html) 创建一致快照并检查完整性。事务内逐版迁移，核对外键及记录数后提交。失败回滚，保留原数据和快照。遇到更高版本只读提示，禁止自动降级。

在两个目标系统上使用临时合成仓库验收。覆盖一源多副本、同名 Fork、地址复用、旧 SHA、脱机搜索和中文交接。用带执行标记的恶意配置、联接点循环及拒绝访问目录验证无执行、无越界、无仓库写入。对比空闲与并发写盘、硬链接跨目录、移入回收站和拔盘时的报告。注入取消、断电、磁盘满及迁移失败，验证历史结论仍可读，缺失证据时绝不显示 `review`。
