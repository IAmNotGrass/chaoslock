<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/banner-dark.png">
    <img src="docs/images/banner-light.png" alt="Chaoslock" width="560">
  </picture>
</p>

---

<p align="center">用自己的规则开一局 Deadlock。混搭技能、调整商店、设置随机事件，或直接打普通对局。<br>保存玩法，点「开服」，把加入命令发给朋友就能一起玩。</p>

<p align="center">
  <a href="../../releases/latest"><img alt="下载 Chaoslock.exe" src="https://img.shields.io/badge/%E4%B8%8B%E8%BD%BD-Chaoslock.exe-c9a24f?style=flat-square"></a>
  <img alt="Windows 10 / 11" src="https://img.shields.io/badge/Windows-10%20%2F%2011-3b3223?style=flat-square">
  <img alt="Deadlock" src="https://img.shields.io/badge/%E6%B8%B8%E6%88%8F-Deadlock-3b3223?style=flat-square">
  <a href="https://github.com/Deadworks-net/deadworks"><img alt="基于 Deadworks" src="https://img.shields.io/badge/%E5%9F%BA%E4%BA%8E-Deadworks-6fa99a?style=flat-square"></a>
</p>

## 能做什么

- **一键开服**：只要一台装了 Deadlock 的 Windows 电脑。第一次开服自动下载服务器组件（约 40 MB），不修改游戏目录，也不用端口转发。
- **自建玩法**。从空白开始，给两队安排技能、装备和体型，设置热身时间或允许重复英雄。保存后可以反复使用，也可以复制一份再改。
- **22 个事件**：换技能、改商店、全员变巨人、全图迷失者抉择……可以当整局规则，也可以放进随机事件池。
- **标准开局**：出生点热身、开场动画、滑索出发、自动分路，和匹配的对局一样。
- **对局页**：大幅小地图实时显示英雄、兵线、野怪、建筑和两队能上的绳索，旁边的记分板列出比分、双方的魂和 12 名玩家的击杀/死亡/助攻；可以换队、踢人、加机器人、暂停、重新开始比赛。
- **对局录像**：每局自动录成 demo，在游戏里用 `playdemo` 回放，保留几天自己选。

## 开始

需要：Windows 10 或 11、通过 Steam 安装的 Deadlock。界面需要 WebView2，Windows 11 自带，Windows 10 装了 Edge 一般也有。

1. 到 [Releases](../../releases) 下载 `Chaoslock.exe`，双击运行。
2. 第一次启动会自动准备服务器组件（约 40 MB）。在「开局」点「新建玩法」，按需添加规则，点「保存并选用」。回到「开局」设置地图、人数和密码，点「开服」。
3. 服务器就绪后，顶部会显示加入命令 `connect [A:1:…]`，点旁边的复制按钮发给朋友。
4. 朋友在 Deadlock 的「设置 → 选项」里打开「启用控制台」，进游戏按 **F7**，粘贴命令回车。

![首次打开时可以新建玩法并设置房间](docs/images/home.png)

你自己在开服的这台电脑上玩，也是同样操作。窗口要一直开着，关掉窗口服务器会一起停止。

**连接方式**（开局页右侧）：

- **Steam 中继**（默认）：不用端口转发。加入命令每次开服都会变，重开后要重新发给朋友。
- **直连 IP**：需要在路由器把 UDP 端口（默认 27015，在「设置」里改）转发到这台电脑，朋友用 `connect 你的公网IP:27015`。

## 创建自己的玩法

玩法库只显示你保存的玩法。想打普通对局，直接保存一份空白玩法即可。想改规则，可以从下面几处开始。

- **整局规则**决定整场比赛的效果。「技能组」里可以让所有人共用一套技能，也能给两队分别换招。比如只把隐王方的二技能换成束缚之爪，其余技能保留。
- **物品与效果**可以按队伍发装备，或单独开启物品效果。
- **随机事件**可以设置首次触发时间、间隔、事件池权重和 Boss 额外事件。与整局规则冲突的事件会自动跳过。
- **对局设置**可以改热身时间、重复选人、锁定英雄和开场动画。时间栏支持滚轮和上下方向键，按住 Shift 一次调五档。

![组合开局装备和隐身规则的示例](docs/images/mode-editor.png)

「开局」页可以快速调整选中的玩法。想保留原来的配置，点「编辑玩法」，从右上角的「更多操作」选择「复制为草稿」。

开服后，「对局」页显示当前玩法、事件倒计时、额外事件。左边是实时的小地图，右边是记分板：比分、双方的魂和领先多少，下面两队每人的等级、血量、击杀/死亡/助攻和魂。鼠标指向一行，地图上那个英雄会放大；也可以在这里换队、踢人、加机器人：

![对局页](docs/images/live.png)

## 对局录像

每局开始时自动录成 demo（SourceTV），「录像」页列出每一局的时间、地图、时长和大小，可以下载或删除；右上角能关掉自动录制、选择录像保留多久（默认 3 天，过期自动删除）。

回放：把 `.dem` 文件放进自己 Deadlock 的 `game/citadel/replays/`，在游戏控制台输入 `playdemo replays/文件名`。

![录像页](docs/images/replays.png)

## 事件

「整局」打勾的效果也能通过整局规则组合出来。所有事件都可以放进随机事件池。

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

在「设置」页点「导出日志」，把日志文件发给开发者。

</details>

<details>
<summary><b>怎么更新？</b></summary>

新版本只在 [Releases](../../releases) 发布，插件已经内置在程序里。下载新的 `Chaoslock.exe` 替换原来的即可，设置和玩法都会保留。

</details>

## 开发

- [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)：项目结构、构建、界面开发、发布、控制台命令和配置
- [docs/EVENTS.md](docs/EVENTS.md)：每个事件和开局流程的实现细节、已知限制
- [docs/PAYLOAD.md](docs/PAYLOAD.md)：推车玩法的需求（待实现）
- [TESTING.md](TESTING.md)：还没实测过的项目

## 致谢

服务器跑在 [Deadworks](https://github.com/Deadworks-net/deadworks) 上。横幅的图标由 Deadworks 的图标改色而来（MIT 许可，© Deadworks，许可证见 [docs/images/src/LICENSE-deadworks.txt](docs/images/src/LICENSE-deadworks.txt)）。
