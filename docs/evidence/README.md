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
