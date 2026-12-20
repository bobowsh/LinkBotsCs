# LinkBotsCs 验证记录（2026-12-19）

环境：Windows；dotnet SDK 8.0.405；WebView2 Runtime 158.0.4370.61；NSIS 3（`C:\Program Files (x86)\NSIS\makensis.exe`）。

## 1. 单元测试

```
dotnet run --project tests\LinkBotsCs.Tests\LinkBotsCs.Tests.csproj -c Release
→ 43 passed, 0 failed
```

## 2. 打安装包（含 DSH 运行时）

```
powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1
→ runtime: D:\LinkBots\app\resources\dsh-runtime   (DSH 0.2.2-rc.5)
→ node:    d:\nodejs\node.exe                      (v24.14.1)
→ dist\LinkBotsCs-Setup.exe  (448,641,073 bytes; install data 1,764,737,510 → 25.3% with zlib)
```

NSIS：默认安装目录 `D:\LinkBots-cs`；装 `app`（LinkBotsCs.exe 等）+ `runtime\node.exe` + `runtime\dsh-runtime\...`。

## 3. 静默安装 + 启动（真机走查）

1. `dist\LinkBotsCs-Setup.exe /S` → `D:\LinkBots-cs\LinkBotsCs.exe`、`D:\LinkBots-cs\runtime\node.exe`、
   `D:\LinkBots-cs\runtime\dsh-runtime\node_modules\@deepseek-ai\dsh\lib\bin.js` 都在。
2. 启动 `D:\LinkBots-cs\LinkBotsCs.exe`：
   - 进程树：`LinkBotsCs.exe` → `node.exe …\dsh-runtime\node_modules\@deepseek-ai\dsh\lib\bin.js --profile linkbot --port 6445 --no-open`
   - `%APPDATA%\LinkBotsCs\host-port.json` = `{"port":6445}`
   - `%APPDATA%\LinkBotsCs\logs\host.log`：`dsh web: http://127.0.0.1:6445/?token=<hidden>`
   - 窗口标题 `LinkBotsCs`，WebView2 载入 DeepSeek Harness 界面 `http://127.0.0.1:6445/`
   - 截图：`01-linkbotscs-window.png`（cua-driver `get_window_state` 抓的真机窗口）
3. 首次启动自动生成 `%APPDATA%\LinkBotsCs\data\profiles\linkbot`：`package.json` 的 `dsh.profile.bundles` 为
   `@deepseek-ai/dsh-base` + `@deepseek-ai/dsh-web-app`，另有 `cordis.patch.yml`、`pnpm-workspace.yaml`。
4. 关闭窗口 → `LinkBotsCs.exe` 退出，它的 `node.exe` 子进程也退出（无残留）。

## 后续改动验证（2026-12-19 晚）

- 兼容 Electron 壳旧环境变量名（LINKBOT_DSH_HOME / LINKBOT_WORKSPACE / LINKBOT_NODE / LINKBOT_RUNTIME_DIR / LINKBOT_USER_DATA）；注入 dshDesktop 标记并隐藏账号菜单的「登录/意见反馈」；窗口标题改为 LinkBots。
- 真机：只用 LINKBOT_* 旧名字启动成功（LINKBOT_USER_DATA/LINKBOT_DSH_HOME/LINKBOT_WORKSPACE/LINKBOT_RUNTIME_DIR/LINKBOT_NODE）；主界面直接进入、没有欢迎须知/API Key 弹窗；账号菜单只剩「设置」（截图 03-dshdesktop-marker.png、04-account-menu-hidden.png）。
- 无边框标题栏：FormBorderStyle=None + 页面注入 data-windows-titlebar 带（40px）+ 自绘三个标题栏按钮（最小化/最大化/关闭，postMessage→MainForm），点关闭按钮能关掉窗口（截图 05-frameless-titlebar.png）。
- 单实例：第二次启动的进程直接退出、只留一个窗口（Mutex + 聚焦已有窗口）；失败页有「重试 / 打开日志目录 / 打开数据目录」按钮；快捷键 Ctrl+Shift+F5 重启 DSH、Ctrl+Shift+D/L 打开数据/日志目录、Ctrl+R 刷新、F12 DevTools、Ctrl+0/+/- 缩放、F11 全屏、Ctrl+Q 退出；host.log 超 8MB 轮转到 host.log.1；basic-auth 凭据同 token 一样脱敏。
- （更正）03/04 两张截图已换成 cdc8229 head 的构建重截（窗口标题 LinkBots、无边框）；新增 06-failure-page-buttons.png（失败页 重试/打开日志目录/打开数据目录 按钮）。
- 审查修复：快捷键改走 CoreWebView2Controller.AcceleratorKeyPressed（页面聚焦时也生效，真机按 Ctrl+Shift+F5 后 node 子进程从 5824 换成 6980 重启成功）；RestartAsync 防重入；postMessage 校验来源为 loopback；失败页加「关闭窗口」；host.log 轮转加锁。

