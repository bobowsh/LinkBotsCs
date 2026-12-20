# LinkBotsCs

LinkBots 的 C# 轻量桌面版壳：一个 WinForms + WebView2 的 Windows 桌面程序，启动 DSH（DeepSeek Harness）的 Web 界面并承载显示。

- 参照 `E:\dsbot-work\CodeMate-dsh.VS2015` 的 DshHost / WebView2 做法（DshHost 拉起 DSH，WebView2 承载页面）。
- 完全独立：安装包自带一份 DSH 运行时（`node.exe` + `dsh-runtime`），不引入 Electron，也不依赖已安装的 LinkBots。
- 界面就是 DSH 自己的 Web 前端（和 Electron 壳 LinkBots 是同一个 DSH Web 界面）：profile 名 `linkbot`，默认 bundle 为 `@deepseek-ai/dsh-base` + `@deepseek-ai/dsh-web-app`。Electron 壳的 linkbot profile 里用户另装的插件（如 dsh-bots）在 LinkBotsCs 的数据目录里是独立的，需要时在 LinkBotsCs 的 linkbot profile 里照常安装。

## 前置条件

- Windows 10/11 x64
- Microsoft Edge WebView2 Runtime（Windows 11 / 新版 Edge 通常已带；安装包未内置 WebView2 Runtime，缺了会在启动时报错提示）
- 按当前用户安装、无需管理员（无 UAC 弹窗）：默认装到 `D:\LinkBots-cs`（`app\` 程序 + `data\` DSH home），卸载项与快捷方式写 HKCU / 当前用户；支持静默 `LinkBotsCs-Setup.exe /S`（`/D=D:\LinkBots-cs` 可改目录）和静默卸载 `uninstall.exe /S`

## 架构

```
LinkBots.exe (WinForms, WinExe；源码项目名仍是 LinkBotsCs)
  ├─ DshHost            启动 DSH CLI:  node bin.js --profile linkbot --port <p> --no-open
  │                     stdout 打印 `dsh web: http://127.0.0.1:<p>/?token=...`，从中读地址
  └─ WebView2           首次用带 token 的地址换 cookie，之后就是 http://127.0.0.1:<p>/
