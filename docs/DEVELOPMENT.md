# 开发说明

Chaoslock 由两部分组成：

- **插件**（`Chaoslock/`）：Deadworks 的 C# 插件，跑在服务器里，实现事件、玩法规则和开局流程。
- **开服程序**（`core/`）：使用 Rust，内嵌 `ChaoslockServer/ui/` 和插件。
  - `chaoslock`（无界面）：在 Linux 上用 Wine 运行服务器，用浏览器打开管理面板。部署说明见 [LINUX.md](LINUX.md)。
  - `chaoslock-desktop`（`desktop` 功能，Windows）：同一个程序加一个自己的窗口（Tauri 的窗口和网页库 tao/wry，即 WebView2）。发布文件名为 `Chaoslock.exe`。

事件和开局流程的具体做法见 [EVENTS.md](EVENTS.md)。待办、验收进度与暂缓事项见 [发布计划](ROADMAP.md)。

从 v0.9.63（原 v1.1.0）起，自有代码和文档使用 [MIT + NO CLAUDE（MITNC-1.0）](../LICENSE)。发布包应保留授权声明和第 2 条排除条款。插件内嵌许可证，Windows 和 Linux 程序内嵌插件。此前版本继续适用其原许可。第三方部分保留各自的许可。字体是 SIL OFL（`ChaoslockServer/ui/fonts/OFL.txt`），图标改自 Deadworks（MIT，`docs/images/src/LICENSE-deadworks.txt`），WebView2 SDK 和 Google.Protobuf 是 BSD 风格许可；服务器版用到的 Rust 库是 MIT/Apache-2.0 等宽松许可。待实现的推车玩法需求见 [PAYLOAD.md](PAYLOAD.md)。

## 项目结构

```
Chaoslock/                插件
  Chaoslock.cs            事件循环、额外事件、整局规则、钩子转发、控制台命令
  ReadyRoom.cs            等待阶段、重开、加载人数和阵营英雄恢复
  Hideout.cs              关闭藏身处占卜桌的匹配入口
  ReadyCheck.cs           聊天指令、准备状态及三秒倒计时
  MatchControl.cs         热身、出生点屏障、开场动画、自动分路、暂停和重开
  State.cs                给对局页的状态（[Chaos/state …]）、踢人、换队、chaos_npcs
  ChaosConfig.cs          配置项和各版本配置的迁移
  Hud.cs                  屏幕中央公告
  Events/                 每个事件一个类
    Kits.cs               换技能的公共逻辑（附属技能、所罗门棋子、升级）
    Stacks.cs             换技能前后保存和恢复叠层
    HeroKits.cs           各英雄技能槽位（由游戏数据生成）
    DependentAbilities.cs 技能的附属技能（由游戏数据生成）
    StackFields.cs        技能的叠层字段（由游戏结构定义生成）
ChaoslockServer/          Rust 开服器的界面资源
  app.ico                 Windows 程序图标
  ui/                     界面（打包进 exe）
    index.html app.js
    components.css        颜色、字号等变量和公共组件（规范见 UI.md）
    app.css               各页面的布局
    events.js             事件表、规则分组、冲突表和空白玩法
    mock.js               在浏览器里预览时代替程序（不打包）
    fonts/                裁剪过的字体（OFL）：标题衬线体、拉丁小标签、左上角的 CHAOSLOCK 字标
configs/Chaoslock/        默认插件配置
core/                     Rust 版程序
  src/main.rs             无界面版（浏览器面板）
  src/desktop.rs          Windows 窗口版（tao/wry），产物为 Chaoslock.exe
  src/host.rs             准备（游戏文件、Deadworks、.NET、Wine/Steam 组件）、启动、读输出、发命令；Linux 和 Windows 两条路
  src/app.rs              界面消息、准备进度、对局页数据、日志
  src/steam.rs vdf.rs     找 Steam、Deadlock 和最近登录的账号
  src/win.rs              Windows 专用：注册表、随程序关闭的作业对象、向服务器控制台输入、打开文件和链接
  src/web.rs              面板：登录、界面文件、游戏图片、WebSocket
  src/auth.rs             面板密码（只存 Argon2 哈希）、会话、错误次数限制
  src/modes.rs            自己的玩法、把玩法写进插件配置
  src/images.rs           从 pak01_dir.vpk 读界面用的图（不依赖 Valve 的库）
  src/rcon.rs downloads.rs gameinfo.rs jsonc.rs log.rs settings.rs
tests/LoadTest/           按 Deadworks 的方式加载插件、跑 OnLoad，CI 里用
tools/                    subset-fonts.py（裁剪字体）、screenshots.sh（生成 README 图片）
```

## 构建

