## Chaoslock 1.1.2

### 街头乱斗

新建玩法时选择「街头乱斗」。等朋友到齐，所有人在聊天里输入 `.r`，开场后直接进入首轮选物。更改乱斗配置或切换基础模式后，需要停服再开。

- 每回合可选 3、4 或 5 轮，选物时间随轮数调整。支持自定义重掷次数或无限重掷。
- 默认三选一。实验选项「每轮三选二」开启后，选完第一件请稍等片刻。已选物品可能仍显示图标，不能再次选择。
- 「轮盘权重」可统一设置所有回合，也可逐回合调整普通、稀有和传说的比例。加强概率单独设置。
- 「物品权重」可直接输入百分比或悬停滚轮调整。100% 保留原版权重，0% 禁用。数值表示同阶物品的相对权重，每阶至少保留 3 件。

### 中继与对局网络

- 使用 Steam 中继开服后，点「运行中」旁的中继菜单，查看香港、新加坡、东京和首尔的直达延迟。默认由 Steam 自动选路，也可以手动指定服务器端入口。已有连接可能需要重连。
- 在「对局 → 网络」查看玩家延迟、抖动和双向丢包。选择服务器入口不会替玩家更改各自的 Steam 线路。

### 其他调整

- 重开对局回到等待阶段，玩家可以重新准备。
- 「物品与效果」将传说物品单独列出，精简了编辑器提示。

[查看玩法说明](https://github.com/IAmNotGrass/chaoslock/blob/v1.1.2/docs/EVENTS.md)

感谢 [GlutenSnake](https://www.youtube.com/@glutensnake) 带来的玩法灵感和 [Deadworks](https://github.com/Deadworks-net/deadworks) 提供的服务端框架。

## Windows 开服

下载 **Chaoslock.exe** 并运行。在「开局」点「新建玩法」，选好规则后点「保存并选用」。想打普通对局，直接保存空白玩法即可。设好房间后点「开服」，把加入命令发给朋友。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## Linux 服务器

下载 **chaoslock-linux-x64**，在云服务器上开服、用浏览器管理。步骤见 [docs/LINUX.md](https://github.com/IAmNotGrass/chaoslock/blob/v1.1.2/docs/LINUX.md)。

## 已有 Deadworks 服务器

下载 **Chaoslock-plugin.zip**，把 `plugins/Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，把 `configs/` 合并到 `game/bin/win64/configs/`。