## 窗口可见边界验证（2026-12-20）

- 改动：无边框窗口（FormBorderStyle=None）原先没有任何窗口边界；现在 `WindowBorder` 在 Padding 留出的 1px 环上画 1px 灰边（#B4B4B4），并用 DWM 给 Win11 圆角（DWMWA_WINDOW_CORNER_PREFERENCE=ROUND）、用 CS_DROPSHADOW 加系统投影。
- 单测：`dotnet run --project tests\LinkBotsCs.Tests\LinkBotsCs.Tests.csproj -c Release` → 72 passed, 0 failed（含 WindowBorder 9 条：厚度/边界矩形/颜色/类样式 + 位图像素级断言）。
- 真机走查（dotnet build 的 Release exe；隔离 LINKBOTS_CS_APP_DATA / LINKBOTS_CS_DSH_HOME；LINKBOTS_CS_RUNTIME_DIR=D:\LinkBots\app\resources\dsh-runtime、LINKBOTS_CS_NODE=D:\nodejs\node.exe）：
  - 全屏截图取色：窗口四边 1px 灰边——上 BDBDBD / 左 B2B2B3 / 右 B5B5B5 / 下 A6A6A6（与 Electron 版窗口截图取色一致），外侧有投影渐变（08-window-border.png，窗口周围留 40px）。
  - 左上角放大 4 倍：圆角 + 沿圆角的 1px 边（08b-window-border-corner.png）。
  - 最大化（WM_SYSCOMMAND SC_MAXIMIZE）后 PrintWindow 取色左侧仍是 B4B4B4 → 最大化后边界仍在；还原后亦然。
- Windows 10 没有 DWMWA_WINDOW_CORNER_PREFERENCE，DwmSetWindowAttribute 失败会被忽略，1px 边框与投影仍在（方角）。

## 启动未自动进入 Bots 界面修复（2026-12-20，LBCS-8）

- 排查结论：Electron 版 `src/main.mjs` 的 `connect()` 首次 `loadURL(launchUrl)` 与 C# 壳 `MainForm.StartAsync` 的 `CoreWebView2.Navigate(url)` 加载的都是 DSH Host 输出的带 token 启动地址；两边 profile / DSH 配置一致（dsh-bots 同为 0.27.3，`client.js` MD5 `307D854D…`）。自动进入 Bots 界面由 dsh-bots #118 的前端 `enterOnStart` 负责：加载时若 Bots 主面板尚未注册，`layout.selectPanel('bots')` 会抛错，之后只在面板变化事件里重试、不再自行调度，于是页面停在 DSH 默认首页（「探索未至之境」）。属于加载顺序竞态，时好时坏。
- 修复：`PageInjection.BotsStartupScript`（随 `InitScript` 注入）：在 DSH 页面上，侧边栏 Bots 入口 `button[aria-label="Bots"]` 出现后若宽限 1.5 秒仍没有任何中央面板（`[data-global-panel]` 不存在），程序化点击一次该入口；已有面板、用户已操作（pointerdown/keydown）、boot 页或未装 Bots 时都不动作；60 秒超时放弃。
- 单测：`dotnet run --project tests\LinkBotsCs.Tests -c Release` → 99 passed, 0 failed（新增 6 条 BotsStartupScript 断言）。
- 真机走查（`dotnet build` 的 Release exe；`LINKBOTS_CS_DSH_HOME` / `LINKBOTS_CS_APP_DATA` 指向隔离的 DSH home；runtime 用 `D:\LinkBots-cs\app\runtime`；`WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=9333`，用 CDP 记录 DOM 状态时间线并对真实 WebView2 页面截图）：
  - 复现（模拟 #118 竞态失败）：把隔离 DSH home 里 profile 的 dsh-bots `client.js` 的 `let enteredOnStart = false;` 改为 `true`。旧安装版 `D:\LinkBots-cs\app\LinkBotsCs.exe`：页面加载后 `panel:false`，停在默认首页「探索未至之境 / 选择工作区」，70 秒内一直不进入 Bots（`12-bots-startup-baseline.png`）。
  - 修复后（同一失败条件）：页面加载后约 1.5 秒宽限期结束自动点开 Bots，`panel:true`、Bots 列表（小明 / 小刚 / 小敏 / 小静）与聊天区显示（`12-bots-startup-fixed.png`）。
  - 正常 profile（不改插件）：dsh-bots 自己的自动进入照常生效，页面加载完即进入 Bots 界面（`12-bots-startup-normal.png`）。
  - 窄屏 / 折叠侧边栏（rail）下用 headless Edge 验证 `button[aria-label="Bots"]` 仍在 DOM 中，点击可打开 Bots 面板。
  - 已知限制：这一版兜底在 C# 壳里；竞态本身仍存在于 dsh-bots 0.27.3 的 `enterOnStart`，若要让 Electron 版也彻底消除需在 dsh-bots 仓库改其重试逻辑。

