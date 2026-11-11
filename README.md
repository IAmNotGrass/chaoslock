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
| `rejuv_stones` | 复活石雨 | 在导航网格上随机取 6 个互相隔开的位置，各生成一个复活石（中路 Boss 掉的 Rejuvenator），事件结束时没被捡的会消失 |

事件流程：开局 `FirstEventDelaySeconds` 秒后触发第一个事件 → 每 `IntervalSeconds` 秒切换一次 → 每次切换前 `WarningSeconds` 秒发预告。玩家重生或中途加入时，会自动补上当前事件的效果（技能乱炖除外，中途加入的玩家保留自己的技能）。

## 下载（不用自己编译）

每次推送到 `main`，GitHub Actions 都会自动编译。到仓库的 **Actions → 最新一次 build → Artifacts** 下载 `ChaosEventsPlugin`，里面有 `plugins/ChaosEventsPlugin.dll` 和 `configs/`。推送 `v*` 标签（例如 `git tag v0.1.0 && git push --tags`）会自动发布一个 Release，附带 zip 包。

CI 编译时使用的 Deadworks 版本写在 [build.yml](.github/workflows/build.yml) 的 `DEADWORKS_REF` 里，服务器升级 Deadworks 后要同步修改。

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

## 配置

`configs/ChaosEventsPlugin/ChaosEventsPlugin.jsonc`，修改后会自动重载。

- `Events.<id>.Enabled / Weight`：开关事件、调整出现概率。
- `Events.<id>.Title / Description`：屏幕公告文字。
- `LegendaryItems`：内部物品名 → 聊天里显示的名字。游戏不认识的名字会在加载时跳过，并写进服务器日志。
- `ShuffleExtraAbilities / ShuffleExtraUltimates`：额外加入技能池的技能（内部名，见 [deadworks.net/db](https://deadworks.net/db)）。人少的时候技能池很小，可以加一些进去。
- `RejuvCount / RejuvMinSpacing`：复活石数量和最小间距。`RejuvRemoveOnEnd`：事件结束时是否清掉没被捡的复活石。
- `ShrinkScale`：缩小倍率。`WerewolfModifier`：狼人事件使用的 modifier。

## 需要实测确认的地方

以下几点只按 API 写出来、编译通过了，还没在真实服务器上跑过：

1. **狼人事件**：给非 Silver 英雄加 `ability_werewolf_transformation/werewolf` modifier，可能只有属性变化，没有狼人模型；也可能完全不生效（日志里会出现 `AddModifier ... failed`）。如果不行，备选方案是给每人临时加上 Silver 的大招技能再强制释放。
2. **传说物品名**：配置里后 4 个（Celestial Blessing、Nullification Burst、Seraphim Wings、Haunting Shot）对应的内部名是猜的。加载日志会告诉你哪些名字不存在。
3. **技能乱炖**：有些技能依赖配套的 innate 或被动（例如 `*_trigger`），单独拿过来可能不完整。
4. **复活石**：用代码生成的复活石，捡起后的效果是否和中路 Boss 掉的一样；随机位置会不会落在奇怪的地方（日志会打印坐标）。
5. **商店 convar**：这两个 convar 有可能只在作弊模式下生效。
6. **缩小**：`SetScale` 之后碰撞箱是否一起缩小，需要实际看一下。
