## 1.0.7

- **自己设计玩法**。开局页只显示你保存的玩法。原来的 10 个内置玩法已移除，已有的自建玩法和副本会保留。新建时可以从空白开始，也可以复制自己的玩法再改。
- **自由组合规则**。全员共用一套技能，或按队伍逐个替换技能，还能设置满级和冷却上限。商店版本、重购和弹性槽位可组合，隐身也能搭配随机传说装备。随机事件仍可单独设置。
- **编辑更方便**。右侧实时预览，支持撤销、快捷调时和未保存提醒。修复了部分物品图标缺失或偏色的问题。
- **开服与对局**。简化了房间设置和邀请流程，增加网络统计，减少实时地图更新占用的游戏线程时间。适配 Deadworks v0.6.8 和 Deadlock 6909。

## Windows 开服

下载 **Chaoslock.exe** 并运行。在「开局」点「新建玩法」，选好规则后点「保存并选用」。想打普通对局，直接保存空白玩法即可。设好房间后点「开服」，把加入命令发给朋友。

首次运行时 Windows SmartScreen 可能拦截（程序没有代码签名），点「更多信息 → 仍要运行」。

## Linux 服务器

下载 **chaoslock-linux-x64**，在云服务器上开服、用浏览器管理。步骤见 [docs/LINUX.md](https://github.com/IAmNotGrass/chaoslock/blob/main/docs/LINUX.md)。

## 已有 Deadworks 服务器

下载 **Chaoslock-plugin.zip**，把 `plugins/Chaoslock.dll` 放进 `game/bin/win64/managed/plugins/`，把 `configs/` 合并到 `game/bin/win64/configs/`。
