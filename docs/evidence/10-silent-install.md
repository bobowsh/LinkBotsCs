# 静默安装 / 静默卸载 验证（2026-12-20）

安装包：`dist\LinkBotsCs-Setup.exe`（66.6MB，per-user asInvoker，无 UAC 弹窗）

- 静默安装：`LinkBotsCs-Setup.exe /S`（默认 InstallDir `D:\LinkBots-cs`；`/D=...` 可改）
  - 实测：exit 0，约 110–125 秒（7za 解 18,8xx 个文件）；无向导页、无弹窗
  - 装后：`D:\LinkBots-cs\app\LinkBotsCs.exe`、`app\runtime\...`、`app\factory`、`app\officecli`、`data\`；
    没有 `*.pdb`；`HKCU\Software\LinkBotsCs\InstallDir = D:\LinkBots-cs`；当前用户桌面 / 开始菜单快捷方式
  - 启动：窗口 "LinkBots"，加载 DSH 界面（截图 08-silent-install-app.png）
- 静默卸载：`D:\LinkBots-cs\app\uninstall.exe /S`
  - 在 app 还在运行时也测过：先 taskkill LinkBotsCs.exe + PowerShell 结束该安装路径下的
    node.exe / msedgewebview2.exe，再 RMDir（最多重试 3 次）
  - 结果：`D:\LinkBots-cs` 消失、HKCU 项与快捷方式消失、没有残留进程