```

Electron 壳用 host.mjs + 进程间 IPC 拿到地址；这里直接跑同一个 DSH CLI（`@deepseek-ai/dsh/lib/bin.js`），
从 stdout 读那一行带 token 的地址，其余（profile、bundle、DSH home）完全一样。

## 目录

| 路径 | 作用 |
|---|---|
| `src/LinkBotsCs/` | WinForms 壳：`MainForm`（WebView2 窗口）、`DshHost`（拉起/停止 DSH）、`ShellPaths`（路径与运行时定位）、`DshVersion`（读运行时里的 DSH 内核版本）、`HostPort`（固定端口）、`DshOutput`（读 URL / 脱敏）、`ProfileBootstrap`（首次生成 linkbot profile）、`BootPage`（启动页） |
| `src/LinkBotsCs/boot/` | 启动页：Electron LinkBots `src/boot` 的 `boot.html`/`boot.css`/`boot.js`（原样）+ 壳补的 `boot-chrome.css`（boot 页上的窗口按钮/标题条 + 「正在启动」下方的 dsh 内核版本行）；启动期间由 WebView2 以 `https://linkbotcs.boot/boot.html` 显示 |
| `tests/LinkBotsCs.Tests/` | 自带的小测试 runner，`dotnet run --project tests\LinkBotsCs.Tests -c Release` |
| `lib/WebView2/` | WebView2 SDK 1.0.1108.44 的 Core/WinForms/WebView2Loader（与 CodeMate 用的同一份） |
| `assets/` | 应用图标：`LinkBotsCs.ico`（16/24/32/48/64/128/256 多尺寸）、设计源 `LinkBotsCs.svg`、512 母版 `LinkBotsCs-512.png` |
| `scripts/make-app-icon.py` | 由 512 母版重生成 `assets/LinkBotsCs.ico`（需 Pillow） |
| `installer/LinkBotsCs.nsi` | NSIS 安装包脚本（把 `runtime\` 一起装上） |
| `scripts/build.ps1` | `dotnet publish` 到 `dist\app` |
| `scripts/build-installer.ps1` | publish + 铺运行时（node.exe + dsh-runtime）+ 编译 NSIS 安装包 → `dist\LinkBotsCs-Setup.exe` |

## 应用图标

`assets\LinkBotsCs.ico` 是 LinkBots 的应用图标：Bots 面板的机器人脸设计（同 dsh-bots 的 icon.svg：白色机器人头 +
天线，蓝紫渐变圆角方块），尺寸 16/24/32/48/64/128/256 多张。

- exe：`LinkBotsCs.csproj` 的 `<ApplicationIcon>` → 资源管理器、任务栏、Alt+Tab 都显示它
- 窗口：`AppIcon.Load()` 读嵌入的同一份 .ico（`EmbeddedResource`，资源名 `LinkBotsCs.app.ico`），`MainForm.Icon` 用它
- 安装：`installer\LinkBotsCs.nsi` 用它设 `MUI_ICON`/`MUI_UNICON`（安装器/卸载器窗口），开始菜单/桌面快捷方式的 `IconFile` 指向 `app\LinkBotsCs.ico`（csproj 会把它复制到输出），卸载项 `DisplayIcon` 也指向 exe
- 重生成：改 `assets\LinkBotsCs.svg` → 导出 `assets\LinkBotsCs-512.png` → `python scripts\make-app-icon.py`

## 构建

```powershell
dotnet build LinkBotsCs.sln -c Release
dotnet run --project tests\LinkBotsCs.Tests -c Release
```

### 打安装包（含 DSH 运行时）

```powershell
powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
```

- 运行时默认取 `D:\LinkBots\app\resources\dsh-runtime`（LinkBots 已装好的那份，版本 0.2.2-rc.5），`node.exe` 默认取 PATH 上的 `node.exe`（需 >= 24.9）。
  可以用 `-RuntimeDir` / `-NodeExe` 指定别的路径。
- 产物：`dist\LinkBotsCs-Setup.exe`，默认装到 `D:\LinkBots-cs`：
  - `D:\LinkBots-cs\app\LinkBots.exe` 及依赖
  - `D:\LinkBots-cs\app\runtime\node.exe`
  - `D:\LinkBots-cs\app\runtime\dsh-runtime\...`（node_modules\@deepseek-ai\dsh 等）
  - `D:\LinkBots-cs\data\` —— DSH home（壳的默认 DSH_HOME；首次启动后放 profile、会话、凭据）
- 静默安装（无人值守、无弹窗）：`LinkBotsCs-Setup.exe /S`（默认就是 `D:\LinkBots-cs`；要换目录加 `/D=...`）；静默卸载：`D:\LinkBots-cs\app\uninstall.exe /S`（会先结束还在运行的 shell/host、重试删除；只装 app、不打包 *.pdb）
- 安装后程序完全独立：不再需要 LinkBots 或系统 Node。
- 运行时在打包前会先 `scripts\prune-dsh-runtime.mjs` + `scripts\patch-dsh-runtime.mjs`：
  - prune（照 LobsterAI）：删 `@deepseek-ai/libreoffice-kit-wasm`、`libreoffice-kit-win32-x64`（LibreOffice 不要了，Office 走 officecli）、`electron`/`electron-winstaller`、`*.map`/`*.d.ts`/README/CHANGELOG/测试目录、非本平台的 node-pty prebuild 与 `.pdb`；把 67 份嵌套的 `zod` 副本去重（236MB，根目录那份 zod 4.6.6 留着，同 LobsterAI 的 verifySharedZod）、删 `sherpa-onnx-*`（22MB，语音）和依赖图不可达的顶层包（electron-builder 工具链等，同 LobsterAI 的 `npm install --omit=dev`）；并给 `dsh-web-app\cordis.patch.yml` 加 `office-kit` / `skill-office` disabled。
  - 补丁（照 LinkBots）：LinkBots 给 dsh-runtime 打的「Windows 标题栏折叠后仍保留 56px 图标栏、并隐藏鲸鱼」补丁（搬自 `D:\LinkBots\backup\dsh-rail-patch-20261218-2225` 的两个脚本，已打过就跳过）。
- 安装包载荷是**一个 7z**（`dist\stage\payload.7z`）+ 自带 `7za.exe`：安装时用 7za 一次解压整个目录树到 `D:\LinkBots-cs`（NSIS 逐个小文件写很慢）；`ShowInstDetails nevershow` 不再刷屏。安装包 128.5MB → 73.8MB → 66.6MB（裁到 213MB 运行时后），装 18k 文件约 2 分钟以内（本机约 110-125s）。
- 出厂内容（`app\factory` + `app\officecli`，首次启动、全新 DSH home 时放进 `D:\LinkBots-cs\data`）：
  - plugins：@kadaliao/dsh-bots、dsh-screenshot、dsh-weknora-library（左侧栏「资料库」）、dshmarket（+ 其依赖 argparse / js-yaml / undici）
  - skills：editorial-diagram-system、grilling、pele-diagram、skill-creator、skillhub-cli、svg-to-visio（+ officecli 技能）
  - officecli：npm 包装 + `runtime\officecli.exe`；DSH Host 的 PATH 加 `app\officecli\bin`、`OFFICECLI_BIN` 指向 exe
  - 首次启动时 `ProfileBootstrap.Ensure(dshHome, FactorySeed.Bundles)` 把 factory bundle 写进 linkbot profile，`FactorySeed.Copy` 把 plugins 放 profile 的 node_modules、skills 放 `<dshHome>\skills`
  - 老安装（profile 已存在）也会补齐：`FactorySeed.Copy` 只补缺的文件、不覆盖已有文件（只补缺，不会升级已存在的同名插件文件），`ProfileBootstrap.MergeBundles` 把 profile 里还没有的 factory bundle 追加进去（保序、去重；读不了/写不了的 manifest 原样不动，不让启动失败；写盘先写临时文件再原子替换，不会留下半个 manifest）——否则后加的出厂插件（dsh-weknora-library）只会躺在 node_modules 里、永远不会被加载
  - weknora 的部署地址/凭据从启动进程的环境变量读：`WEKNORA_BASE_URL` / `WEKNORA_API_KEY` / `WEKNORA_TENANT_ID`（不设就用插件默认 `http://localhost:8080/api/v1` 且不带认证）

