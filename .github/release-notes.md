## 1.0.1

- **玩法页用上技能图标**：植物大战僵尸显示格瑞墓、麦金妮的技能和各自的冷却；全员 Lash 显示劳什的四个技能，小技能冷却就在旁边。
- **千人一面自选技能**：点头像从英雄列表里选英雄（或每次随机），四个技能也能各自换成别的英雄同一位置的技能。

## 一键开服

只装了 Deadlock 的话，下载 **Chaoslock.exe** 双击运行：在「开局」页选一个玩法，点开服，把顶部的加入命令发给朋友。第一次开服会自动下载服务器组件（约 40 MB），不会修改你的游戏目录。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## Linux 服务器

下载 **chaoslock-linux-x64**，在云服务器上开服、用浏览器管理。步骤见 [docs/LINUX.md](https://github.com/IAmNotGrass/chaoslock/blob/main/docs/LINUX.md)。

## 已有 Deadworks 服务器

下载 **Chaoslock-plugin.zip**，把 `plugins/Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，把 `configs/` 合并到 `game/bin/win64/configs/`。
