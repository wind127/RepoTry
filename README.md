[English](README.md) · [简体中文](README.zh-CN.md)

# RepoTry

If you try lots of GitHub projects, paste a repository URL to recall what failed, which revision you tested and where to resume, even after the local folder is gone.

**Interactive prototype.** The offline demo uses fictional repositories. The Windows app is in design.

![RepoTry finds two trials for the same URL. The latest result identifies two failed cases to retry.](assets/trials-en.png)

## Quick start

```text
Follow the Quick start at https://github.com/wind127/RepoTry, run the offline demo locally, simulate the papergrid folder disappearing, look up the same URL and report the trial count and two cases to retry.
```

Download the [single HTML file](https://raw.githubusercontent.com/wind127/RepoTry/main/demo/index.html) with **Save link as** and open it in a current browser with JavaScript enabled. No server, account, API key or installation is required.

With Git and PowerShell, you can also use a fresh directory and run:

```powershell
git clone --depth 1 https://github.com/wind127/RepoTry.git
Set-Location RepoTry
Invoke-Item ./demo/index.html
```

1. Open **papergrid** and expand **Previous trial**. Compare 6 of 10 tables with 8 of 10 on the second attempt.
2. Select **Storage review → Simulate folder gone**. The sample index drops from 4.0 to 1.5 GiB. This says nothing about actual disk space reclaimed.
3. Leave the URL unchanged and select **Find trials**. Expect **2 trials**, **Record only**, and cases **04 and 07**. Select **Prepare handoff** to review the Markdown.
4. Try **pixelpress**. An uncommitted patch blocks the simulation. **Reset demo** or reload to start over.

Only three built-in examples are searchable. The page makes no network requests, scans no folders and changes no files. The sample command is illustrative. Clipboard access may require manual copy.

## What we want to test

[try](https://github.com/tobi/try) helps you start an experiment. [dev-cli](https://github.com/daviddwlee84/dev-cli) can already search trial history and manage folders. [Handoff-CLI](https://github.com/kdev1966/Handoff-CLI) tracks context across Git revisions. How much effort does it take to decide whether to repeat a particular test when the checkout is gone?

RepoTry will keep separate results for each purpose, revision and environment. One project might work for extracting plain text and fail at table layout. A previous failure should point you to a small retest, even if another agent takes over.

The planned v0.1 Windows desktop app will index selected folders, store trials separately in SQLite, compare test conditions, preview risks and recheck space after external changes. It will not clone, delete, run repository commands or contact an AI service. A saved result cannot restore uncommitted work.

## Project documents

The detailed design is in Simplified Chinese.

| Document | What it covers |
| --- | --- |
| [Product](docs/product.zh-CN.md) | Main workflow, version comparison and scope |
| [Alternatives](docs/landscape.zh-CN.md) | Six projects, source checks and comparison tasks |
| [Architecture](docs/architecture.zh-CN.md) | Rust, Tauri, SQLite, folder identity and Git trust boundaries |
| [Development plan](docs/plan.zh-CN.md) | Six working weeks, contingency, twelve acceptance scenarios and pilot criteria |

To check the sample logic with Node.js 22, run `node --test tests/demo.test.cjs`. These tests cover the prototype only.

[MIT license](LICENSE)
