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