## 启动页改用 Electron LinkBots 的 boot 页（2026-12-20）

- 改动：`src/LinkBotsCs/boot/boot.html|boot.css|boot.js` 原样拷自 Electron LinkBots `src/boot`（SHA256 逐字节一致）。
  C# 壳启动期间由 WebView2 以虚拟主机 `https://linkbotcs.boot/` 载入（`SetVirtualHostNameToFolderMapping`），
  页面自带的 CSP（`style-src 'self'`）仍允许同源的 boot.css / boot.js。`BootPage` 给出虚拟主机地址与
  `{text}`/`{error}` 消息；`PageInjection.BootBridgeScript` 提供 `window.linkbot`（onStatus/retry/openPath），
  用 chrome.webview postMessage 与 MainForm 通信（对齐 Electron preload.cjs）。`PageInjection.BootChromeScript`
  + `boot/boot-chrome.css` 是 boot 页上的窗口按钮/标题条拖动（Electron 用原生 titleBarOverlay；boot 页 CSP
  挡住注入的 `<style>`，所以样式放同源 css 由脚本 link 进来），`FrameScript` 在 boot 页跳过。
  MainForm 的启动顺序改成：起 WebView2 → 载入 boot 页 → 发「正在启动 DSH…」→ 起 DSH Host → 就绪后 Navigate
  到 DSH URL；失败时把 `{error}` 发到 boot 页显示「启动失败」块（重试/打开日志目录/打开数据目录）。
- 单测：`dotnet run --project tests\LinkBotsCs.Tests\LinkBotsCs.Tests.csproj -c Release` → 88 passed, 0 failed
  （新增 BootPage 地址/消息、BootBridgeScript、BootChromeScript、boot 资产已拷到输出、boot.html 内容断言）。
- 真机走查（`dotnet build` 的 Release exe；隔离 `LINKBOTS_CS_APP_DATA` / `LINKBOTS_CS_DSH_HOME`；
  `LINKBOTS_CS_RUNTIME_DIR=D:\LinkBots\app\resources\dsh-runtime`、`LINKBOTS_CS_NODE=D:\nodejs\node.exe`；
  用 cua-driver `launch_app` 起 `wscript.exe` + VBS 设置子进程环境（SW_SHOWNOACTIVATE 4），
  `get_window_state` 取截图与 UIA 树）：
  - `09-boot-page.png`：正常启动时 WebView2 里的 Electron boot 页 —— LB 蓝块、LinkBot 标题、
    「正在启动 DSH…」+ 进度条（动画中）、右上角最小化/最大化/关闭；UIA 树 Document=`https://linkbotcs.boot/boot.html`、
    ProgressBar「启动进度」、三个窗口按钮。
  - `09b-boot-failure.png`：`LINKBOTS_CS_RUNTIME_DIR` 指向不存在路径 → 同一 boot 页的失败块：状态「DSH 没有启动起来」、
    红色进度条、`启动失败` + 错误文本（「找不到 DSH 运行时：…」）+ 重试/打开日志目录/打开数据目录。
  - 点「重试」回到 boot 页重新启动（缺 runtime 下再次进失败页）；点 boot 页右上角「✕」能关掉窗口。
  - 正常 runtime 下 boot 页随后导航到 DSH 页面（`http://127.0.0.1:22233/`），主界面与之前一致（标题栏按钮仍在）。
