## 一键开服

只装了 Deadlock 的话，下载 **Chaoslock.exe** 双击运行：在「开局」页选一个玩法，点开服，把顶部的加入命令发给朋友。第一次开服会自动下载服务器组件（约 40 MB），不会修改你的游戏目录。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## 新版 Windows 程序（预览）

**Chaoslock-preview.exe** 是用 Rust 重写的新版，功能和 Chaoslock.exe 一样，只有约 3 MB（旧版约 58 MB）。可以放在任意位置双击试用（先关掉正在运行的 Chaoslock），设置、玩法和服务器文件都和旧版共用。预览版不会自动更新自己；确认没问题后，它会通过自动更新替换 Chaoslock.exe。

## Linux 服务器

下载 **chaoslock-linux-x64**，在云服务器上开服、用浏览器管理。步骤见 [docs/LINUX.md](https://github.com/IAmNotGrass/chaoslock/blob/main/docs/LINUX.md)。

## 已有 Deadworks 服务器

下载 **Chaoslock-plugin.zip**，把 `plugins/Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，把 `configs/` 合并到 `game/bin/win64/configs/`。
