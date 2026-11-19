## 对局地图

- 绳索按服务器当前的节点连接与控制状态绘制。可在地图下方切换隐王或源母视角，己方线路按路线着色，敌方线路为红色。
- 野怪营地按游戏小地图提供的可见性和等级显示，商店使用单独图标。
- 「迷失者狂欢」生成的机器会显示在地图上，被打碎或移除后消失。
- 放大了守卫和行者的图标，保留建筑血量显示。

## 一键开服

只装了 Deadlock 的话，下载 **Chaoslock.exe** 双击运行：在「开局」页选一个玩法，点开服，把顶部的加入命令发给朋友。第一次开服会自动下载服务器组件（约 40 MB），不会修改你的游戏目录。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## Linux 服务器

下载 **chaoslock-linux-x64**，在云服务器上开服、用浏览器管理。步骤见 [docs/LINUX.md](https://github.com/IAmNotGrass/chaoslock/blob/main/docs/LINUX.md)。

## 已有 Deadworks 服务器

下载 **Chaoslock-plugin.zip**，把 `plugins/Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，把 `configs/` 合并到 `game/bin/win64/configs/`。