## 应用图标（2026-12-20）

按用户要求，图标用 Bots 机器人脸设计（dsh-bots 的 icon.svg 同款：白色机器人头 + 天线，蓝紫渐变圆角方块）。

- `assets\LinkBotsCs.ico` 多尺寸 16/24/32/48/64/128/256；源 `assets\LinkBotsCs.svg`、512 母版 `assets\LinkBotsCs-512.png`；`scripts\make-app-icon.py` 可由母版重生成。
- 单测 `dotnet run --project tests\LinkBotsCs.Tests -c Release` → 77 passed, 0 failed（新增 5 项：嵌入 .ico 的 ICONDIR 头、尺寸梯、AppIcon.Load）。
- 资源管理器里 exe 图标：`08-app-icon-exe.png`（dist\app 大图标：LinkBotsCs.exe 与 LinkBotsCs.ico 都是机器人脸）；安装包 exe 图标：`09-app-icon-setup.png`（LinkBotsCs-Setup.exe）。
- 运行后任务栏图标：`10-app-icon-taskbar.png`（全桌面）+ `10b-app-icon-taskbar-zoom.png`（任务栏放大，最右的蓝紫机器人脸）。
- 快捷方式图标：`11-app-icon-shortcut.png`（桌面上的 LinkBotsCs.lnk，per-user 静默安装生成；放大 `11b-app-icon-shortcut-zoom.png`）；IconLocation = `<dir>\app\LinkBotsCs.ico,0`，Target = `<dir>\app\LinkBotsCs.exe`。
- 安装（最终 base c527e6e 的 per-user 静默安装）：`LinkBotsCs-Setup.exe /S /D=<临时目录>` 不需要管理员/UAC，装出 app\LinkBotsCs.exe + app\LinkBotsCs.ico；桌面与开始菜单的 LinkBotsCs.lnk 都生成了，HKCU\Software\LinkBotsCs 的 InstallDir 写入成功。

## 启动页显示 DSH 内核版本（2026-12-20）

- 改动：启动页「正在启动 DSH…」下方新增一行「dsh 内核 <版本>」，版本从运行时磁盘上读，不写死：
  `DshVersion.Read(runtimeDir)` 先读 `<runtime>\node_modules\@deepseek-ai\dsh\package.json` 的 `version`，
  读不到再回退 `<runtime>\runtime.json` 的 `dsh`；都读不到时只显示「dsh 内核」（仍标明是 dsh 内核）。
  `MainForm` 找到运行时后把 `BootPage.KernelMessage(...)`（`{source:"linkbot-cs-kernel", kernel:"dsh 内核 x.y.z"}`）
  发给启动页，`PageInjection.BootChromeScript` 在 `#status` 之后插入 `#linkbot-cs-kernel` 并填文字，
  样式在同源 `boot/boot-chrome.css`（boot 页 CSP 挡住注入的 `<style>`）。
  `BootBridgeScript` 现在把带 `source` 的消息视为壳自己的消息，不再转给启动页的 `onStatus`
  （否则 `{kernel}` 会被 boot.js 当成进度行，把「正在启动 DSH…」清空——走查时发现并已修）。
- 单测：`dotnet run --project tests\LinkBotsCs.Tests\LinkBotsCs.Tests.csproj -c Release` → 109 passed, 0 failed
  （新增 15 条：DshVersion 读包版本/回退 runtime.json/优先包/缺版本/坏 JSON/空目录，Label 组文案与裁剪，
  BootPage.KernelMessage 的 source+kernel，BootChromeScript 的内核行，BootBridgeScript 过滤带 source 的消息，
  boot-chrome.css 的内核行样式）。
