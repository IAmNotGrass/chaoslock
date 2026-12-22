# 街头乱斗选物实验

下文的 BrawlLab 用于独立 Deadworks 测试服，单独验证三选二。Chaoslock 应用已经集成选物功能，默认三选一，自带等待阶段，无需安装 BrawlLab。测试基于 Deadworks 0.6.8 和游戏 build 6916。无需给加入的玩家分发文件。请勿将生成的游戏资源放进仓库、正式服或 Steam 游戏目录。

## 配置

- Hands 限 3 至 5 轮。新增的轮次沿用原版第三轮的物品等级。Picks 为每轮 3 选 1 或 3 选 2。
- 当前测试固定每回合四轮，每轮三选二。Rerolls 为 0 且 UnlimitedRerolls 关闭时，按玩家逐轮计数。原版会保留上回合未选完的牌，续选计入本回合的四轮。四轮选完后，额外的牌留到下一回合。
- Rerolls 为每回合重掷额度。UnlimitedRerolls 开启后，选物期间会把消耗的额度补回，至少保有 1 次。开启任意重掷时按游戏原本的规则处理积压轮次。
- 默认由原版游戏决定候选、附赠、稀有、传说和加强的分配。可选的 `Chances` 以 `Rare.0`、`Enhanced.0`、`Legendary.0` 等键覆盖指定回合的主候选概率，回合编号从 0 到 4，整数百分比为 0 到 100。若打包生成 `pool.json`，同时复制到独立服的 `game/bin/win64/configs/Chaoslock/brawl-pool.json`。四轮和五轮测试沿用第三轮模板，轮数改变后同一回合内的分配结果也会改变。
- 游戏在重新发牌时会产生新 ID。按玩家、回合和剩余轮数跟踪本轮已用的选择次数，重掷不补回已经用掉的选择。首选后重新发牌仍只能再选一件。

## 三选二轮盘

原版客户端可能在选完第一件后把三格都隐藏，即使服务端仍有两个候选。插件在首选约 0.9 秒后检查这一轮是否仍有一次选择、仅一件已选。若满足条件，只改变该组的网络 ID（置位 0x4000），让客户端重新显示原来的候选。玩家先一步选完第二件或已换牌时，不再处理旧选项。刷新不扣重掷，不生成新物品，也不计入四轮限额。这个标志位按当前版本常规对局的小序号设计，若原生 ID 本身已含该位则跳过刷新。

日志中 [Reopen] 的 mask 为 1、2、4 时，分别代表左、中、右一件已选。确认刷新前后 left 不变，第二件属于同一组剩余选项。只在第二次选择后进入下一轮。机器人能验证入账与轮次，轮盘是否显示需要真人客户端确认。

### 热身、结算与背包验收

使用游戏原版的计时。首回合进入 PreBuy 后有 6 秒准备，各回合有 50 秒选物上限，回合之间由引擎控制 PreScoring 和 6 秒的 Scoring。未选完或超过四轮的牌在结算期间暂停，到 Buy 才允许恢复。需要额外验证阵亡观战时的客户端交互和复活后的轮盘状态。

在 build 6916 的原版数据对照中，首回合进入 Combat 时 [Skills] 显示每个基础技能和大招的解锁位均为 1，技能点为 6，魂魄为 5600。插件不直接赋予技能等级。用 [Bag] 检查物品实体是否保留，升级消耗组件、附赠物品和单个物品的强化都会影响统计。不要把已选格的物品 ID 写为 0，独立服测试中再次选物时引擎崩溃。

## 复现

在仓库根目录设置 PowerShell 变量 `$basePak` 指向服务端原始 citadel/pak01_dir.vpk，`$stage` 指向全新的暂存目录，`$managed` 指向测试服 game/bin/win64/managed。

```powershell
dotnet run --project tests/StreetBrawl/Pack -c Release -- $basePak tests/StreetBrawl/lab.json $stage
dotnet build tests/StreetBrawl/Plugin -c Release "-p:DeadworksManagedDir=$managed"
```

仅在独立测试服安装。把生成的 pak01_dir.vpk 放在独立搜索目录，让该目录排在原版 citadel 前面。保留原版 VPK。将生成的 lab.json 放在 game/bin/win64/configs/BrawlLab，将 BrawlLab.dll 放入 managed/plugins，保持其他玩法插件关闭。每次更新游戏或改变轮数、选择数或重掷数都要重新生成并重启。地图使用 dl_midtown，测试参数包含 `+sv_hibernate_when_empty 0`。插件在原生 PreGameWait 阶段等待选边和选人。至少一名玩家入队，且已入队玩家全部有存活的英雄实体后，开始 10 秒热身。热身允许更换英雄，结束时进入对局。必须在 WaitingForPlayersToJoin 阶段就将 m_eGameMode 设为 StreetBrawl，让引擎在生成英雄时初始化技能和魂魄。请保持 citadel_gamemode_streetbrawl_enabled 的默认值。测试中通过命令行或 OnStartupServer 打开该同步开关，曾分别触发服务端启动崩溃和客户端连接崩溃。

给编译命令加 `-p:BotTest=true` 会启动六个机器人，热身时尝试为其中一个切换到未占用的英雄，并执行原生随机选物指令。无限重掷配置下还会模拟资源扣减。默认进入首回合战斗或超时后会自动退出服务器。仅机器人测试版可设置环境变量 `BRAWL_TEST_ROUNDS=5`，让服务器跳过实战并保留选物、结算，按回合输出背包记录。为了避免模拟战斗总判同一方获胜导致三回合结束，四到五回合的机器人测试在第三回合战斗时交换双方比分。真人服请使用默认编译。

日志中 [Hand] 的 picks 表示剩余选择数和总选择数，available 表示还没选过的候选数。三选二验收时，首选后应显示 picks=1/2 available=2，次选后轮数递减。首选后再重掷，确认 picks 仍为 1/2，候选可换成三件。用引擎的 drafted 日志核对购买记录。机器人模拟扣减无法验证真人客户端交互。
