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