- 真机走查（`dotnet build` Release exe；隔离 LINKBOTS_CS_APP_DATA/DSH_HOME/WORKSPACE；
  `LINKBOTS_CS_RUNTIME_DIR=D:\LinkBots\app\resources\dsh-runtime`、`LINKBOTS_CS_NODE=D:\nodejs\node.exe`；
  用 cua-driver `launch_app` 起 `wscript.exe` + VBS 设置子进程环境，`get_window_state` 取截图与 UIA 树）：
  - `12-boot-page-dsh-kernel.png`：启动页「正在启动 DSH…」+ 其下方「dsh 内核 0.2.2-rc.5」+ 进度条；
    UIA 树里 `Text "正在启动 DSH…"` 与 `Text "dsh 内核 0.2.2-rc.5"` 两个节点都在，进度条仍在动画。
  - `12b-boot-dsh-kernel-from-runtime.png`：把 `LINKBOTS_CS_RUNTIME_DIR` 指向一份伪造运行时
    （`@deepseek-ai/dsh/package.json` 的 version = `9.9.9-probe`）→ 启动页显示「dsh 内核 9.9.9-probe」，
    证明版本来自实际运行时而非硬编码（该伪造运行时的 dsh CLI 不完整，Host 随即报错，失败块与内核行同屏）。
  - 另走查：伪造运行时的 package.json 改成 `{}`（无 version）→ 内核行退化为「dsh 内核」。
  - `12c-boot-dsh-kernel-missing-runtime.png`：`LINKBOTS_CS_RUNTIME_DIR` 指向不存在的目录 → 失败页上
    「DSH 没有启动起来」下方仍是「dsh 内核」（没有可读版本，但仍标明是 dsh 内核），启动失败块与三个按钮正常。
- 独立复验（@tester，同一提交，自己关掉旧实例抢到单实例锁后复跑）：
  - 单测 110 passed / 0 failed；`boot.html|boot.css|boot.js` 相对 a64d7d5 无 diff。
  - 正常启动、伪造版本 `9.9.9-probe`、缺运行时失败页三项独立截图与上面一致。
  - runtime.json 回退走查：`package.json` 为 `{}`（无 version）+ `runtime.json` 的 `dsh=7.7.7-from-runtimejson`
    → 启动页显示「dsh 内核 7.7.7-from-runtimejson」。
  - 已知边界：`ShellPaths.IsRuntimeDir` 要求 `@deepseek-ai/dsh/package.json` 存在，所以「没有 package.json、
    只有 runtime.json」的目录不会被认成运行时（会走「找不到 DSH 运行时」）；回退分支实际由「package.json 存在但无
    version」触发。这不是缺陷，是运行时识别的既有规则。
  - 未能独立复跑的项：`package.json={}` 且无 runtime.json 时单独显示「dsh 内核」（该点由单测覆盖，且缺运行时
    失败页同样是「dsh 内核」文案）；「重试」按钮点击回归（本次 diff 未触及重试链路，且单实例锁被并行任务占用）。
- 排障提示：LinkBotsCs 是单实例（`Mutex(@"Local\LinkBotsCs")`），第二个进程会把已有窗口提到前台后 `exit 0`，
  不是崩溃；真机复跑前先关掉已有实例。



## 插件页「本部署没有可管理的 profile」修复验证（2026-12-20，LBCS-6）

现象：LinkBotsCs 插件页只显示「本部署没有可管理的 profile，无法安装或启停插件。」，没有插件列表、也没有「添加插件」。

根因（不是 profile 目录问题）：安装包里的 dsh-runtime 缺包。`scripts/prune-dsh-runtime.mjs` 删「依赖图不可达的顶层包」时按**包名**走依赖，
不按 Node 解析规则（先 `<dir>/node_modules` 再逐级向上）。`execa` 自带的嵌套 `get-stream@9` 依赖只在顶层存在的 `@sec-ant/readable-stream`，
按包名走读到的是顶层老的 `get-stream@5`，于是把 `@sec-ant/readable-stream` 当垃圾删了。`import('execa')` 因此
`ERR_MODULE_NOT_FOUND`，`dsh-plugin-manager` 整行启动时 import 失败（host.log 有记录），插件页回落到「没有可管理的 profile」。
同 bug 还误删 `byte-counter`、`form-data-encoder`、`@keyv/serialize`、`proxy-agent-negotiate`。