需要 .NET 10 SDK，以及 Deadworks 的 `DeadworksManaged.Api.dll` 和 `Google.Protobuf.dll`：在已装 Deadworks 的游戏目录 `game/bin/win64/managed/` 里，或者从 Deadworks 源码的 `managed/DeadworksManaged.Api` 自己编译（CI 就是这么做的，版本见 [build.yml](../.github/workflows/build.yml) 的 `DEADWORKS_REF`）。

```bash
# 插件
dotnet build Chaoslock -c Release -p:DeadworksManagedDir=/path/to/managed -p:DeployToGame=false -o out
# 加载测试
dotnet run --project tests/LoadTest -p:DeadworksManagedDir=/path/to/managed -- out/Chaoslock.dll
```

服务器版需要 Rust（rustup）。插件打包在程序里，用 `PLUGIN_DLL` 指定（不指定就用 `Chaoslock/bin/Release/net10.0/Chaoslock.dll`）：

```bash
PLUGIN_DLL=$PWD/out/Chaoslock.dll cargo test --manifest-path core/Cargo.toml
PLUGIN_DLL=$PWD/out/Chaoslock.dll cargo build --release --manifest-path core/Cargo.toml
# 发布用的静态版本（任何 x86-64 Linux 都能跑），CI 就是这样编译的；需要 musl-tools（Arch 上没有的话加 CC_x86_64_unknown_linux_musl=gcc）
PLUGIN_DLL=$PWD/out/Chaoslock.dll cargo build --release --manifest-path core/Cargo.toml --target x86_64-unknown-linux-musl
```

Windows 窗口版只能在 Windows 上完整编译（要 MSVC 链接器和资源编译器，CI 的 windows 任务就是这样做的）：

```bash
cargo build --release --manifest-path core/Cargo.toml --features desktop --bin chaoslock-desktop
```

在 Linux 上可以做类型检查（`rustup target add x86_64-pc-windows-msvc`），能发现绝大多数错误：

```bash
PLUGIN_DLL=$PWD/out/Chaoslock.dll cargo check --manifest-path core/Cargo.toml --target x86_64-pc-windows-msvc --features desktop --bins
```

调试时没装 Wine 的话，程序会用 Steam 里 Proton 自带的 Wine；也可以在 `settings.json` 里用 `"wine"` 指定。用 `--data` 换一个数据目录，免得影响自己正在用的。debug 版直接从磁盘读 `ui/`，改界面后刷新浏览器就行。

在 Linux 上也能编译 Windows 的 exe。不加 `-p:DeployToGame=false` 时，插件编译完会复制到 `DeadworksManagedDir/plugins`，正在运行的服务器会热加载。

## 界面

界面是 `ChaoslockServer/ui/` 里的网页，在程序里由 WebView2 显示，窗口通过本机 HTTP 服务读取 exe 内嵌的界面资源。没有 WebView2 运行时或它启动失败时，程序提示并打开微软的下载页。

改界面时不用编译程序，用任意静态服务器打开就能看：

```bash
python3 -m http.server 5181 --directory ChaoslockServer/ui
```

在浏览器里没有程序，`mock.js` 会用假数据扮演程序（开服流程、日志、对局状态都是模拟的）。

