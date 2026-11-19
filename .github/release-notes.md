## 重复购买

- 事件期间在商店范围内开店，人物模型旁会列出已有物品、价格和数量。点物品即可再买一件，拖动标题栏可以移动窗口。关店时窗口随之隐藏，再次开店会保留位置。
- 购买升级款时，每种配方材料只消耗一件。卖出重复物品时，每次也只卖一件。这两项保护在事件结束后继续生效。
- 要使用可拖动窗口，请先安装 Deadworks 客户端界面组件，再下载 **Chaoslock-rebuy-client.zip**，将里面的 `panorama/` 文件夹合并到 `Deadlock/game/citadel/deadworks_mods/`。只安装基础组件也可以使用固定在左侧的窗口。

## 对局地图

- 绳索按服务器当前的节点连接与控制状态绘制。可在地图下方切换隐王或源母视角，己方线路按路线着色，敌方线路为红色。
- 野怪营地按游戏小地图提供的可见性和等级显示，商店使用单独图标。
- 「迷失者狂欢」生成的机器会显示在地图上，被打碎或移除后消失。
- 放大了守卫和行者的图标，保留建筑血量显示。地图默认显示全部标记，已移除下方的图例。

## 一键开服

只装了 Deadlock 的话，下载 **Chaoslock.exe** 双击运行：在「开局」页选一个玩法，点开服，把顶部的加入命令发给朋友。第一次开服会自动下载服务器组件（约 40 MB），不会修改你的游戏目录。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## Linux 服务器

下载 **chaoslock-linux-x64**，在云服务器上开服、用浏览器管理。步骤见 [docs/LINUX.md](https://github.com/IAmNotGrass/chaoslock/blob/main/docs/LINUX.md)。

## 已有 Deadworks 服务器

下载 **Chaoslock-plugin.zip**，把 `plugins/Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，把 `configs/` 合并到 `game/bin/win64/configs/`。
