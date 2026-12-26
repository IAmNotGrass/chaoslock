## Chaoslock 0.9.66

> 此版本原编号为 v1.2.0。仅调整发行编号，下载文件保持原样，程序内仍可能显示旧编号。

**Windows 房主下载 [Chaoslock.exe](https://github.com/IAmNotGrass/chaoslock/releases/download/v0.9.66/Chaoslock.exe)**。朋友使用原版 Deadlock 加入，无需安装插件。

### 街头乱斗和圣诞活动

- 「轮盘权重」可以直接拖动分界线，调整品质、加强和附赠 0、1、2 件的概率。支持统一设置或逐回合调整。原版参考值来自 500 局机器人抽样，未修改时沿用游戏规则。
- 自定义品质或加强时，两队按回合和轮次配对抽取，具体物品各自随机。人数、重掷次数或可选物品不足时，双方实际数量可能不同。
- 标准模式和乱斗可分别开启圣诞模式，单独设置圣诞物品权重。标准模式使用供应商，乱斗在普通选物后进入圣诞轮盘。活动依赖游戏资源，节后可能失效。

### 玩法编辑和对局

- 重新整理开局、玩法库和本局预览。可从预览跳回设置、还原单项，直接在玩法库复制和删除玩法。
- 技能组可以逐格设置冷却上限，包括大招。「整局规则」可指定每人随机获得的传说件数和加强状态。「物品与效果」保留按队发放和持续效果。
- 对局地图可以翻转视角、查看分级野怪营地，按阵营添加机器人。仅在查看地图时采集地图数据，首次采集分帧完成。减少未启用规则的资源预载。

### 升级与已知限制

- 关闭旧版，备份自定义玩法和设置后替换程序。首次开服请联网更新 Deadworks 至 v0.6.9 或更高版本。使用独立插件时请保留自己的配置。
- 旧玩法中的「技能直接满级」和「开局随机对调两套技能」不再生效。升级后建议检查技能组。
- 乱斗第 5 回合的物品异化默认关闭，目前仅验证了服务端次数。标准模式暂未恢复旧活动的异化经纪商。

[查看玩法说明](https://github.com/IAmNotGrass/chaoslock/blob/v0.9.66/docs/EVENTS.md)

感谢 [GlutenSnake](https://www.youtube.com/@glutensnake) 带来的玩法灵感和 [Deadworks](https://github.com/Deadworks-net/deadworks) 提供的服务端框架。

## Windows 开服

下载 **Chaoslock.exe** 并运行。在「开局」点「创建第一个玩法」，选好规则后点「保存并选用」。想打普通对局，直接保存空白玩法即可。设好房间后点「开服」，把加入命令发给朋友。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## Linux 服务器

下载 **chaoslock-linux-x64**，在云服务器上开服、用浏览器管理。步骤见 [docs/LINUX.md](https://github.com/IAmNotGrass/chaoslock/blob/v0.9.66/docs/LINUX.md)。

## 已有 Deadworks 服务器

下载 **Chaoslock-plugin.zip**，把 `plugins/Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，首次安装时把 `configs/` 合并到 `game/bin/win64/configs/`。