### 开发时直接跑（不装安装包）

把运行时放到程序目录的 `runtime\`，或者用环境变量指过去：

```powershell
$env:LINKBOTS_CS_RUNTIME_DIR = 'D:\LinkBots\app\resources\dsh-runtime'
$env:LINKBOTS_CS_NODE = 'D:\nodejs\node.exe'
dotnet run --project src\LinkBotsCs -c Release
```

## 环境变量

| 变量 | 含义 | 默认 |
|---|---|---|
| `LINKBOTS_CS_RUNTIME_DIR` | DSH 运行时目录（含 `node_modules\@deepseek-ai\dsh`） | `<exe 目录>\runtime\dsh-runtime`，再 `runtime\` |
| `LINKBOTS_CS_NODE` | node.exe 路径 | `<exe 目录>\runtime\node.exe`，再 PATH 上的 node.exe |
| `LINKBOTS_CS_APP_DATA` | 壳自己的状态目录（host-port.json、logs、WebView2 数据） | `%APPDATA%\LinkBotsCs` |
| `LINKBOTS_CS_DSH_HOME` | DSH home | 装到 `<root>\app` 时取同级 `<root>\data`（默认即 `D:\LinkBots-cs\data`）；否则 `%APPDATA%\LinkBotsCs\data` |
| `LINKBOTS_CS_WORKSPACE` | 默认工作区 | `<DSH home>\workspace` |

也兼容 Electron 壳的旧环境变量名：`LINKBOT_DSH_HOME`、`LINKBOT_WORKSPACE`、`LINKBOT_NODE`、`LINKBOT_RUNTIME_DIR`、`LINKBOT_USER_DATA`（分别对应上表 5 项）；两个都设时 `LINKBOTS_CS_*` 优先。

## 数据

| 项 | 位置 |
|---|---|
| 壳状态（端口、日志、WebView2 数据） | `%APPDATA%\LinkBotsCs\`（`host-port.json`、`logs\host.log`、`WebView2\`） |
| DSH home（会话、profile、凭据） | `D:\LinkBots-cs\data`（默认安装版；装在别的 `<root>\app` 时是同级的 `<root>\data`） |
| profile | `<DSH home>\profiles\linkbot`（首次启动按 LinkBots 的 bundle 自动生成） |

多开：可以同时开多个 LinkBotsCs（各自用自己的回环端口、都能载入界面）；它们共用 `%APPDATA%\LinkBotsCs` 下的
`host-port.json` / `logs\host.log` / `WebView2\`，其中 `host-port.json` 只记最后启动的那个端口。

## 与 Electron 壳 LinkBots 的关系

- 同一个 DSH Web 界面（同一个 `linkbot` profile 名和同一套 DSH bundle）；数据目录各自独立。
- 启动期间窗口显示 Electron 版 LinkBots 的启动页（`src/boot`：LB 标记 + LinkBot 标题 + 进度条 + 启动失败页），
  由 WebView2 通过虚拟主机 `linkbotcs.boot` 载入 `boot\boot.html`。
- 启动页在「正在启动 DSH…」下方多一行「dsh 内核 <版本>」：版本从实际运行时读取
  （`<runtime>\node_modules\@deepseek-ai\dsh\package.json`，读不到回退 `<runtime>\runtime.json`），不是写死的。
- 壳的职责一样：准备运行时 → 选固定回环端口 → 拉起 DSH Host → 开窗口加载带 token 的地址。
- 少了 Electron；多了自带运行时和 NSIS 安装包。
- 与 Electron 壳各用各的状态目录（`%APPDATA%\LinkBotsCs` vs `%APPDATA%\LinkBot`），互不干扰。
