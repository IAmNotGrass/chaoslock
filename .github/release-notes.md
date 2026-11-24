## 1.0.6

- **对局页更流畅**：地图每秒更新 4 次，英雄和小兵在两次更新之间平滑移动，不再一秒一跳；英雄卡片原地更新，血条平滑变化，换队、踢出按钮也更好点中。服务器开销和以前差不多：只有会动的玩家和小兵每秒发 4 次，其余仍每秒一次，绳索只在变化时发。
- **主神像两层血量**：照游戏的血条画成左右两段，一阶段、变身中、二阶段分别显示，二阶段换成游戏的菱形图标。修复主神像一阶段结束后从地图上消失。
- 护卫、巨像等建筑图标的血量显示更准确（以前血量高时看着是满的、低时看着是空的）。

## 一键开服

只装了 Deadlock 的话，下载 **Chaoslock.exe** 双击运行：在「开局」页选一个玩法，点开服，把顶部的加入命令发给朋友。第一次开服会自动下载服务器组件（约 40 MB），不会修改你的游戏目录。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## Linux 服务器

下载 **chaoslock-linux-x64**，在云服务器上开服、用浏览器管理。步骤见 [docs/LINUX.md](https://github.com/IAmNotGrass/chaoslock/blob/main/docs/LINUX.md)。

## 已有 Deadworks 服务器

下载 **Chaoslock-plugin.zip**，把 `plugins/Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，把 `configs/` 合并到 `game/bin/win64/configs/`。
