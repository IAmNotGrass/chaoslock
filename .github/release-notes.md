## Chaoslock 1.1.1

### 原版商店直接重购

开启「重复购买」后，在商店或己方泉水打开商店。**右键已有商品，按标价再买一件。左键出售，每次卖一件。** 未拥有的商品仍可右键加入快速购买。

右键重购会替代原版的「标记为出售」。魂不足或背包已满时，不会把装备放进待售队列。已移除独立重购窗口和双标记操作，玩家无需安装 Deadworks 客户端组件。

### 体型和技能组

- 整局玩家体型支持全员放大或缩小，范围为 0.1 到 3 倍。镜头跟随体型调整，恢复时回到原视角。
- 全员缩小和「缩小药水」直接缩放模型，不再附带缩小射线的移速、射速和进度条。「巨人国与小人国」保留单独设置的属性。
- 修复只替换部分技能时，其他技能也被随机替换的问题。整局共用技能组没有指定基础英雄时，只填一部分技能槽就能保留其余原技能，全部留空仍会随机一套。

[查看玩法说明](https://github.com/IAmNotGrass/chaoslock/blob/v1.1.1/docs/EVENTS.md)

感谢 [GlutenSnake](https://www.youtube.com/@glutensnake) 带来的玩法灵感和 [Deadworks](https://github.com/Deadworks-net/deadworks) 提供的服务端框架。

## Windows 开服

下载 **Chaoslock.exe** 并运行。在「开局」点「新建玩法」，选好规则后点「保存并选用」。想打普通对局，直接保存空白玩法即可。设好房间后点「开服」，把加入命令发给朋友。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## Linux 服务器

下载 **chaoslock-linux-x64**，在云服务器上开服、用浏览器管理。步骤见 [docs/LINUX.md](https://github.com/IAmNotGrass/chaoslock/blob/v1.1.1/docs/LINUX.md)。

## 已有 Deadworks 服务器

下载 **Chaoslock-plugin.zip**，把 `plugins/Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，把 `configs/` 合并到 `game/bin/win64/configs/`。
