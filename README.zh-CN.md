[English](README.md) · [简体中文](README.zh-CN.md)

# RepoTry

反复编译、测试后，Windows 磁盘快满了？按 Git 仓库查看构建产物和测试缓存占了多少空间，核对哪些目录受保护，再决定把哪些移入回收站。

[![RepoTry 实际界面展示 8 个示例仓库的开发产物、目录大小和保留原因](assets/workspace.png)](https://github.com/wind127/RepoTry/releases/tag/v0.1.0)

## 快速开始

```text
请按 https://github.com/wind127/RepoTry 的快速开始在 Windows 上下载并校验 EXE，只读扫描当前 Git 仓库，返回候选目录大小和保护原因，不执行任何回收操作。
```

**[下载 Windows x64 单文件程序 RepoTry.exe](https://github.com/wind127/RepoTry/releases/download/v0.1.0/RepoTry.exe)** · [SHA-256 校验值](https://github.com/wind127/RepoTry/releases/download/v0.1.0/SHA256SUMS.txt) · [版本说明](https://github.com/wind127/RepoTry/releases/tag/v0.1.0)

需要 .NET Framework 4.8 或更高版本，建议全机安装 Git for Windows 2.43+。找不到支持的 Git 时，只能查看，不能勾选。v0.1.0 下载版为中文界面，[从源码构建](#构建与验证)可使用简体中文和英文。EXE 未做数字签名，免安装，无需管理员权限、账号或 AI 服务。

在想检查的 Git 仓库中运行下方 PowerShell 命令。程序与 JSON 报告会放在新建的临时目录内，请确保临时目录在仓库外。

```powershell
$base = 'https://github.com/wind127/RepoTry/releases/download/v0.1.0'
$work = Join-Path $env:TEMP ("RepoTry-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $work | Out-Null
$exe = Join-Path $work 'RepoTry.exe'
$report = Join-Path $work 'report.json'
Invoke-WebRequest "$base/RepoTry.exe" -UseBasicParsing -OutFile $exe
$expected = ((Invoke-RestMethod "$base/SHA256SUMS.txt") -split '\s+')[0]
if ((Get-FileHash $exe -Algorithm SHA256).Hash -ne $expected) { throw 'SHA256 mismatch' }
$argsList = @('--scan', ('"' + (Get-Location).Path + '"'), '--report', ('"' + $report + '"'))
$job = Start-Process -FilePath $exe -ArgumentList $argsList -WindowStyle Hidden -PassThru -Wait
if ($job.ExitCode -notin 0,3) { throw "Scan failed ($($job.ExitCode))" }
$scan = Get-Content -LiteralPath $report -Raw -Encoding UTF8 | ConvertFrom-Json
$scan | Format-List repositories, logicalBytes, selectableBytes, warnings
$exe
```

最后一行是程序路径。在同一个 PowerShell 窗口查看占用最大的候选目录。

```powershell
$scan.items | Select-Object -First 1 | Format-List repository, directory, bytes, selectable, protection
```

如果 `selectable` 为 `False`，请查看 `protection` 里的保护原因。没有输出表示 `items` 为空，扫描没有找到候选目录。去掉 `Select-Object -First 1 |` 可查看全部候选。

摘要中的 `logicalBytes` 是逻辑大小，`selectableBytes` 是可勾选大小。只读命令行只接受新建的 JSON 文件。退出码 0 表示完成，3 表示需检查警告，2 表示参数错误，1 表示执行失败。

## 如何核对和回收

1. 双击程序，使用 **选择目录**（Browse）扫描本地固定磁盘上可信的 Git 仓库或项目父目录。也可粘贴路径后按 Enter。
2. 按项目、类型、路径或最近写入时间筛选，双击行查看详情和保护原因。默认不勾选。**全选筛选结果**（Select visible）只勾选当前视图中的可选项，之前勾选的项目跨筛选保留。
3. 先停止构建和测试。点击 **复核选择**（Review selection），核对所有路径，包括当前隐藏的选择。点击 **取消**（Cancel）可返回，逐项核实后再点 **确认移入回收站**（Move to Recycle Bin）。程序会逐项复查，跳过发生变化的目录。
4. 查看处理结果并复扫。需要恢复时进入 Windows 回收站，选择 **还原**（Restore）。能否恢复取决于系统设置。移入回收站通常不会立即释放磁盘空间。RepoTry 不会清空回收站。

## 检查哪些目录

| 工作环节 | 识别示例 |
| --- | --- |
| 安装依赖 | `node_modules` 需要清单和可识别的锁文件。Python 虚拟环境仅展示 |
| 构建与打包 | .NET 的 `obj`、Cargo 或 Maven 的 `target`、Gradle 的 `build` 和带 PyInstaller 规格文件的 Python 项目 |
| 反复测试 | `coverage`、`TestResults`、`.pytest_cache`、`__pycache__`、`.next/cache` |
| 保留发布包 | 识别到的 `dist`、`publish`、`releases`、`artifacts` 和 .NET 的 `bin` 目录受保护 |

可勾选目录必须被 Git 忽略，索引和 HEAD 中不能有对应文件。发现 `.repotrykeep`、链接、不可读项或敏感文件名时可阻断整个候选。要保留整个项目，可在仓库根放一个 `.repotrykeep` 文件。同一窗口多次扫描同一路径可比较识别总量的变化。

**源码版的嵌套仓库检查。** 建议选择最外层仓库作为扫描根目录。RepoTry 按最近一层仓库的忽略规则和大小写设置判断，再核对扫描范围内各级上层仓库的索引和 HEAD。只要有一层跟踪了目录中的文件，整个目录都会受保护。移入回收站前会重复核对。扫描根目录以上的仓库不在检查范围内。

**使用边界。** Git 忽略规则无法证明文件可以丢弃。请确认项目可信并做好备份。逻辑大小与实际磁盘占用不同。非标准目录可能漏识别或被保守拦截，操作期间并发改写仍有风险。程序不删除仓库，不清理全局缓存，不做云同步或无人值守删除。

## 构建与验证

在安装了 .NET Framework 4.8 和 Git for Windows 的 Windows x64 上使用 PowerShell。测试程序自建样例，默认不执行回收。

```powershell
./tools/build.ps1 -WithTests
./artifacts/RepoTry.Tests.exe
```

构建产物为 `artifacts/RepoTry.exe`。Windows 显示语言为中文时，桌面版默认使用简体中文，其他情况默认使用英文。也可在 PowerShell 运行 `$env:REPOTRY_LANGUAGE = 'zh-CN'` 或 `$env:REPOTRY_LANGUAGE = 'en'`，再从同一窗口启动 `./artifacts/RepoTry.exe`。该设置控制桌面界面，包括保护原因、回收确认和恢复说明。命令行 JSON 报告中的保护原因仍为中文。系统对话框和系统错误的语言由 Windows 决定。

详见[产品规则](docs/product.zh-CN.md)、[七款同类工具对照](docs/landscape.zh-CN.md)、[技术实现](docs/architecture.zh-CN.md)和[验收结果](docs/plan.zh-CN.md)。

[MIT 许可证](LICENSE)
