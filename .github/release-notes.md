## Windows 开服程序

从 v0.9.51 起，**Chaoslock.exe** 是 Rust 正式版。关闭旧程序，从 GitHub 下载并运行新版即可。已有设置、自定义玩法和服务器目录可继续使用。旧版 C# 开服器停止维护。

本版修复同步客户端录像目录时出现“拒绝访问 (os error 5)”的问题，跳过 Windows 目录联接，并保留服务器已有的录像。

## 一键开服

只装了 Deadlock 的话，下载 **Chaoslock.exe** 双击运行：在「开局」页选一个玩法，点开服，把顶部的加入命令发给朋友。第一次开服会自动下载服务器组件（约 40 MB），不会修改你的游戏目录。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## Linux 服务器

下载 **chaoslock-linux-x64**，在云服务器上开服、用浏览器管理。步骤见 [docs/LINUX.md](https://github.com/IAmNotGrass/chaoslock/blob/main/docs/LINUX.md)。

## 已有 Deadworks 服务器

下载 **Chaoslock-plugin.zip**，把 `plugins/Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，把 `configs/` 合并到 `game/bin/win64/configs/`。