### 证据

1. 修复前对已安装运行时的校验（`node scripts/verify-dsh-runtime.mjs D:\LinkBots-cs\app\runtime\dsh-runtime`）：

```
verify-dsh-runtime: 7 required module(s) do not resolve:
  node_modules\execa\node_modules\get-stream -> @sec-ant/readable-stream
  node_modules\@deepseek-ai\dsh-otel\node_modules\keyv -> @keyv/serialize
  node_modules\@deepseek-ai\dsh-otel\node_modules\got -> form-data-encoder
  node_modules\@deepseek-ai\dsh-otel\node_modules\get-stream -> @sec-ant/readable-stream
  node_modules\@deepseek-ai\dsh-otel\node_modules\got -> byte-counter
  node_modules\@earendil-works\pi-ai\node_modules\https-proxy-agent -> proxy-agent-negotiate
  node_modules\@earendil-works\pi-ai\node_modules\http-proxy-agent -> proxy-agent-negotiate
verify-dsh-runtime: import execa failed: ERR_MODULE_NOT_FOUND Cannot find package '@sec-ant/readable-stream'
verify-dsh-runtime: import @deepseek-ai/dsh-plugin-manager failed: ERR_MODULE_NOT_FOUND ...
verify-dsh-runtime: FAILED - do not ship this runtime
```

2. 单测：`node --test --test-isolation=none tests\runtime-graph.test.mjs` → 10 passed, 0 failed（含本 bug 的回归用例：嵌套包的依赖不得被删）。

3. 重打安装包（`scripts\build-installer.ps1`，运行时取 `D:\LinkBots\app\resources\dsh-runtime`）：
   - prune 后新增的校验步骤通过：`verify-dsh-runtime: import execa ok` / `import @deepseek-ai/dsh-plugin-manager ok` /
     `import @deepseek-ai/dsh-host-plugin-inventory ok` / `verify-dsh-runtime: ok`；
   - 产物 `dist\LinkBotsCs-Setup.exe` 66,626,805 bytes。
4. 静默安装到临时目录：`LinkBotsCs-Setup.exe /S /D=E:\...\tmp\verify-install` → 退出码 0；
   对装出来的运行时跑校验 → 全部解析 + 三个 import 均 ok；安装结果 0 个 `.pdb`。

5. 真机界面走查（`D:\LinkBots-cs` 的安装副本，补回被误删的 5 个包后重启，等价于新包内容）：
   - `12-plugins-installed.png`：插件页「已安装」——内置插件配置（子智能体 / 网页搜索与获取 / Agent 循环 / 终端）与实验性插件
     都列出来了，右上角有「刷新」「添加插件」，不再出现「本部署没有可管理的 profile」。
   - `12b-plugins-enabled.png`：把「自定义插件索引」打开后，插件页多出「发现」标签页（开关生效、页面刷新），
     证明启停这条链路是通的。
   - 同一时刻 host.log 只有 `dsh web: http://127.0.0.1:<port>/?token=<hidden>`，没有 `plugin-manager ... failed to import`。

## 出厂插件 weknora 侧边栏显示（LBCS-7，2026-12-20）

根因：LinkBotsCs 的出厂载荷从未包含 `dsh-weknora-library`——`src/LinkBotsCs/FactorySeed.cs` 的 `Bundles` 与
`scripts/build-installer.ps1` 的 `$factoryPluginNames` 都漏了它，装好的 `app\factory\plugins` 与 profile 的
`dsh.profile.bundles` 里都没有它，所以侧边栏没有「资料库」入口。另外 `MainForm` 只在新建 profile 时铺出厂载荷，
老安装的 profile 已存在就永远不会补。

改动：`FactorySeed.Bundles` 加 `dsh-weknora-library`；`build-installer.ps1` 出厂插件加它并用 robocopy 排除
`.git/.worktrees/node_modules/*.pdb`（它的源是指向开发仓库的 junction）；`ProfileBootstrap.MergeBundles` 把老 profile
还缺的出厂 bundle 追加进 `dsh.profile.bundles`（保序、去重、不覆盖已有，manifest 读坏了不动文件）；`MainForm` 改成
factory 存在时一律 `FactorySeed.Copy`（只补缺文件，不覆盖）+ `MergeBundles`。

