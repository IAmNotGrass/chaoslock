# Chaoslock

一个 [Deadworks](https://github.com/Deadworks-net/deadworks) 插件：正常打一局 Deadlock，每隔几分钟随机触发一个事件，持续到下一个事件开始为止。

| 事件 id | 名称 | 效果 |
|---|---|---|
| `ability_shuffle` | 技能大乱炖 | 把本局所有英雄的技能按位置分池：1 技能只会换成别的英雄的 1 技能，2 对 2，3 对 3，大招对大招。拿到的技能取原主人当时的升级和自己这个槽位的升级中更高的那个（`ShuffleDonorUpgrades`，是否解锁看自己的槽位）；事件结束后原技能恢复成事件前的样子（期间升的级不带回，`ShuffleKeepUpgrades` 可以打开） |
| `legendary_item` | 传说降临 | 每人获得一件随机的 Street Brawl 传说物品，事件结束后收回（可配置为保留）。需要镶嵌的物品只镶到游戏允许的技能上（有的不能镶大招），优先有充能次数的技能，其次加点最多的（游戏的镶嵌选择界面在客户端，服务器打不开），屏幕中央会提示镶到了第几个技能 |
| `werewolf` | 狼人之夜 | 每个人的大招换成 Silver 的狼人变身，**满级**（三级升级全有），能量始终是满的。能量满时游戏自己会自动变身（这个技能的数据里就有"满能量自动变身"），插件不替玩家按。变身后，变身带来的计时效果会被延长到事件结束之后，一变就是整个事件；万一提前结束，冷却立刻重置，马上再变。结束时变回原样，原大招和原等级回来 |
| `goo_ball` | 魔液滚滚 | 每个人的大招换成魔液（Viscous）的滚球，**满级**。插件替玩家释放一直不成功（图标只是在闪），所以改为玩家自己按大招开滚；滚起来后滚球的计时效果被延长到事件结束之后，一直滚到事件结束；滚球中途结束的话冷却立刻重置，可以马上再滚 |
| `hotel` | 欢迎入住 | 所有人被关进 Doorman 的酒店，出来了会被重新关进去（每 0.5 秒检查），事件结束时送回进酒店前的位置。真正的大招对受害者做两件事：加上"酒店住客"状态，并传送到地图里的酒店（`doorman_victim_start`），插件两件都做。和真正的大招一样先定身、黑屏，约 0.8 秒后再出现在酒店。状态由敌方玩家作为施法者施加，来源是插件给每人加的隐藏酒店技能（不占技能栏），**大家保留自己的大招**；游戏不接受隐藏技能时自动退回换大招的做法（`HotelSwapUltimate` 可强制）。退房伤害和眩晕为 0。游戏自己的退房依赖真实施法才有的东西，所以退房由插件处理：走到酒店出口就送回原处，`HotelRecheckSeconds` 秒（默认 2）后再关进去；掉出酒店会被送回起点 |
| `hero_copy` | 千人一面 | 随机选一个英雄，所有人的四个技能都换成他的，可能是没人选的英雄。技能位置取自游戏数据里每个英雄的技能绑定（以前用的数据库顺序有 36 个英雄是错的，比如 McGinnis 的 1、3 技能对调）。加点跟着槽位走，结束后换回 |
| `lash_kit` | 鞭笞时刻 | 所有人的四个技能都换成满级的 Lash 技能（本来就玩 Lash 的人也临时满级，结束后恢复原等级；每张地图都会预加载 Lash 的资源），1、2、3 技能的冷却固定 0.5 秒（`LashCooldownSeconds`），大招保持原冷却；本来就玩 Lash 的人也吃这个冷却。结束后换回 |
| `shrink` | 缩小药水 | 所有人缩小 |
| `enhanced_shop` | 加强商店 | 事件期间买的物品都是加强版（游戏 convar `citadel_item_purchases_force_enhanced`），事件结束后物品保持加强 |
| `corrupted_shop` | 异化商店 | 事件期间买的物品都是异化版（`citadel_item_purchases_force_corrupted`），同上。**只对 3、4 级物品有效**：1、2 级和传说物品在游戏数据里没有异化版（没有 `m_CorruptedItemInfo`，异化惩罚表里 1、2 级的数值也都是 0） |
| `no_cooldown` | 技能无限 | 用游戏自带的冷却上限开关 `citadel_ability_cooldown_max`，事件期间所有冷却固定为 0.1 秒；同时英雄技能给自己和队友的增益不会到期，结束时恢复（对敌人的减益不受影响） |
| `rift_troopers` | 裂隙大军 | 双方所有兵线小兵变成裂隙兵。优先用**游戏自己的裂隙兵增益**：它定义在裂隙的占领区（`citadel_koth_cashin` 的 `kothtrooper`），1 级是 +100% 血量、+100% 伤害、30% 灵抗、25% 近战抗性、1.57 倍体型，带原版的外观（`RiftUseGameBuff`）。游戏不接受时，按同样的 1 级数值模拟。事件开始时场上的兵立刻变；新刷的兵落地站稳后才变（在空中变大会掉出地图）。游戏的兵线是回收再利用的：死掉的兵被藏起来、下一波再叫醒，所以插件记住地图上所有小兵，而不是只看新生成的，万一刚变大就往下掉，会被放回原地并恢复原大小。**和真正的裂隙兵一样不给魂魄**：它们挨到致命一击时直接从地图上移除，不触发死亡，所以没有魂魄也没有魂球 |
| `rapid_stamina` | 耐力速回 | 耐力从空到满只要 `StaminaRefillSeconds` 秒（默认 1.5 秒） |
| `stealth` | 隐身对决 | 事件期间每人发一件暗影织纹（Shadow Weave），并持续带着它的隐身效果。开枪、放技能、用物品或打中人时隐身消失，`StealthRevealSeconds` 秒（默认 1.5 秒）后自动重新隐身。结束后收回物品（本来就有的人保留） |
| `seraphim_wings` | 炽天使降临 | 每人获得炽天使之翼（`upgrade_icarus_wings`），结束后收回；本来就有的人不受影响 |
| `melee_fists` | 铁拳时刻 | 所有人的物品暂时收起，换成全部近战物品的加强版（`MeleeItems`，游戏里现在只有 8 件：Hex-Sealed Knuckles 已被游戏禁用），同时被沉默和缴械（只用不带其他效果的沉默和缴械），**不能买卖物品**：玩家的购买、出售指令直接被服务器拒绝并关掉商店界面，基地商店也一样。结束后收回近战物品、还回原来的物品（加强/异化、镶嵌位置、物品层数都保留） |
| `plants_zombies` | 植物大战僵尸 | 随机一队当僵尸：二技能换成 Graves 的束缚之爪（Grasping Hands）、大招换成借来的判决（Borrowed Decree）；另一队当植物：一技能换成 McGinnis 的迷你炮台、三技能换成灵体墙。这几个技能事件期间**满级**（结束后回到原来的等级），冷却固定（迷你炮台是按充能恢复的，充能恢复时间也一样固定）：僵尸 10 秒（`PvzZombieCooldownSeconds`），植物的迷你炮台 0.5 秒（`PvzTurretCooldownSeconds`）、灵体墙 2 秒（`PvzPlantCooldownSeconds`）。原技能、加点和层数结束后换回 |
| `giants_tiny` | 巨人国与小人国 | 随机一队整个事件都是加强版巨像（Colossus：45% 双抗、+30% 近战伤害、1.4 倍体型，不带减速光环），另一队是加强版缩小射线（0.35 倍体型、+7 m/s 移速、+40% 射速）。数值见配置 `GiantValues` / `TinyValues` |
| `all_flex_slots` | 槽位全开 | 双方 4 个弹性槽位立刻全部解锁，**持续到本局结束**，每局最多一次（两队都已经靠推塔解锁完时不会抽到）。做法和游戏自己的解锁函数完全一样（`citadel_unlock_flex_slots` 背后的那段代码）。物品总数的上限仍在：弹性槽也放满后，再买还是要先卖 |
| `friendly_fire` | 背刺时刻 | **暂时下线**：游戏不理会 `mp_friendlyfire`，以后再实现 |
| `rejuv_stones` | 复活石雨 | 在导航网格上随机取 6 个互相隔开的位置，各生成一个复活石（中路 Boss 掉的 Rejuvenator），事件结束时没被捡的会消失 |
| `sinners_sacrifice` | 迷失者狂欢 | 在地图上随机取 30 个互相隔开的位置（`SinnersCount`、`SinnersMinSpacing`），各生成一个迷失者抉择。在游戏代码里，它的"充能"就是血量：血量在 2 到 100 之间时灯带全亮在闪，这时一下能打碎它的近战才算成功。所以插件把它们的血量设成 2，并把它们放进"灯在闪"的状态：一生成就是满充能，第一下重击拿走魂魄和 4 个增益，轻击拿一个增益（事件期间改游戏数据里每次成功掉落的增益数，`SinnersHeavyBuffs` / `SinnersLightBuffs`，结束后恢复）。日志会记下一下打碎时实际给了多少魂，如果比正常打少，可以用 `SinnersBonusSouls` 补。结束时没被打的会消失 |
| `duplicate_items` | 重复购买 | 事件期间，已经有的物品在商店里可以再买一件（按物品等级的价格：800/1600/3200/6400）。游戏本身会拒绝买已有的物品，所以插件接管这次购买：扣魂、用 AddItem 再加一件。买到的副本事件结束后保留。游戏商店对已有的物品只显示「卖出」，这是客户端自己的判断（它看的「已拥有物品」列表同时决定物品栏显示什么，游戏还会不停刷新它），所以事件期间在商店里点已有物品的「卖出」会改成再买一件（日志里这个点击发的是 `sellitem 物品名`）；要卖东西用右下角物品栏，或等事件结束。F7 控制台输入 `buyitem 物品名` 也能买。卖出有两件以上的物品时，游戏会把所有副本一起卖掉，所以插件接管这种卖出（不论事件是否进行）：只卖掉一件，退一半价格。效果能不能叠加看物品：测过额外生命每件都加血，治疗仪式的副本会互相覆盖 |

事件流程：开局 `FirstEventDelaySeconds` 秒后触发第一个事件 → 每 `IntervalSeconds` 秒（默认 90）切换一次 → 每次切换前 `WarningSeconds` 秒发预告。玩家重生或中途加入时，会自动补上当前事件的效果（技能乱炖除外，中途加入的玩家保留自己的技能）。

**额外事件**：任意一个 Walker 或中路 Boss 被击倒时，立刻再随机启动一个额外事件，持续 `BonusDurationSeconds` 秒（默认 3 分钟），和定时事件同时生效、互不影响。额外事件不会抽到正在生效的事件，加强商店和异化商店也不会同时出现。哪些单位会触发由 `BonusTriggers` 配置（默认 `npc_boss_tier2` = Walker，`npc_super_neutral` = 中路 Boss）。

## 比赛控制

- **暂停 / 继续**：Chaoslock 开服程序顶部按钮，或 `dw_chaos_pause` / `dw_chaos_unpause`（打开 `sv_pausable` 后调用游戏自带的 `setpause` / `unpause`；不打开的话游戏会静默忽略暂停），用来等朋友进服。暂停期间事件倒计时和额外事件的 3 分钟都会停住（插件按扣除暂停时间的比赛时钟计时）。
- **重新开始比赛**：顶部按钮，或 `dw_chaos_restart [热身秒数]`。重新加载当前地图，走标准开局：所有人在出生点热身 `WarmupSeconds` 秒（默认 45），然后滑索出发。没有大厅的服务器开局时会直接跳过热身，所以由插件拦住"热身 → 比赛开始"的切换，时间到了再亲自开始比赛。服务器刚启动时的第一局也一样会先热身，方便等朋友进来。
- **开场动画**：热身结束、比赛开始时播放标准对局那段展示 Hidden King / Archmother 的开场动画。游戏默认只在有匹配大厅时播放，插件开服时把游戏自己的开关 `citadel_cinematic_intro_enabled` 设为 1（`CinematicIntro`，默认开）。「事件测试」页的「重放开场动画」可以随时再播一次。
- **热身屏障**：热身期间开启基地出口的屏障，不让人提前出去，热身结束关掉（`WarmupBarriers`）。dl_midtown 的屏障是名为 `amber_spawn_block_brush` / `sapphire_spawn_block_brush` 的 func_brush（以前找的 `func_spawn_blocker` 这张地图没有，所以屏障没出现）。
- **附属技能**：有些技能要配套的附属技能才能完整使用（例如口袋飞行斗篷的传送是单独的 `synth_plasma_flux_trigger`）。换技能类事件给出这类技能时，会把游戏数据里列出的附属技能（`m_mapDependentAbilities`，见 `Events/DependentAbilities.cs`）一起加上、换回时拿掉；武器类附属不加。
- **锁定英雄**：比赛开始后，游戏内菜单的换英雄指令（`selecthero` 等）会被拒绝，热身期间仍可以换（`LockHeroes`）。点击换英雄时的语音由玩家自己的客户端播放，服务器拦不住。
- **所罗门**：换技能类事件会先把所罗门（以及借了所罗门技能的人）在场上的棋子全部清掉，再换技能；事件结束还原前也一样。以前棋子在技能被拿走后失去主人，会消失甚至让服务器崩溃，所以所罗门曾被排除在换技能之外（`KitSwapExcludedHeroes`，现在默认是空的）。
- **自动分路**：热身期间每秒、以及开局那一刻，把每队按 `LanePriority` 分到各条线：1 人走中路，2 人走中路和黄线，3 人每条线一个，更多人依次轮流。dl_midtown 上 Blue 是中路，Yellow 和 Purple（小地图上显示为绿色）是两侧。同时写入控制器的分路和英雄身上的滑索线路颜色（`m_eZipLineLaneColor`，滑索出发读的是这个）。分配结果会写进日志（`[Chaos] team 2 lanes: …`）。

## 一键开服（Chaoslock.exe）

只装了 Deadlock 的 Windows 电脑，到 [Releases](../../releases) 下载 `Chaoslock.exe` 双击运行：选一个玩法，点开服，把顶部的加入命令发给朋友。

界面是打包在 exe 里的网页（`ChaoslockServer/ui/`），用 Windows 自带的 WebView2 显示（Windows 11 自带，Windows 10 装了 Edge 也有）。没有 WebView2、它启动失败，或者用 `Chaoslock.exe --classic` 打开时，会改用旧版界面。在浏览器里直接打开 `ui/index.html` 能看到用假数据驱动的预览（`mock.js`），改界面时用。

- **开局**：玩法卡片（内置的混沌模式、加强商店局、火力全开、铁拳局……和自己做的），右边是这个玩法的规则，加上地图、人数、密码、Steam 中继 / 直连 IP，点「以「X」开服」。第一次开服前会列出准备情况：找到 Deadlock、下载服务器组件（约 40 MB）、链接游戏文件（不下载、不占额外空间）。服务器运行时选别的玩法，按钮变成「切换到「X」」：写入新玩法的设置、重新开始比赛，玩家留在服务器里。
- **对局**：当前玩法和规则、地图、开服时长、当前事件和倒计时、额外事件、玩家列表（换队、踢出）、加机器人、暂停 / 继续 / 重新开始比赛。数据来自插件每两秒输出一次的 `[Chaos/state]` 行，这些行不显示在日志里。
- **玩法**：内置玩法只展示规则说明，可以「复制为我的玩法」再改：整局规则（会冲突的规则不能同时选，有的事件还不支持整局）、随机事件和权重、Boss 额外事件、热身时长、锁定英雄、允许重复英雄、开场动画。自己的玩法存在 `%LOCALAPPDATA%\Chaoslock\modes.json`。开服或切换时，玩法写进插件配置（`Rules`、`ModeName`、`AutoStart`、事件权重、`BonusOnBossKill` 等），允许重复英雄用游戏自带的 `citadel_allow_duplicate_heroes`。
- **高级**（在「设置」打开开发者模式才显示）：服务器日志和命令框、每个事件的触发按钮、事件循环、工具、购买探测、文件。
- **设置**：服务器名称、直连端口、Deadlock 目录、保存日志、开发者模式、检查更新。

改名前的版本（`ChaosServer.exe`、插件 `ChaosEventsPlugin.dll`、`DeadlockChaos` 文件夹）自动更新到这一版后会自己迁移：程序把自己复制成 `Chaoslock.exe` 重新打开并删掉旧 exe，数据文件夹改名为 `Chaoslock`，删掉旧插件，事件设置搬到 `configs/Chaoslock/Chaoslock.jsonc`。指向旧 exe 的快捷方式需要重新建。

### 自动更新（自己的更新服务器）

不想每次都去 Releases 下载的话，可以在自己的服务器上放一个网址目录，里面是 `latest.json`、`Chaoslock.dll` 和（可选）`Chaoslock.exe`，然后在「服务器设置」页的「更新地址」填这个目录的网址。默认已经填好项目自己的更新服务器 `http://74.82.198.36/chaos/`，清空就不再自动更新。

- Chaoslock 开服程序打开时、每次启动服务器前、以及运行中每分钟检查一次。有更新时窗口顶部出现一条提示，左下角显示程序和插件的版本号。
- **新插件**：校验 SHA-256 后放进正在运行的服务器的插件目录，Deadworks 会自动热加载（正在进行的事件先结束；需要预加载英雄资源的换大招类事件要到下一张地图才可用）。下载的插件也会缓存下来，之后每次启动服务器都用它（除非 exe 里带的插件更新）。
- **新开服程序**：在后台下载（大约 50 MB，断了会从断点继续，不影响插件更新），下载好后替换掉 exe，右上角出现「重启以更新到 vX」，点一下重启生效。

发布用 `tools/publish-update.sh <版本> <插件 dll> [Chaoslock.exe] <目标>`，目标可以是 `user@host:/var/www/chaos/`（用 scp 上传）或本地目录。脚本先传文件、最后传 `latest.json`，客户端不会读到指向缺失文件的清单。

关闭窗口时服务器会一起停止（Windows Job Object 保证即使程序崩溃，服务器也不会残留在后台）。

### 隔离：会不会影响正常玩游戏？

不会。Deadworks 官方文档的做法是把它解压进游戏目录；正常从 Steam 启动时运行的是 `deadlock.exe`，并不会加载这些文件，但游戏目录里毕竟多了东西。Chaoslock 开服程序采用 Deadworks 官方启动器同样的做法，**完全不往游戏目录里写任何文件**：

- 服务器目录在 `%LOCALAPPDATA%\Chaoslock`（游戏不在 C 盘时，放在游戏所在盘的 `X:\Chaoslock`）。
- `.vpk/.dll/.exe` 这类大文件用 NTFS **硬链接**指向游戏文件：不额外占空间，服务器也只读不写；其余小文件复制一份。
- Deadworks、插件、改过的 `gameinfo.gi`、服务器配置都只存在于服务器目录里。
- 游戏更新后，下次运行 Chaoslock 开服程序会自动重新同步有变化的文件。

两点注意：服务器运行期间 Steam 可能没法更新游戏（文件被占用），关掉服务器再更新即可；`gameinfo.gi` 等文件只在服务器目录里修改，客户端玩家什么都不用装。

## 下载插件（已有 Deadworks 服务器）

每次推送到 `main`，GitHub Actions 都会自动编译，在 **Actions → 最新一次 build → Artifacts** 里下载。推送 `v*` 标签会自动发布 Release，附带 `Chaoslock.exe` 和 `Chaoslock-plugin.zip`。CI 编译时使用的 Deadworks 版本写在 [build.yml](.github/workflows/build.yml) 的 `DEADWORKS_REF` 里。

## 构建

需要 .NET 10 SDK。插件引用 Deadworks 的 `DeadworksManaged.Api.dll`，位置在 `<Deadlock>/game/bin/win64/managed/`，也可以从 Deadworks 源码 `managed/DeadworksManaged.Api` 自己编译出来。

```bash
dotnet build Chaoslock -c Release -p:DeadworksManagedDir=/path/to/managed
```

在 Windows 服务器上，如果 Deadlock 装在默认路径，直接 `dotnet build` 就行。构建完成后会自动复制到 `managed/plugins`，正在运行的服务器会热重载。加 `-p:DeployToGame=false` 可以跳过复制。

## 部署

**Linux（Docker，官方镜像跑在 Wine 下）**，按 Deadworks README 的 *Hosting on Linux* 一节起好服务器，然后：

```bash
cp bin/Release/net10.0/Chaoslock.dll ./plugins/
cp -r configs/Chaoslock ./configs/
```

**Windows**：把 dll 放进 `<Deadlock>/game/bin/win64/managed/plugins/`，把 `configs/Chaoslock/` 放进 `<Deadlock>/game/bin/win64/configs/`。

> 一定要复制仓库里的配置文件。Deadworks 自动生成配置时会把中文转成 `\uXXXX` 转义，没法直接编辑。

## 管理命令

命令只在控制台里可用，不提供聊天框版本。Deadworks 会给插件的控制台命令加上 `dw_` 前缀，所以实际输入的是 `dw_chaos_next` 这样的形式：

- **Chaoslock 开服程序界面**：按钮和命令框都可以用，命令框里输入 `chaos_` 开头的命令会自动补上 `dw_`；
- **服务器控制台**：直接输入 `dw_chaos_next shrink`，不需要权限；
- **游戏控制台（F7）**：输入 `dw_chaos_next shrink`，需要 `chaos.admin` 权限（Chaoslock 开服程序会自动给开服的人；其他人授权见 Deadworks 文档 *Set up admins*）。`chaos_items`、`chaos_dupetest` 作用于自己的英雄，只能在游戏控制台里用。

下表省略了 `dw_` 前缀：

| 命令 | 作用 |
|---|---|
| `chaos_list` | 列出所有事件和当前状态（不需要权限） |
| `chaos_start` | 手动开始事件循环 |
| `chaos_stop` | 停止循环，并撤销当前事件 |
| `chaos_next [事件id]` | 立刻替换定时事件，可以指定某个事件（测试用） |
| `chaos_pause` / `chaos_unpause` | 暂停 / 继续游戏 |
| `chaos_restart [热身秒数]` | 重新开始比赛（热身 → 滑索出发 → 自动分路） |
| `chaos_bonus [事件id]` | 立刻启动一个额外事件，效果等同于 Boss 被击倒 |
| `chaos_bot [数量] [ally/enemy]` | 在身边加机器人，方便一个人测试 |
| `chaos_debug on/off` | 购买探测：记录商店相关的流量（见下文） |
| `chaos_items` | 在自己的游戏控制台里列出所有物品、槽位和升级标记 |
| `chaos_dupetest <物品>` | 给自己再发一件已经拥有的物品，测试游戏是否允许重复物品 |

## 配置

`configs/Chaoslock/Chaoslock.jsonc`。开服程序会在开服和切换玩法时按玩法写入（见上面的「玩法」页）。直接改文件的话，Deadworks 不会自动发现修改，要执行 `dw_reloadconfig ChaosEventsPlugin`。重新加载不会打断正在进行的事件。

- `UnseenEventBoost`（默认 3）：本局还没出现过的事件，抽取权重乘以这个倍数；出现过 n 次的除以 1 + n。模拟一局 18 次抽取、18 个事件：原来平均能见到 11.9 个不同事件，现在约 15.4 个，同一个事件最多重复从约 3 次降到约 2 次。设为 1 就是纯按权重抽。

- `Rules`：整局规则，比赛开始约 10 秒后（开场动画之后）启动，比赛结束才停；随机事件不会抽到它们和与它们冲突的事件。`ModeName`：玩法名，开局时在屏幕上公告。这两项和下面几项一般由开服程序按所选玩法写入。
- `AutoStart`：是否有定时随机事件（关掉后整局规则和 Boss 额外事件照常）。`BonusOnBossKill`：打倒 Boss 时是否触发额外事件。
- `Events.<id>.Enabled / Weight`：开关事件、调整出现概率。
- `Events.<id>.Title / Description`：屏幕公告文字。
- `LegendaryItems`：内部物品名 → 聊天里显示的名字。游戏不认识的名字会在加载时跳过，并写进服务器日志。
- `ShuffleExtraAbilities / ShuffleExtraUltimates`：额外加入技能池的技能（内部名，见 [deadworks.net/db](https://deadworks.net/db)）。人少的时候技能池很小，可以加一些进去。
- `RejuvCount / RejuvMinSpacing`：复活石数量和最小间距。`RejuvRemoveOnEnd`：事件结束时是否清掉没被捡的复活石。
- `ShrinkScale`：缩小倍率。`WerewolfModifier`：狼人事件使用的 modifier。

## 购买探测（为"可购买重复物品"事件做准备）

在服务器上执行 `chaos_debug on`，然后在商店里买、卖几件东西，再对某件已拥有的物品执行 `chaos_dupetest upgrade_sprint_booster` 之类的命令。所有记录都写进服务器目录下的 `game/bin/chaos_probe.log`（服务器日志里的 `[Chaos/probe]` 行也是同样的内容），内容包括：

- 客户端发给服务器的命令（购买是否走控制台命令，以及命令名和参数）；
- 购买、升级、出售时的魂魄变化；
- 游戏发出的"购买成功"通知（物品 ID），以及当时的背包快照；
- `chaos_dupetest` 的结果：游戏是否接受同一件物品的第二份，以及它会出现在哪个槽位。

把这个日志发过来，就能确定重复物品走哪条路实现。

## 需要实测确认的地方

完整的测试步骤见 [TESTING.md](TESTING.md)。

下面是实现上需要留意的地方；哪些已经实测通过，以 TESTING.md 里的 ✅ 标记为准：

1. **换大招类事件（狼人、魔液、酒店、复制英雄）**：借用的英雄资源必须在地图开始时预加载，否则引擎会崩溃。插件每张地图预加载 Silver、Viscous、Doorman，外加 `HeroCopyPrecacheCount`（默认 4）个随机英雄给"千人一面"用，加载时间会稍微变长。"强制释放大招"靠插件替玩家按下技能实现，滚球这类可以再按一次取消的技能，插件只在它没在生效时才按。
1b. **狼人事件**：直接给其他英雄加狼人状态会让服务器崩溃，现在改为把大招换成 Silver 的变身技能。其他英雄的模型变身时会怎样（变成狼、只有属性、还是崩溃）还要实测。
2. **传说物品**：15 件的内部名都已在 Deadworks 数据库核对过；用代码给的传说物品效果是否和 Street Brawl 里拿到的一样，还要实际看一下。
3. **技能乱炖**：有些技能依赖配套的 innate 或被动（例如 `*_trigger`），单独拿过来可能不完整。
4. **复活石**：用代码生成的复活石，捡起后的效果是否和中路 Boss 掉的一样；随机位置会不会落在奇怪的地方（日志会打印坐标）。
5. **商店 convar**：这两个 convar 有可能只在作弊模式下生效。
7. **友伤**：Deadlock 是否真的遵循 `mp_friendlyfire` 还不知道。如果不生效，要在 Deadworks 原生层挂钩伤害过滤，工作量大不少。
8. **技能无限的"增益不消失"部分**：靠修改 modifier 的 `m_flDuration` 实现；如果游戏在创建时就算好了过期时间，这部分不会生效。
9a. **叠层保存**：换技能前，把原技能实体上的全部数值字段（`Events/StackFields.cs`，从游戏结构定义为 53 个英雄技能生成）和它挂在玩家身上的带层数效果都记下来，换回后写回；只在击杀后才出现的效果（例如薇妲大招击杀加成、Grey Talon 猫头鹰击杀魂力）会以原技能的名义重新加上，并且像击杀时一样一层一层加，客户端才会显示层数（以前直接改内存里的数字，加成有了但界面不显示）。有 3 个技能（Sinclair 分身炮台、Trapper 大招、Silver 的 Slam Fire）对不上确切的类，只保存效果上的层数。
9. **裂隙兵不给魂**：强化小兵挨到致命一击时，取消这次伤害并在下一帧移除，没有死亡动画。
10. **物品栏上限**："不限物品数量"做不到：物品总数由每个玩家的客户端商店检查，服务端改不了，所以 `all_flex_slots` 只做"弹性槽位全开"。
10b. **重复物品**：用指令能给出同名的第二件物品（用户测过分裂弹），但商店界面不让买已有的物品。服务器的购买函数（`CCitadelPlayerPawn::BuyItem`）是否也拒绝，见 TESTING.md 的 D 部分；第二件的效果能否叠加，见 C3。
11. **隐身对决**：物品自带的效果只有在物品存在后才能使用（直接加穿幕行者的隐身会报 VData not found），所以先发暗影织纹再加它的隐身；还不行就直接替玩家使用这件物品。背包满了的人拿不到物品，不会隐身。
12. **额外事件**：游戏没有 Boss 死亡事件，插件每秒检查一次 Walker 和中路 Boss 是否还活着；中路 Boss 复活后会重新纳入检查。
13. **裂隙大军**：游戏原版的裂隙兵增益（`CCitadel_Modifier_KothTrooperBuff`）直接写在裂隙的数据里，没有名字，插件没法直接添加，所以现在是模拟它的三项效果，没有原版的外观特效。要换成原版，需要给 Deadworks 原生层加一个"按数据指针添加 modifier"的接口。
14. **缩小**：现在用的是缩小射线自己的效果（含视角降低），如果游戏拒绝会退回只缩模型，日志里有提示。
