## Chaoslock 1.1.0

- **人齐再开局**　所有玩法都先进入等待阶段。选好阵营和英雄后可满级练招、随处购物。队伍或全体聊天输入 `.r` 准备，输入 `.取消` 撤回。全员准备 3 秒后重载，保留选边和英雄，练习时的等级和装备清空。热身默认 25 秒。
- **搭自己的规则**　用「本局预览」查看配置、回到具体选项或单独还原一项。体型、技能和物品的细节按需展开，还能复制玩法介绍发给朋友。
- **技能无限**　普通技能的冷却上限为 0.1 秒。部分持续技能保留正常冷却并延长效果。柒的雷霆风暴可以持续飞行、移动和取消。[逐项规则](https://github.com/IAmNotGrass/chaoslock/blob/v1.1.0/docs/EVENTS.md)
- **随机事件**　新建玩法启用轮换后，默认开局 30 秒触发，此后每 30 秒切换。提前 3 秒提醒一次，切换时公布事件。更新了隐身、巨人和小人、裂隙兵及迷失者狂欢的表现。
- **许可证**　自有代码和文档从本版起使用 [MIT + NO CLAUDE（MITNC-1.0）](https://github.com/IAmNotGrass/chaoslock/blob/v1.1.0/LICENSE)。第三方许可不变。

感谢 [GlutenSnake](https://www.youtube.com/@glutensnake) 带来的玩法灵感和 [Deadworks](https://github.com/Deadworks-net/deadworks) 提供的服务端框架。

## Windows 开服

下载 **Chaoslock.exe** 并运行。在「开局」点「新建玩法」，选好规则后点「保存并选用」。想打普通对局，直接保存空白玩法即可。设好房间后点「开服」，把加入命令发给朋友。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## Linux 服务器

下载 **chaoslock-linux-x64**，在云服务器上开服、用浏览器管理。步骤见 [docs/LINUX.md](https://github.com/IAmNotGrass/chaoslock/blob/main/docs/LINUX.md)。

## 已有 Deadworks 服务器

下载 **Chaoslock-plugin.zip**，把 `plugins/Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，把 `configs/` 合并到 `game/bin/win64/configs/`。