- 单测：`dotnet run --project tests\LinkBotsCs.Tests\LinkBotsCs.Tests.csproj -c Release` → **138 passed, 0 failed**
  （新增：Bundles 含 weknora 且顺序在 dshmarket 前；ProfileBootstrap 新建的 manifest 含它；MergeBundles 追加缺的 bundle、保留原有顺序、去重、幂等；其他字段 dependencies/extra/name 保留；非字符串条目、非对象根、读不了的 manifest 不写；只读 manifest 写失败不抛出；bundles 非数组/含 null 也不写；写盘是临时文件 + 原子替换、成功后不留 .tmp）。
- 安装包：`powershell -ExecutionPolicy Bypass -File scripts\build-installer.ps1` → `dist\LinkBotsCs-Setup.exe` 66,779,673 字节。
  stage 的 `app\factory\plugins\dsh-weknora-library\` 有 `index.js`、`lib\client.js`、`dist\`、`cordis.patch.yml`、`locale\` 等；
  没有 `.git` / `.worktrees`；整个 stage 没有 `*.pdb`。
- 静默安装：`dist\LinkBotsCs-Setup.exe /S /D=<临时目录>` → 退出码 0（无弹窗）；装出
  `<dir>\app\factory\plugins\dsh-weknora-library\lib\client.js`。
- 首次启动（隔离的 `LINKBOTS_CS_APP_DATA` / `LINKBOTS_CS_DSH_HOME`）：`<dir>\data\profiles\linkbot\package.json` 的
  `dsh.profile.bundles` = dsh-base, dsh-web-app, @kadaliao/dsh-bots, dsh-screenshot, **dsh-weknora-library**, dshmarket,
  forge-bundle；`<dir>\data\profiles\linkbot\node_modules\dsh-weknora-library\lib\client.js` 存在；DSH host 的页面
  插件 client bundle 列表里出现 `dsh-weknora-library/client.js`。
- 真机走查（cua-driver 对真窗口 `pid 29928 / window_id 6622112`，LinkBotsCs.exe，1280×820）：
  - `12-weknora-sidebar.png`：左侧栏「全局面板」里出现「资料库」入口（在「自动化任务」与「Bots」之间），
    UIA 树有 Button "资料库" 与 Button "从侧边栏取消固定资料库"。
  - `13-weknora-library-page.png`：点「资料库」打开资料库页面——副导航 最近 / 我的资料 4 / 团队资料 0 / 新建知识库，
    「23 条记录」「3.5 MB」，最近访问列表（README.md、DJI_Avata... pdf、Vibe 知识视频… 等，状态 已解析/解析失败），
    顶栏「搜索资料（回车）」「+ 新建」。用的是用户环境里的 WEKNORA_BASE_URL / WEKNORA_API_KEY / WEKNORA_TENANT_ID。
  - 对照（未传 WEKNORA 凭据时）：同一页面显示「无法读取知识库列表：Unauthorized: missing authentication」+ 重试，
    说明页面/入口是插件自己渲染的、数据由 /api/weknora-library 路由读。
- 老安装升级路径（文字证据，界面与首次启动完全一致，故不再附重复截图）：把已装实例 profile manifest 的 bundles
  去掉 weknora、并删掉 `node_modules\dsh-weknora-library`，模拟老安装：

  ```json
  "bundles": ["@deepseek-ai/dsh-base", "@deepseek-ai/dsh-web-app", "@kadaliao/dsh-bots",
              "dsh-screenshot", "dshmarket", "@deepseek-ai/dsh-experimental-forge-bundle"]
  ```

  启动一次后 manifest 变成（原有顺序不变，weknora 追加在末尾，没有重复）：

  ```json
  "bundles": ["@deepseek-ai/dsh-base", "@deepseek-ai/dsh-web-app", "@kadaliao/dsh-bots",
              "dsh-screenshot", "dshmarket", "@deepseek-ai/dsh-experimental-forge-bundle",
              "dsh-weknora-library"]
  ```

  `node_modules\dsh-weknora-library\lib\client.js` 同时被 `FactorySeed.Copy` 补齐，侧边栏出现「资料库」。
