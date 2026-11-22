## 1.0.0

- **对局录像**：每局自动录成 demo，「录像」页可以下载、删除，选择保留几天（默认 3 天）。回放：放进自己 Deadlock 的 `game/citadel/replays/`，控制台输入 `playdemo replays/文件名`。
- **对局页**：游戏小地图上实时显示英雄（带朝向）、兵线、野怪、建筑和两队各自能上的绳索，两边列出双方英雄。
- **玩法**：混沌模式改名「随机事件」，内置玩法去掉「局」字；可以直接新建玩法，内置玩法也能删除（随时恢复）；开局页的「玩法设置」能改随机事件的间隔。
- **铁拳**：物品改成图标选择，加强版显示游戏商店里的加强标记。
- 队伍名统一为隐王、源母。

## 一键开服

只装了 Deadlock 的话，下载 **Chaoslock.exe** 双击运行：在「开局」页选一个玩法，点开服，把顶部的加入命令发给朋友。第一次开服会自动下载服务器组件（约 40 MB），不会修改你的游戏目录。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## Linux 服务器

下载 **chaoslock-linux-x64**，在云服务器上开服、用浏览器管理。步骤见 [docs/LINUX.md](https://github.com/IAmNotGrass/chaoslock/blob/main/docs/LINUX.md)。

## 已有 Deadworks 服务器

下载 **Chaoslock-plugin.zip**，把 `plugins/Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，把 `configs/` 合并到 `game/bin/win64/configs/`。
