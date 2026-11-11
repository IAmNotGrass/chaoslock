# Deadlock Chaos Events

一个 [Deadworks](https://github.com/Deadworks-net/deadworks) 插件：正常打一局 Deadlock，每隔几分钟随机触发一个事件，持续到下一个事件开始为止。

| 事件 id | 名称 | 效果 |
|---|---|---|
| `ability_shuffle` | 技能大乱炖 | 把本局所有英雄的技能放进池子，每人随机发 3 个普通技能和 1 个大招；已加的技能点跟着槽位走，事件结束后换回原技能 |
| `legendary_item` | 传说降临 | 每人获得一件随机的 Street Brawl 传说物品，事件结束后收回（可配置为保留） |
| `werewolf` | 狼人之夜 | 所有人获得 Silver 大招的狼人状态 |
| `shrink` | 缩小药水 | 所有人缩小 |
| `enhanced_shop` | 黄金商店 | 事件期间买的物品都是加强版（游戏 convar `citadel_item_purchases_force_enhanced`），事件结束后物品保持加强 |
| `corrupted_shop` | 异化商店 | 事件期间买的物品都是异化版（`citadel_item_purchases_force_corrupted`），同上 |
| `no_cooldown` | 技能无限 | 技能用完下一帧就冷却完毕（`NoCooldownIncludeItems` 可让主动物品也无冷却） |
| `infinite_duration` | 永恒之力 | 英雄技能给自己和队友上的增益不会到期，事件结束时恢复原本的持续时间；对敌人的减益不受影响 |
| `rift_troopers` | 裂隙大军 | 双方所有兵线小兵变成裂隙兵：体型、血量、伤害按配置放大（默认 1.3 倍体型、2 倍血量、1.5 倍伤害），新刷出来的兵也一样，事件结束后恢复 |
| `friendly_fire` | 背刺时刻 | 开启游戏的 `mp_friendlyfire`，事件结束后恢复 |
| `rejuv_stones` | 复活石雨 | 在导航网格上随机取 6 个互相隔开的位置，各生成一个复活石（中路 Boss 掉的 Rejuvenator），事件结束时没被捡的会消失 |

事件流程：开局 `FirstEventDelaySeconds` 秒后触发第一个事件 → 每 `IntervalSeconds` 秒切换一次 → 每次切换前 `WarningSeconds` 秒发预告。玩家重生或中途加入时，会自动补上当前事件的效果（技能乱炖除外，中途加入的玩家保留自己的技能）。

## 一键开服（ChaosServer.exe）

只装了 Deadlock 的 Windows 电脑，到 [Releases](../../releases) 下载 `ChaosServer.exe` 双击运行。这是一个图形界面程序：

- **启动服务器**：自动找到 Deadlock，下载最新的 Deadworks 和 .NET 10 运行时（私有的一份，不安装到系统，不需要管理员权限），在独立目录里搭好服务器、装好本插件，并把本机最近登录的 Steam 账号设为管理员。服务器在后台运行，没有单独的控制台窗口。
- **加入命令**：服务器就绪后，窗口上方显示 `connect [A:1:...]`，点「复制」发给朋友。默认使用 Steam 中继（SDR），开服的人不需要端口转发。这个地址每次开服都会变。
- **日志与控制台**：服务器输出实时显示，底部命令框通过 RCON 发送任意服务器命令。
- **事件测试**：每个事件、事件循环、加机器人、购买探测都有按钮。
- **设置 / 文件**：服务器名称、密码、地图、连接方式；一键打开插件配置、服务器目录、探测日志，导出日志。

关闭窗口时服务器会一起停止（Windows Job Object 保证即使程序崩溃，服务器也不会残留在后台）。

### 隔离：会不会影响正常玩游戏？

不会。Deadworks 官方文档的做法是把它解压进游戏目录；正常从 Steam 启动时运行的是 `deadlock.exe`，并不会加载这些文件，但游戏目录里毕竟多了东西。ChaosServer 采用 Deadworks 官方启动器同样的做法，**完全不往游戏目录里写任何文件**：

- 服务器目录在 `%LOCALAPPDATA%\DeadlockChaos`（游戏不在 C 盘时，放在游戏所在盘的 `X:\DeadlockChaos`）。
- `.vpk/.dll/.exe` 这类大文件用 NTFS **硬链接**指向游戏文件：不额外占空间，服务器也只读不写；其余小文件复制一份。
- Deadworks、插件、改过的 `gameinfo.gi`、服务器配置都只存在于服务器目录里。
- 游戏更新后，下次运行 ChaosServer 会自动重新同步有变化的文件。

两点注意：服务器运行期间 Steam 可能没法更新游戏（文件被占用），关掉服务器再更新即可；`gameinfo.gi` 等文件只在服务器目录里修改，客户端玩家什么都不用装。

## 下载插件（已有 Deadworks 服务器）

每次推送到 `main`，GitHub Actions 都会自动编译，在 **Actions → 最新一次 build → Artifacts** 里下载。推送 `v*` 标签会自动发布 Release，附带 `ChaosServer.exe` 和 `ChaosEventsPlugin.zip`。CI 编译时使用的 Deadworks 版本写在 [build.yml](.github/workflows/build.yml) 的 `DEADWORKS_REF` 里。

## 构建

需要 .NET 10 SDK。插件引用 Deadworks 的 `DeadworksManaged.Api.dll`，位置在 `<Deadlock>/game/bin/win64/managed/`，也可以从 Deadworks 源码 `managed/DeadworksManaged.Api` 自己编译出来。

```bash
dotnet build ChaosEventsPlugin -c Release -p:DeadworksManagedDir=/path/to/managed
```

在 Windows 服务器上，如果 Deadlock 装在默认路径，直接 `dotnet build` 就行。构建完成后会自动复制到 `managed/plugins`，正在运行的服务器会热重载。加 `-p:DeployToGame=false` 可以跳过复制。

## 部署

**Linux（Docker，官方镜像跑在 Wine 下）**，按 Deadworks README 的 *Hosting on Linux* 一节起好服务器，然后：

```bash
cp bin/Release/net10.0/ChaosEventsPlugin.dll ./plugins/
cp -r configs/ChaosEventsPlugin ./configs/
```

**Windows**：把 dll 放进 `<Deadlock>/game/bin/win64/managed/plugins/`，把 `configs/ChaosEventsPlugin/` 放进 `<Deadlock>/game/bin/win64/configs/`。

> 一定要复制仓库里的配置文件。Deadworks 自动生成配置时会把中文转成 `\uXXXX` 转义，没法直接编辑。

## 管理命令

需要 `chaos.admin` 权限（服务器控制台默认拥有所有权限；给玩家授权见 Deadworks 文档 *Set up admins*）。

| 命令 | 作用 |
|---|---|
| `chaos_list` | 列出所有事件和当前状态（不需要权限） |
| `chaos_start` | 手动开始事件循环 |
| `chaos_stop` | 停止循环，并撤销当前事件 |
| `chaos_next [事件id]` | 立刻触发下一个事件，或指定某个事件（测试用） |
| `chaos_bot [数量] [ally/enemy]` | 在身边加机器人，方便一个人测试 |
| `chaos_debug on/off` | 购买探测：记录商店相关的流量（见下文） |
| `chaos_items` | 在聊天里列出自己的所有物品、槽位和升级标记 |
| `chaos_dupetest <物品>` | 给自己再发一件已经拥有的物品，测试游戏是否允许重复物品 |

## 配置

`configs/ChaosEventsPlugin/ChaosEventsPlugin.jsonc`，修改后会自动重载。

- `Events.<id>.Enabled / Weight`：开关事件、调整出现概率。
- `Events.<id>.Title / Description`：屏幕公告文字。
- `LegendaryItems`：内部物品名 → 聊天里显示的名字。游戏不认识的名字会在加载时跳过，并写进服务器日志。
- `ShuffleExtraAbilities / ShuffleExtraUltimates`：额外加入技能池的技能（内部名，见 [deadworks.net/db](https://deadworks.net/db)）。人少的时候技能池很小，可以加一些进去。
- `RejuvCount / RejuvMinSpacing`：复活石数量和最小间距。`RejuvRemoveOnEnd`：事件结束时是否清掉没被捡的复活石。
- `ShrinkScale`：缩小倍率。`WerewolfModifier`：狼人事件使用的 modifier。

## 购买探测（为"可购买重复物品"事件做准备）

在服务器上执行 `chaos_debug on`，然后在商店里买、卖几件东西，再对某件已拥有的物品执行 `chaos_dupetest upgrade_sprint_booster` 之类的命令。所有记录都写进服务器目录下的 `game/bin/win64/chaos_probe.log`，内容包括：

- 客户端发给服务器的命令（购买是否走控制台命令，以及命令名和参数）；
- 购买、升级、出售时的魂魄变化；
- 游戏发出的"购买成功"通知（物品 ID），以及当时的背包快照；
- `chaos_dupetest` 的结果：游戏是否接受同一件物品的第二份，以及它会出现在哪个槽位。

把这个日志发过来，就能确定重复物品走哪条路实现。

## 需要实测确认的地方

完整的测试步骤见 [TESTING.md](TESTING.md)。

以下几点只按 API 写出来、编译通过了，还没在真实服务器上跑过：

1. **狼人事件**：给非 Silver 英雄加 `ability_werewolf_transformation/werewolf` modifier，可能只有属性变化，没有狼人模型；也可能完全不生效（日志里会出现 `AddModifier ... failed`）。如果不行，备选方案是给每人临时加上 Silver 的大招技能再强制释放。
2. **传说物品名**：配置里后 4 个（Celestial Blessing、Nullification Burst、Seraphim Wings、Haunting Shot）对应的内部名是猜的。加载日志会告诉你哪些名字不存在。
3. **技能乱炖**：有些技能依赖配套的 innate 或被动（例如 `*_trigger`），单独拿过来可能不完整。
4. **复活石**：用代码生成的复活石，捡起后的效果是否和中路 Boss 掉的一样；随机位置会不会落在奇怪的地方（日志会打印坐标）。
5. **商店 convar**：这两个 convar 有可能只在作弊模式下生效。
6. **ChaosServer.exe**：只在 Linux 上交叉编译过，没在 Windows 上跑过，第一次运行请留意报错。
7. **友伤**：Deadlock 是否真的遵循 `mp_friendlyfire` 还不知道。如果不生效，要在 Deadworks 原生层挂钩伤害过滤，工作量大不少。
8. **永恒之力**：靠修改 modifier 的 `m_flDuration` 实现；如果游戏在创建时就算好了过期时间，这个改动就不会生效。另外，由技能自己结束的效果（引导、开关类技能）不受影响。
9. **裂隙大军**：游戏原版的裂隙兵增益（`CCitadel_Modifier_KothTrooperBuff`）直接写在裂隙的数据里，没有名字，插件没法直接添加，所以现在是模拟它的三项效果，没有原版的外观特效。要换成原版，需要给 Deadworks 原生层加一个"按数据指针添加 modifier"的接口。
10. **缩小**：`SetScale` 之后碰撞箱是否一起缩小，需要实际看一下。
