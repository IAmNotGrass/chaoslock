<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/banner-dark.png">
    <img src="docs/images/banner-light.png" alt="Chaoslock" width="560">
  </picture>
</p>

---

<p align="center">一键开一个 Deadlock 自定义服务器：整局加强商店、全员 Lash、每 90 秒来一个随机事件……<br>选好玩法点「开服」，把一行加入命令发给朋友就能一起玩。</p>

<p align="center">
  <a href="../../releases/latest"><img alt="下载 Chaoslock.exe" src="https://img.shields.io/badge/%E4%B8%8B%E8%BD%BD-Chaoslock.exe-c9a24f?style=flat-square"></a>
  <img alt="Windows 10 / 11" src="https://img.shields.io/badge/Windows-10%20%2F%2011-3b3223?style=flat-square">
  <img alt="Deadlock" src="https://img.shields.io/badge/%E6%B8%B8%E6%88%8F-Deadlock-3b3223?style=flat-square">
  <a href="https://github.com/Deadworks-net/deadworks"><img alt="基于 Deadworks" src="https://img.shields.io/badge/%E5%9F%BA%E4%BA%8E-Deadworks-6fa99a?style=flat-square"></a>
</p>

## 能做什么

- **一键开服**：只要一台装了 Deadlock 的 Windows 电脑。第一次开服自动下载服务器组件（约 40 MB），不修改游戏目录，也不用端口转发。
- **10 个内置玩法**，也可以新建自己的玩法：哪些规则整局生效、要不要随机事件、打倒 Boss 时要不要额外事件、热身多久、能不能选重复英雄。
- **22 个事件**：换技能、改商店、全员变巨人、全图迷失者抉择……可以当整局规则，也可以放进随机事件池。
- **标准开局**：出生点热身、开场动画、滑索出发、自动分路，和匹配的对局一样。
- **对局页**：游戏小地图上实时显示英雄、兵线、野怪、建筑和两队能上的绳索，两边列出双方英雄；可以换队、踢人、加机器人、暂停、重新开始比赛。
- **对局录像**：每局自动录成 demo，在游戏里用 `playdemo` 回放，保留几天自己选。
- **自动更新**：插件更新直接装进正在运行的服务器，不用重开。

## 开始

需要：Windows 10 或 11、通过 Steam 安装的 Deadlock。界面需要 WebView2，Windows 11 自带，Windows 10 装了 Edge 一般也有。

1. 到 [Releases](../../releases) 下载 `Chaoslock.exe`，双击运行。
2. 程序打开后会自动准备服务器（第一次要下载约 40 MB 组件、链接游戏文件，一两分钟），完成后准备卡片自动收起。在「开局」页选一个玩法，右边设置地图、人数、密码（展开「玩法设置」还能改这个玩法的规则参数、随机事件间隔、Boss 额外事件和对局选项），点「以「玩法名」开服」。
3. 服务器就绪后，顶部会显示加入命令 `connect [A:1:…]`，点旁边的复制按钮发给朋友。
4. 朋友在 Deadlock 的「设置 → 选项」里打开「启用控制台」，进游戏按 **F7**，粘贴命令回车。

![开局页：选玩法、设置房间、开服](docs/images/home.png)

你自己在开服的这台电脑上玩，也是同样操作。窗口要一直开着，关掉窗口服务器会一起停止。

**连接方式**（开局页右侧）：

- **Steam 中继**（默认）：不用端口转发。加入命令每次开服都会变，重开后要重新发给朋友。
- **直连 IP**：需要在路由器把 UDP 端口（默认 27015，在「设置」里改）转发到这台电脑，朋友用 `connect 你的公网IP:27015`。

## 内置玩法

| 玩法 | 规则 |
|---|---|
| 随机事件 | 正常对局，每 90 秒随机一个事件，打倒 Walker 或中路 Boss 再触发一个额外事件 |
| 加强商店 | 整局买到的都是加强版物品 |
| 异化商店 | 整局买到的 3、4 级物品都是异化版 |
| 火力全开 | 技能几乎没有冷却、耐力飞快恢复、弹性槽位全开 |
| 铁拳 | 只能用拳头：全套加强版近战装备，同时被沉默和缴械（物品、加强、沉默、缴械都可调） |
| 植物大战僵尸 | 一队当僵尸、一队当植物，整局对抗（双方技能冷却可调） |
| 全员 Lash | 所有人都是满级 Lash 技能组，小技能冷却 0.5 秒（可调） |
| 千人一面 | 所有人用同一位英雄的技能组，可以指定英雄（默认每次随机），四个技能也能各自换成别的英雄的 |
| 巨人与小人 | 一队巨人、一队小人，整局不变 |
| 隐身对决 | 所有人隐身，开火时才短暂显形（重新隐身的时间可调） |

![玩法页：铁拳的物品、加强版和其他设置](docs/images/mode-fists.png)

内置玩法除了「随机事件」，默认都没有随机事件和 Boss 额外事件。每个内置玩法的整局规则是固定的，但规则本身的参数可以调（上表括号里的），其余也都能在「玩法」页调整并保存：随机事件开不开、间隔多久、事件池里每个事件开关和权重、Boss 额外事件、热身时长、锁定英雄、允许重复英雄、开场动画，随时可以「恢复默认」。想换整局规则，就在「我的玩法」下面「新建玩法」，或者把一个玩法「复制为我的玩法」再改。用不上的内置玩法可以删掉，删掉的能在列表里恢复。

开服后，「对局」页显示当前玩法、事件倒计时、额外事件，中间是实时的小地图，两边是双方英雄，可以换队、踢人、加机器人：

