[English](README.md) · [简体中文](README.zh-CN.md)

# RepoTry

When builds fill your Windows drive, see how much space each Git repository uses for build artifacts and test caches, check which folders are protected, then choose what goes to the Recycle Bin.

[![RepoTry desktop scan showing 8 sample repositories, output sizes and protection reasons](assets/workspace.png)](https://github.com/wind127/RepoTry/releases/tag/v0.1.0)

## Quick start

```text
Follow the Quick start at https://github.com/wind127/RepoTry on Windows, verify the EXE checksum, run only a read-only scan of the current Git repository, and report candidate sizes and protection reasons without recycling anything.
```

**[Download RepoTry.exe for Windows x64](https://github.com/wind127/RepoTry/releases/download/v0.1.0/RepoTry.exe)** · [SHA-256](https://github.com/wind127/RepoTry/releases/download/v0.1.0/SHA256SUMS.txt) · [Release notes](https://github.com/wind127/RepoTry/releases/tag/v0.1.0)

Use .NET Framework 4.8 or later and a machine-wide Git for Windows 2.43+ installation. Without a supported Git installation, folders stay protected. The v0.1.0 download has a Chinese interface. [Build from source](#build-and-verify) for English and Simplified Chinese. The portable executable is unsigned. No account, administrator privileges or AI service required.

From the Git repository you want to inspect, run this in PowerShell. It creates a fresh temporary folder for the program and JSON report. Choose a temporary directory outside the repository.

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

The last line shows the executable path. In the same PowerShell session, inspect the largest candidate.

```powershell
$scan.items | Select-Object -First 1 | Format-List repository, directory, bytes, selectable, protection
```

If `selectable` is `False`, read `protection` to see why the folder is protected. No output is normal when `items` is empty. Remove `Select-Object -First 1 |` to see every candidate.

The summary shows total logical size in `logicalBytes` and selectable size in `selectableBytes`. The read-only CLI requires a new JSON file. Exit 0 indicates completion, 3 means check warnings, 2 indicates invalid arguments and 1 indicates an error.

## Review before recycling

1. Double-click the EXE. Use **Browse** (选择目录) to scan a trusted repository or its parent folder on a local fixed drive. You can also paste a path and press Enter.
2. Filter by project, output type, path or last write time. Double-click a row for details and protection reasons. All boxes start unchecked. **Select visible** (全选筛选结果) selects only eligible rows in the current view. Earlier selections remain active across filters.
3. Stop running builds and tests. **Review selection** (复核选择) lists every selected path, including hidden selections. Choose **Cancel** (取消) to go back. Choose **Move to Recycle Bin** (确认移入回收站) only after checking every path. The app rechecks each folder and skips changed items.
4. Review the results and rescan. If needed, open the Windows Recycle Bin and choose **Restore** when available. Recovery depends on Windows settings. Moving files there usually does not free disk space immediately. RepoTry never empties it.

## What gets checked

| Workflow | Examples |
| --- | --- |
| Install dependencies | `node_modules` requires a package manifest and recognized lockfile. Python virtual environments stay protected |
| Build and package | .NET `obj`, Cargo or Maven `target`, Gradle `build` and Python projects with PyInstaller specs |
| Test and iterate | `coverage`, `TestResults`, `.pytest_cache`, `__pycache__`, `.next/cache` |
| Preserve deliverables | Recognized `dist`, `publish`, `releases`, `artifacts` and .NET `bin` directories stay protected |

Git must ignore the directory and no matching files may be present in the index or HEAD. A `.repotrykeep` marker, links, unreadable entries or sensitive filenames can block a whole candidate. Place the marker at a repository root to protect that project. Repeated scans in the same session compare totals.

**Nested repositories in the source build.** Select the outermost repository as the scan root. RepoTry uses the nearest repository's ignore rules and case setting. It also protects files tracked in the index or HEAD of any enclosing repository within the scan. It repeats these checks before moving a directory. Repositories above the selected root are outside the scan.

**Limits.** Git ignore rules cannot establish that data is disposable. Review backups and trust the workspace before scanning. Logical sizes differ from allocated space. Unknown layouts can be missed or protected, and concurrent changes remain a risk. No repository removal, global cache cleanup, cloud sync or unattended deletion.

## Build and verify

Use PowerShell on Windows x64 with .NET Framework 4.8 and Git for Windows. The test harness creates its own fixtures. The default checks never recycle any items.

```powershell
./tools/build.ps1 -WithTests
./artifacts/RepoTry.Tests.exe
```

The build creates `artifacts/RepoTry.exe`. The desktop uses Simplified Chinese on Chinese-language Windows and English otherwise. To override the choice, run `$env:REPOTRY_LANGUAGE = 'en'` or `$env:REPOTRY_LANGUAGE = 'zh-CN'` in PowerShell and launch `./artifacts/RepoTry.exe` from that shell. This controls the desktop, including protection reasons, confirmation and recovery instructions. CLI JSON protection reasons stay in Chinese. Windows dialogs and system errors follow Windows language settings.

Detailed documentation in Chinese covers the [rules](docs/product.zh-CN.md), [seven alternatives](docs/landscape.zh-CN.md), [architecture](docs/architecture.zh-CN.md) and [test results](docs/plan.zh-CN.md).

[MIT license](LICENSE)