修改界面前先看 [AGENTS.md](../AGENTS.md) 和 [交互决策](UI.md#交互决策)。公共组件、页面分组和状态处理见 [界面规范](UI.md)。CI 运行 `node --test tests/*.test.cjs`，检查样式和玩法逻辑。交互与布局按[界面验收清单](UI.md#界面验收清单)核对。

**网页和程序之间的消息**（都是带 `type` 的 JSON，完整列表见 `app.js` 末尾和 `core/src/app.rs` 的 `handle`）：

- 程序 → 网页：`state`、`connect`、`log`、`progress`、`status`、`versions`、`banner`、`settings`、`readiness`、`modes`、`current`、`live`、`confirmClose`
- 网页 → 程序：`ready`、`start`、`stop`、`switchMode`、`command`、`copy`、`open`、`player`、`saveRoom`、`saveSettings`、`setDevMode`、`saveMode`、`deleteMode`、`draftChanged`、`closeConfirmed`

**游戏图片**（物品图标、英雄头像）不打包进程序，也不进仓库：网页请求 `game-image/<pak 里的路径>`，程序（`core/src/images.rs`）从玩家本机的 `game/citadel/pak01_dir.vpk` 读出 `.vtex_c` 转成 PNG。只允许 `panorama/images/` 下的图片；找不到游戏时图片不显示，界面照常能用。哪个物品、英雄对应哪张图在 `ui/events.js` 的 `ChaosGameImages`，是从游戏数据生成的：物品取 `scripts/abilities.vdata` 里的 `m_strShopIconLarge`（`m_strAbilityImage` 有些是旧图），英雄取 `scripts/heroes.vdata` 里的 `m_strIconImageSmall`，路径 `file://{images}/a/b.psd` 换成 `panorama/images/a/b_psd.vtex_c`。游戏更新后图片不显示了，就按这个重新生成。在浏览器里预览时，把这些图片导出成 PNG 放进 `ui/game-image/<同样的路径>`（已在 .gitignore 里），静态服务器就能直接给。

**改了界面文字之后**要重新裁剪字体，否则新出现的汉字在标题里会退回系统字体：

```bash
pip install fonttools brotli
python3 tools/subset-fonts.py
```

**Rust 版程序和 C# 开服程序的不同**（`core/`）：
- 网页由程序自己的 HTTP 服务提供，它在 `index.html` 里插入 `remote.js`，网页就通过 WebSocket 收发消息（`app.js` 优先使用 `RemoteHost`）。在浏览器里，复制、保存日志（下载 `api/log`）、打开链接由网页做，「打开文件夹」只显示服务器上的路径；在 Windows 窗口里（插入 `window.ChaosDesktop`），这些由程序做（保存日志弹出另存为对话框）。
- 可以同时开多个网页：回答 `ready` 的消息只发给那个网页，其余发给所有网页。
- Windows 窗口版：面板只监听 127.0.0.1 的随机端口，窗口用一次性票据（`/auth?t=`）登录，没有密码，本机其他程序也进不来。票据 60 秒内有效；窗口被带到登录页时（WebView2 第一次启动太慢、票据过期，或会话丢了），程序换一张新票据重新登录，最多 3 次。
- Windows 上直接运行 `deadworks.exe`：游戏文件用硬链接（大的只读文件）和复制（其余），和 C# 版一样，所以两个版本可以共用同一个服务器目录；命令输入到服务器的隐藏控制台（服务器在 Windows 上不开 RCON），输出从标准输出读；服务器放在随程序关闭的作业对象里。
- 数据目录和 C# 版相同（`%LOCALAPPDATA%\Chaoslock`：settings.json、modes.json），换版本不丢设置和玩法。
- Linux 上服务器在 Wine 里跑，控制台不接收输入，命令走 RCON（启动参数 `-usercon`，`rcon_password` 写在 `chaos_server.cfg`，密码随机生成存在数据目录）。命令的输出只在 RCON 回复里，所以由 `host.rs` 写进日志。RCON 监听在本机网卡地址上，不是 127.0.0.1。每条命令用一次新的 RCON 连接（Deadworks 启动器也是这样）：一直开着的连接上，插件命令的回复是空的。插件的输出有时比回复的结束标记晚到，所以结束标记之后再等最多 2 秒、直到 0.25 秒内没有这条命令的新输出（`rcon.rs` 有测试）。
- Wine 下 .NET 需要 `DOTNET_SYSTEM_GLOBALIZATION_USENLS=1`（没有完整的 ICU 时 .NET 一启动就退出）。
- 游戏文件是逐个文件的符号链接（和 Deadworks 的 docker 镜像一样），每次开服重建；Deadworks、插件、配置、改过的 gameinfo.gi 是服务器目录里的真文件，绝不经过链接写进游戏目录。
- 直连模式的加入地址取自 `status` 里服务器检测到的公网地址。
- 面板默认只监听 127.0.0.1:8780，只有 HTTP；远程访问用 SSH 隧道或 HTTPS 反向代理。会话在内存里，程序重启后要重新登录（网页会自动回到登录页）。
- 插件更新支持热加载；Windows 程序由 GitHub Releases 分发。
- 开服时把本机最近登录 Steam 的账号设成服务器管理员（服务器上没有 Steam 时跳过）。

**从 C# 版换到 Rust 版**：关闭旧开服器，从 GitHub Releases 下载 `Chaoslock.exe` 替换即可。设置、自定义玩法和服务器目录沿用旧版。最后提供 C# 开服器的版本是 [v0.9.50](https://github.com/IAmNotGrass/chaoslock/releases/tag/v0.9.50)，对应源码保存在 [legacy/csharp](https://github.com/IAmNotGrass/chaoslock/tree/legacy/csharp)。

**README.md 和它的图片只在项目主人要求时才改**：功能变了照常更新 DEVELOPMENT.md 和 EVENTS.md，README 过时了就在汇报里提一句，由主人决定。

**README 的图片**（`docs/images/`）：横幅的源文件是 `docs/images/banner.html`，图标 `docs/images/emblem.png` 由 `tools/recolor-emblem.py` 把 Deadworks 的图标（`docs/images/src/`，MIT）改色生成（透明背景，渲染成浅色主题用的 `banner-light.png` 和深色主题用的 `banner-dark.png`，README 里用 `<picture>` 自动切换），界面截图来自浏览器预览（`mock.js` 支持 `?demo=home|live|replays|modes` 直接进入对应状态）。改了界面或横幅后重新生成：

```bash
tools/screenshots.sh   # 需要 Chrome
```

**加一个新事件**要改这几处：插件里的事件类和 `Chaoslock.cs` 的 `BuildEvents`、`ChaosConfig.DefaultEvents` 的标题和公告、`ui/events.js` 的事件表（能否当整局规则，以及冲突表）。事件加的状态效果用 `EffectSeconds` 当时长：当整局规则时它覆盖整场比赛。

**给规则加参数**：`ui/events.js` 的 `ChaosRuleParams` 加默认值，`app.js` 的 `renderParams`（控件）和 `ruleDesc`（随参数变化的说明），`core/src/modes.rs` 的 `apply`（写进哪个配置项）。

## 玩法如何生效

玩法库只显示 `%LOCALAPPDATA%\Chaoslock\modes.json` 的 `custom` 数组。`ui/events.js` 的 `ChaosNewMode` 创建独立的空白草稿，`ChaosRules` 把整局规则的选择映射到事件 ID。`selected` 只接受仍然存在的玩法。旧版的 `adjusted` 和 `deleted` 保留在文件里，不传给面板。开服或切换玩法时，`core/src/modes.rs` 的 `apply` 把玩法写入插件配置。

| 玩法里的设置 | 插件配置 |
|---|---|
| 名称 | `ModeName` |
| 整局规则 | `Rules` |
| 随机事件开关、间隔、开局后第一个事件、未出现事件加成 | `AutoStart`、`IntervalSeconds`、`FirstEventDelaySeconds`、`UnseenEventBoost` |
| 事件池 | `Events.<id>.Enabled / Weight` |
| Boss 额外事件开关、时长 | `BonusOnBossKill`、`BonusDurationSeconds` |
| 热身、锁定英雄、开场动画 | `WarmupSeconds`、`LockHeroes`、`CinematicIntro` |
| 允许重复英雄 | 不进配置，开服后发游戏命令 `citadel_allow_duplicate_heroes` |
| 整局随机传说的每人件数和版本 | `WholeMatchLegendaryCount`、`WholeMatchLegendaryEnhanced`，限时事件仍读 `LegendaryEnhanced` |
| 规则参数（`params`）：铁拳时刻的物品、加强、沉默、缴械 | `MeleeItems`、`MeleeItemsEnhanced`、`MeleeSilence`、`MeleeDisarm` |
| 全员四个技能槽的冷却上限 | `HeroCopyCooldowns`（旧版 `HeroCopyCooldownSeconds` 只迁移已替换的小技能） |
| 隐王和源祖的技能与各槽位冷却上限 | `TeamKits` |
| 整局全员体型倍率，0.1–1 缩小，超过 1 至 3 放大 | `WholeMatchShrinkScale` |
| 植物大战僵尸的三个冷却 | `PvzZombieCooldownSeconds`、`PvzTurretCooldownSeconds`、`PvzPlantCooldownSeconds` |
| 鞭笞时刻的冷却、千人一面的英雄和每个槽位的英雄、隐身对决的重新隐身时间和伏击、物品被动 | `LashCooldownSeconds`、`HeroCopyHero`、`HeroCopySlots`、`StealthRevealSeconds`、`StealthAmbush`、`StealthItemPassives` |
| 自己的玩法的「物品效果」（`mode.items`：物品、队伍、是否发放和版本 `give` / `version`，是否开着主动效果 `active` 及其 modifier、数值） | `ItemEffects`（`Give`、`Enhanced`、`Corrupted`、`Passive` / `Stats`、`Modifier`；其他玩法写空列表；关掉的数值写 0，体型写 1；0.9.58（原 1.0.4）存的条目没有 `give`，当作只开主动效果） |
| 巨人国与小人国两方的物品数值，巨像的被动 | `GiantValues`、`TinyValues`（只改界面里的几项，其余保留；被动在 `GiantValues` 里，0 是不给） |

**数值单位**：游戏数据里带 `m` 的数值（移速等）按米 × 39.37 存，覆盖时也要这样给（Deadworks 日志里的 `ModifierOverride: X=… (was …)` 能看到原值）。界面上都按米显示，程序写配置时换算（物品效果条目里 `meters` 列出的项，以及缩小射线的移速）。

**物品效果**：插件的 `ItemEffectsEvent`，和整局规则一起开始。每个条目按队伍：把物品发给每个玩家一次（`AddItem`，可选加强、异化；能镶嵌的物品按传说降临的方法挑一个技能），不能卖、加强、异化，比赛结束或切换玩法时收回，玩家自己已经有的不动。发出去的物品的基础属性可以改：物品自带的被动（intrinsic modifier，它从物品数据里取的那些值）拿掉，换成带玩法数值的一份，每秒检查一次游戏有没有把原来的加回来；只有改过才换（界面只在有改动时发 `passiveValues`，按所选版本补全其余的值）。物品自己代码里算的效果（触发、冷却、主动效果的数值）读的是物品原始数据，改不了，界面里列在「照游戏原样，不能改」；可选让它主动使用时的 buff 整局开着（不发物品也行，复活后重新加；缴械魔咒、沉默之潮这种减益加在选中的队伍身上）。玩法页的物品按游戏商店排列：武器、活力、元灵三栏，每栏 T1–T4 和传说（Street Brawl 物品），同档按英文名排序（`ChaosItems`，同样由 `tools/item-effects.py` 生成，跳过 `m_bDisabled` 的物品）。能开主动效果的 14 件在脚本开头的列表里，往里加之前要在测试服上实测：覆盖某些数值会让服务器直接崩溃（试过神圣屏障的 `CombatBarrier`）。

技能组的逐槽冷却上限、分队配置和全员缩小倍率仅用于整局规则。随机事件的可调参数在「随机事件」和开局页的「快速调整」里设置。巨人国与小人国、隐身对决旁边显示的游戏原物品数值（`ui/events.js` 的 `ChaosEffectItems`）取自游戏的 `scripts/abilities.vdata`，物品改了要手动更新。

玩法页里植物大战僵尸、鞭笞时刻、千人一面的设置用游戏的技能图标：`ui/events.js` 的 `ChaosHeroKits`（每个英雄的四个技能）和 `ChaosAbilities`（技能的中文名、图标路径和原版基础冷却秒数）由 `tools/ability-table.py` 从游戏的 `scripts/abilities.vdata`（ValveResourceFormat 导出成 KV3 文本）和 `citadel_heroes_schinese.txt` 生成；游戏加了英雄或改了技能，更新 `HeroKits.cs` 后重新生成。图标和别的游戏图片一样，运行时从玩家的游戏文件读。

标准模式和街头乱斗开服时统一加载 `dl_hideout`，旧房间的地图设置不再决定启动地图。所有真人准备并完成倒计时才进入 `dl_midtown`。藏身处只向对局页发送真人名单，保留地图自带的训练机器人。

服务器运行中切换玩法：写配置 → `dw_reloadconfig Chaoslock` → `chaos_restart` 回到等待阶段。

只有运行中的「对局概览」可见时，网页才通过 WebSocket 发送 `watchMap` 订阅。切到网络、其他页面或隐藏窗口会取消订阅，断线后自动释放，重连时按当前页面恢复。只给正在订阅的连接推送地图。Chaoslock 开服时设置 `CHAOSLOCK_MAP_ON_DEMAND=1`，宿主按订阅人数切换 `dw_chaos_map 1|0`。无人查看时插件停止追踪和扫描地图实体，仅通过私有输出每秒发送一次网络监控所需的玩家标识和 CPU 数据。重新订阅后从完整快照开始。单独运行的插件默认保持原有行为。

首次订阅会在连续的游戏帧上依次建立实体索引并确定边界、收集滑索、读取玩家、补齐其余数据后发出完整快照。期间不发送局部快照。退出时丢弃尚未完成的采集，换图时重建。滑索、阵营和主神像的类型已由精确的实体名确定，直接用对应的 `AsSchema<T>()` 读取。新增映射时必须核对实体名与类型，不能对任意实体使用未经核对的类型。滑索连接按完整句柄校验，缓存只保存复制出的布局数据。

对局页的数据来自插件打印的状态（`State.cs`）：一个 JSON，分成几行 `[Chaos/state 序号 i/n] 片段`（每行 600 个字符以内：引擎的控制台大约 2 KB 就截断一行，截断的行会丢），程序（`log.rs`）把同一序号的 n 段拼起来，转给网页；旧插件的单行 `[Chaos/state] {json}` 也认。这些行不进日志显示，也不进导出的日志。拼好的 JSON 无法解析时，日志里警告一次。

采集开启时，状态每 0.25 秒一次：每秒一次完整的，中间三次「快速状态」（只在程序写了插件配置 `QuickStates: true` 时；0.9.60（原 1.0.6）起程序应用玩法时都会写。单独装插件的服务器没有它，照旧每秒一个完整状态、每次都带绳索节点）（`{"quick":true,"players":[…],"troopers":[…]}`），只有会动的玩家和小兵。程序（`app.rs` 的 `take_state`）留着上一个完整状态，把快速状态的这两项换进去再发给网页；两次取日志之间到了几个状态就按顺序都处理。绳索节点（`zipNodes`）占完整状态的大半，只在变了（被占领）时和每 10 秒发一次，其余时候是 `null`，程序沿用上一次的。程序开的服务器（Windows 和 Linux 都是）设了环境变量 `CHAOSLOCK_STATE_STDOUT=1`，游戏线程将已复制的值交给后台线程进行 JSON 序列化并写入标准输出（`[Chaos/state] {…}`），后台线程不访问游戏对象。前次写入未结束时跳过采样；别的方式开的服务器照旧按 600 字一段写进引擎控制台。地图上的小兵、建筑、绳索节点按生成事件记下来（句柄带序号，实体没了 `IsValid` 就是 false），不再每秒遍历全部实体；绳索节点的位置和连接每张地图只读一次，之后只读归属和占领状态。开销（Wine 下 10 个机器人实测，游戏线程上的时间）：直接写时完整状态约 0.7 ms、8 KB，快速状态约 0.25 ms、2.7 KB，每秒合计约 1.5 ms；写控制台时每秒约 6 ms，大部分花在写行上（引擎的控制台写一行就要零点几毫秒）。

网页里英雄和小兵是固定的 SVG 元素（英雄按 slot，小兵按实体编号，`[队伍, x, y, 实体编号]`），用 CSS transition 从上一个位置滑到新位置，时长是实测的状态间隔的 1.2 倍（`--step`），所以两次状态之间一直在动；一次跳太远（复活、传送）不滑。朝向箭头按最短的方向转。地图其余部分（路线、绳索、营地、建筑）只在内容变了时重画。英雄头像叠在一起时（6v6 每路两人对两人、团战）互相推开到刚好不重叠，各自仍在原位附近。地图图片和标记的 viewBox 一起裁到地图本身（图片里不透明部分的范围，四周留 2.5%），地图框按这个比例、用满页面高度，右边是记分板：比分和双方的魂、领先多少，下面两队各一列，每行头像（带等级和血条）、名字、英雄、击杀/死亡/助攻、魂，按 slot 排，数字变了行也不挪。不显示分路：到了中后期谁在哪路就说不准了。窗口矮于 760 像素时顶栏变窄（按钮只留图标）、每人一行，最小的窗口（980×640）也能放下两队 12 人；高于 900 像素时行更宽松。悬停一行时地图上那个英雄放大并放到最上层，悬停地图上的英雄时对应的行高亮。记分板的行也是原地更新，血条有过渡。

状态里有：玩法、事件和倒计时；每个玩家的队伍、英雄、位置、血量、是否活着和复活倒计时、等级、魂、击杀/死亡/助攻；小兵（`npc_trooper`，`[队伍, x, y, 实体编号]`）；野怪和商店（`mapMarkers`，取两队各自小地图上可见的标记坐标，按游戏分类显示一级、二级、三级营地、保险库和商店）；建筑和 Boss（`npc_trooper_boss` 护卫、`npc_boss_tier2` 巨像、`npc_barrack_boss` 基地护卫、`npc_base_defense_sentry` 基地防御塔、`npc_boss_tier3` 主神像、`npc_super_neutral` 中路 Boss，带血量比例）；以及小地图的范围 `bounds`。范围取自地图里的两个 `citadel_minimap_boundary` 实体，dl_midtown 是 ±10752，正好对应游戏的小地图图片（`panorama/images/minimap/base/minimap_midtown_mid_psd.vtex_c`，北边是源祖，南边是隐王）：网页把世界坐标 x 向右、y 向上按这个范围缩放到图上。地图画法照游戏自己的小地图（`panorama/styles/hud_minimap.vcss`、`panorama/images/minimap/`）：街道深灰、建筑浅灰（小地图图片里透明的部分，从图片边缘向内填充区分出地图外和建筑），三条路线用游戏的路线颜色，护卫、巨像、基地护卫、主神像、中路 Boss、野怪营地用游戏的小地图图标，按队伍染成游戏的队伍色（隐王 `#E7B659`、源祖 `#5B79E6`）；建筑图标里的填充按血量变少（填充只占图片中间一块，按它的实际范围算）。主神像有两层血（`m_ePhase`：一阶段、变身中、二阶段，插件发 `phase` 1 / 0 / 2，`hp` 是当前这一层的比例）：图标下面照游戏 HUD 的血条（`hud_objective_health`）画成左右两段，一阶段时右段是血量、左段是暗着的二阶段；二阶段时左段是血量、右段变黑；二阶段的图标换成游戏的菱形（`boss_health_final_stage2_psd`）。游戏从一阶段结束起就把主神像算作死了（`IsAlive` 是 false，二阶段满血也是），所以主神像按自己的阶段判断还在不在。测试服上用 `chaos_damage`（带 AllowSuicide）打主神像会直接打死、跳过二阶段；以敌方英雄为攻击者、不带这个标记的伤害（先 `kill_all_shrines`）才会变身。英雄头像边上的小箭头是朝向（插件发 `yaw`，度数，0 = 东，90 = 北）。

**地图视角**　隐王视角为北朝上，源祖视角将底图、标记坐标和英雄朝向一起旋转 180°，图标和血条保持正立。绳索按服务器同步的 `zipNodes` 连接及归属绘制，己方按路线着色，敌方显示红色。

`app.js` 的 `MAPS` 保存各地图的小地图路径和路线中线。开发用 `mock.js` 的营地数据来自中城地图 `default_ents.vents_c` 中的 `info_neutral_trooper_camp`，只用于浏览器截图，不参与实战。测试时 `chaos_damage <类名> <伤害> [队伍]` 可以打掉建筑（例如 `chaos_damage npc_trooper_boss 999999 3` 打掉源祖的护卫），看地图和绳索的变化。现在游戏里有哪些 NPC，用 `chaos_npcs` 看（`chaos_npcs 类名` 列出位置）。

没有玩家时服务器休眠，插件也停下来，不再有状态：对局页仍然显示地图，并提示「服务器空闲」。测试时可以用 `sv_hibernate_when_empty 0` 让它一直运行，`chaos_bot 10` 在没有真人时给两队各加机器人（在各自基地附近）。

队伍的正式名称：2 = 隐王，3 = 源祖（界面和公告都用这两个名字；代码里仍叫 amber/sapphire）。

## 发布

- 推送到 `main`：GitHub Actions 编译并跑加载测试，产物在 Actions 页面。
- 通过 `v*` 标签或手动指定发行标签发布。各任务把文件直接传到这个版本的 Release 草稿（不经过构建产物：账号的产物存储额度满了会让构建失败，2026 年 11 月就因此停了几天），Windows 实际窗口测试通过后草稿才发布。Release 附带 `Chaoslock.exe`、`chaoslock-linux-x64`、`Chaoslock-plugin.zip`。
- 只通过 GitHub Release 发布新版本。程序内置插件，不再从更新服务器下载插件，也不自动检查新版本。0.9.61（原 1.0.7）及更早的程序缓存在 `updates/` 的插件，新版本启动时删除。

## 在已有的 Deadworks 服务器上使用插件

把 `Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，把仓库里的 `configs/Chaoslock/` 放进 `game/bin/win64/configs/`。Linux（Docker + Wine）按 Deadworks README 的 *Hosting on Linux* 起好服务器后，放到对应的 `plugins` 和 `configs` 目录。

一定要用仓库里的配置文件：Deadworks 自动生成配置时会把中文写成 `\uXXXX`，没法直接编辑。改完配置执行 `dw_reloadconfig Chaoslock` 生效，正在进行的事件不会被打断。

## 控制台命令

Deadworks 给插件命令加了 `dw_` 前缀（开服程序的命令框会自动补上）。在服务器控制台不需要权限；在游戏控制台（F7）需要 `chaos.admin` 权限，开服程序会自动授予开服的人。

| 命令 | 作用 |
|---|---|
| `chaos_list` | 列出所有事件和当前状态（不需要权限） |
| `chaos_start` / `chaos_stop` | 开始事件循环 / 停止循环并撤销当前事件 |
| `chaos_next [事件id]` | 立刻替换当前的定时事件，可以指定事件 |
| `chaos_bonus [事件id]` | 立刻触发一个额外事件，等同于打倒 Boss |
| `chaos_pause` / `chaos_unpause` | 暂停 / 继续（事件倒计时一起暂停） |
| `chaos_restart [热身秒数]` | 返回藏身处并清空准备状态。可选秒数在全员准备后生效。 |
| `chaos_bot [数量] [amber/sapphire/ally/enemy]` | amber 在隐王基地附近添加，sapphire 在源祖基地附近添加。兼容旧的 ally / enemy 相对分队参数 |
| `chaos_kick <slot>` / `chaos_team <slot>` | 踢出玩家 / 把玩家换到另一队 |
| `chaos_items` | 在自己的游戏控制台列出物品、槽位和升级标记 |

## 配置

`configs/Chaoslock/Chaoslock.jsonc`。玩法相关的项见上面「玩法如何生效」，开服程序每次开服都会覆盖它们；其余的项开服程序不动，常用的有：

- `Events.<id>.Title / Description`：屏幕公告文字。
- `UnseenEventBoost`：本局还没出现过的事件权重乘以这个倍数，出现过 n 次的除以 1 + n，让一局下来大部分事件都能轮到。设为 1 就是纯按权重抽。
- `BonusTriggers`：哪些单位被打倒会触发额外事件（默认 Walker 和中路 Boss）。
- 标准模式的 `WarmupSeconds` 设为 0 时，玩家仍需在等待阶段准备。进入正式地图后跳过热身，不沿用引擎的 30 秒倒计时。街头乱斗按原生轮盘流程开始。
- `LanePriority`、`AutoAssignLanes`：自动分路。`WarmupBarriers`：热身期间的出生点屏障。
- 各事件的数值：`LashCooldownSeconds`、`PvzZombieCooldownSeconds` / `PvzTurretCooldownSeconds` / `PvzPlantCooldownSeconds`、`GiantValues` / `TinyValues`、`ShrinkScale`、`StaminaRefillSeconds`、`StealthRevealSeconds`、`RejuvCount`、`SinnersCount` / `SinnersMinSpacing` / `SinnersHeavyBuffs` / `SinnersLightBuffs` / `SinnersBonusSouls`、`LegendaryItems`、`MeleeItems`、`SeraphimItems`、`ShuffleExtraAbilities` / `ShuffleExtraUltimates`、`HeroCopyPrecacheCount`、`RiftUseGameBuff`。

## 运行目录

`%LOCALAPPDATA%\Chaoslock`：

- `settings.json`：服务器名称、密码、地图、人数、连接方式、端口、Deadlock 目录、开发者模式、是否录制、录像保留天数
- `modes.json` 保存自己创建的玩法和上次开服选中的玩法。
- `webview/`：WebView2 的数据

服务器目录：和上面是同一个文件夹；游戏装在别的盘时，放在游戏所在盘的 `X:\Chaoslock`（硬链接只能在同一个盘里建）。里面是 `dotnet/`、`deadworks/`（下载的运行时和 Deadworks）和 `server/`（游戏文件的硬链接、Deadworks、插件、配置）。

关闭程序时服务器一起停止；程序崩溃时，Windows Job Object 保证服务器不会残留在后台。

## 录像

录制交给游戏自己：开服参数 `+tv_enable 1 +tv_citadel_auto_record 1 +tv_delay 0 +tv_maxclients 0`（关掉录制时前两项是 0）。服务器从休眠醒来时 SourceTV 加入（不占玩家位），对局进入 PreGameWait 时游戏开始录制，文件写在服务器的 `game/citadel/replays/auto-<日期>-<时间>-<地图>-<服务器名>.dem`。`quit` 停服时游戏会把文件写完整；崩溃时引擎也会尝试收尾。比赛重开（`chaos_restart`、切换玩法）时游戏结束当前录像、从 PreGameWait 再录一个；文件名只到分钟，同一分钟里重开会覆盖前一个（只丢开局的几十秒）。`tv_maxclients 0`：SourceTV 不检查服务器密码，所以不让人通过它观战。

- `core/src/replays.rs`：列出录像（时长取自文件末尾的 `CDemoFileInfo.playback_time`，录制中和没写完的文件没有时长）、按「录像」页选的保留天数删除旧录像（设置里的 `replayDays`，默认 3，0 是一直保留）。
- 面板的「录像」页：列表每 5 秒刷新，浏览器里从 `api/replay?name=` 下载，Windows 程序里在资源管理器中显示文件。
- 插件的状态行不包含 SourceTV（没有队伍也没有英雄的机器人）。
- 游戏目录同步不会动 `game/citadel/replays`（见 `host.rs` 的 `mirror`）。
- 播放：把文件放进客户端的 `game/citadel/replays/`，控制台 `playdemo replays/<文件名>`。12 个机器人时每秒约 30–50 KB，一局约 100 MB。

## 全商店重复被动回归

物品目录覆盖普通商店和街头乱斗的传说物品。更新游戏后，核对 `tools/item-effects.py` 的输出与 `ChaoslockServer/ui/events.js`。可编辑属性只取自 `m_AutoIntrinsicModifiers` 直属修饰器的属性列表。命中后施加的减益、触发奖励和光环受益者效果可能嵌套在同一段数据里。载入已保存的玩法时，开服器保留仍有效的自定义数值和关闭项，其余属性使用新版本默认值。

在独立的 Deadworks 测试服使用与游戏版本匹配的 Chaoslock。用 Source 2 Viewer 导出当前游戏的 `scripts/abilities.vdata` 为 KV3 文本，然后运行下面两条命令。`<managed>` 指测试服的 `game/bin/win64/managed`。

```powershell
python tests/ItemPassives/catalog.py abilities.vdata "<managed>/plugins/shop-items.txt"
dotnet build tests/ItemPassives -c Release "-p:DeadworksManagedDir=<managed>"
```

把生成的 `ItemPassives.dll` 复制到测试服的 `<managed>/plugins/`，在已载入地图的服务器控制台运行 `dw_audit_item_passives`。测试创建自己的 Graves 机器人，逐件购买加强版和副本，给需要镶嵌的物品选择二技能，再依次移除两件。服务器日志会列出每件物品的结果，并以 `[ItemPassives] DONE` 和通过数结束。测试检查每个物品实体上的常驻被动数量、卖出清理及额外挂载的未知效果。队友身上的光环、命中和击杀触发、伤害数值及共享冷却需要单独做行为测试。

英雄光环和秘术管道的受益效果随光环刷新而消失，测试会在清空装备两秒后再次检查持有者。游戏更新后，目录脚本还会比较各物品的子类和修饰器字段，列出新增、移除、结构变化的物品并返回非零状态。核对这些物品的机制和测试后，同一命令加上 `--update-baseline` 即可更新基线。