![对局页](docs/images/live.png)

## 对局录像

每局开始时自动录成 demo（SourceTV），「录像」页列出每一局的时间、地图、时长和大小，可以下载或删除；右上角能关掉自动录制、选择录像保留多久（默认 3 天，过期自动删除）。

回放：把 `.dem` 文件放进自己 Deadlock 的 `game/citadel/replays/`，在游戏控制台输入 `playdemo replays/文件名`。

![录像页](docs/images/replays.png)

## 事件

「整局」一列表示能不能当作玩法的整局规则。所有事件都可以放进随机事件池。

<details>
<summary>展开全部 22 个事件</summary>

| 事件 | 效果 | 整局 |
|---|---|---|
| 技能大乱炖 | 所有人的技能按槽位随机打乱（1 技能换别人的 1 技能，以此类推） | 即将支持 |
| 狼人之夜 | 大招变成满级的 Silver 狼人变身，一变就是整个事件 | — |
| 魔液滚滚 | 大招变成满级的魔液滚球，一直滚到事件结束 | — |
| 欢迎入住 | 所有人被关进 Doorman 的酒店，走出来会被再关进去 | — |
| 千人一面 | 所有人用同一位英雄的技能组 | ✓ |
| 鞭笞时刻 | 满级 Lash 技能组，除大招外冷却 0.5 秒 | ✓ |
| 植物大战僵尸 | 一队拿 Graves 的束缚之爪和判决，一队拿迷你炮台和灵体墙，冷却固定 | ✓ |
| 技能无限 | 技能冷却只有 0.1 秒，给自己和队友的增益不会消失 | ✓ |
| 耐力速回 | 耐力 1.5 秒回满 | ✓ |
| 传说降临 | 每人获得一件随机 Street Brawl 传说物品 | ✓ |
| 加强商店 | 买到的物品都是加强版 | ✓ |
| 异化商店 | 买到的 3、4 级物品都是异化版 | ✓ |
| 重复购买 | 开店时在人物模型旁重购已有物品，拖动标题栏可调整位置。[客户端资源与安装说明](docs/EVENTS.md) | ✓ |
| 铁拳时刻 | 物品换成全套加强版近战装备，同时被沉默和缴械，不能买卖物品 | ✓ |
| 炽天使降临 | 每人获得炽天使之翼 | ✓ |
| 槽位全开 | 双方弹性槽位全部解锁，直到本局结束 | ✓ |
| 巨人国与小人国 | 一队变成巨人（更耐打），另一队变成小人（更快） | ✓ |
| 缩小药水 | 所有人缩小 | ✓ |
| 复活石雨 | 地图上随机出现 6 个复活石 | 即将支持 |
| 迷失者狂欢 | 全图 30 个满充能的迷失者抉择：重击拿走魂魄和 4 个增益，轻击拿一个 | 即将支持 |
| 裂隙大军 | 双方兵线全部变成裂隙兵（和真的裂隙兵一样，不掉魂） | ✓ |
| 隐身对决 | 所有人隐身，开枪、放技能后短暂显形 | ✓ |

</details>

事件结束后，被换掉的技能、物品和等级都会恢复原样；中途加入或复活的玩家会自动补上当前事件的效果。会互相冲突的事件（比如加强商店和异化商店）不会同时出现，玩法里也不能同时选。

## 常见问题

<details>
<summary><b>双击后 Windows 提示"已保护你的电脑"？</b></summary>

程序没有代码签名，SmartScreen 会拦一次。点「更多信息 → 仍要运行」。

</details>

<details>
<summary><b>会影响我正常玩 Deadlock 吗？</b></summary>

不会。服务器放在单独的文件夹里（`%LOCALAPPDATA%\Chaoslock`，游戏不在 C 盘时放在游戏所在盘的 `X:\Chaoslock`），游戏文件用硬链接引用，不额外占空间，程序也不往游戏目录写任何东西。服务器运行时 Steam 可能没法更新游戏，关掉服务器再更新即可。

</details>

<details>
<summary><b>朋友连不上？</b></summary>

先确认对方开了游戏控制台、粘贴的是这次开服的新命令。用直连 IP 的话，检查路由器的端口转发和 Windows 防火墙。

</details>

<details>
<summary><b>提示缺少 WebView2？</b></summary>

界面靠 Windows 的 WebView2 组件显示。点提示框的「确定」会打开微软的下载页，安装 [WebView2 运行时](https://developer.microsoft.com/microsoft-edge/webview2/)后重开即可。

</details>

<details>
<summary><b>出问题了怎么办？</b></summary>

在「设置」页点「保存当前日志」，把日志文件发给开发者。

</details>

<details>
<summary><b>怎么更新？</b></summary>

程序打开时和运行中每分钟自动检查一次插件更新，新插件会直接装进正在运行的服务器。新版程序到 [Releases](../../releases) 下载，替换原来的 `Chaoslock.exe` 即可。

</details>

## 开发

- [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)：项目结构、构建、界面开发、发布、控制台命令和配置
- [docs/EVENTS.md](docs/EVENTS.md)：每个事件和开局流程的实现细节、已知限制
- [docs/PAYLOAD.md](docs/PAYLOAD.md)：推车玩法的需求（待实现）
- [TESTING.md](TESTING.md)：还没实测过的项目

## 致谢

服务器跑在 [Deadworks](https://github.com/Deadworks-net/deadworks) 上。横幅的图标由 Deadworks 的图标改色而来（MIT 许可，© Deadworks，许可证见 [docs/images/src/LICENSE-deadworks.txt](docs/images/src/LICENSE-deadworks.txt)）。
